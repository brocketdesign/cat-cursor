using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

/// A picture in memory that both the GPU copy and GDI+ can write to. Premultiplied, top row first.
sealed class Surface : IDisposable
{
    public readonly int w, h; public readonly IntPtr bits, dc; public readonly Bitmap bmp;
    readonly IntPtr dib, old; Surface below;
    public Surface(int w, int h)
    {
        this.w = w; this.h = h; dc = Native.CreateCompatibleDC(IntPtr.Zero);
        var bi = new Native.BITMAPINFO { size = 40, w = w, h = -h, planes = 1, bpp = 32 };
        dib = Native.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero) throw new InvalidOperationException("Windows could not make a picture of " + w + " x " + h);
        old = Native.SelectObject(dc, dib); bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
    }
    public unsafe void Clear() { var p = (uint*)bits; for (int i = 0; i < w * h; i++) p[i] = 0; }
    /// Puts what `paint` draws behind what is there already.
    public unsafe void Under(Action<Graphics> paint)
    {
        if (below == null) below = new Surface(w, h); below.Clear(); using (var g = Graphics.FromImage(below.bmp)) paint(g);
        byte* p = (byte*)bits, q = (byte*)below.bits;
        for (int i = 0; i < w * h; i++, p += 4, q += 4) if (q[3] != 0 && p[3] != 255) { int gap = 255 - p[3]; for (int c = 0; c < 4; c++) p[c] += (byte)((q[c] * gap + 127) / 255); }
    }
    public void Dispose() { below?.Dispose(); bmp.Dispose(); Native.SelectObject(dc, old); Native.DeleteObject(dib); Native.DeleteDC(dc); }
}

/// Draws the cat with Direct3D 11, which every Windows 10 and 11 has. Without a graphics card it falls back to the processor.
sealed unsafe class Renderer
{
    static Renderer shared; static readonly object gate = new object();
    public static Renderer Shared { get { lock (gate) return shared ?? (shared = new Renderer()); } }
    public bool Software { get; private set; }

    IntPtr dev, ctx, vs, ps, cbU, cbP, cbL, cbT;
    sealed class Target { public int w, h; public IntPtr tex, rtv, staging; public long used; }
    readonly List<Target> targets = new List<Target>(); long clock;

    [StructLayout(LayoutKind.Sequential)] struct Tex2D { public int w, h, mips, array, format, sampleCount, sampleQuality, usage, bind, cpu, misc; }
    [StructLayout(LayoutKind.Sequential)] struct Buf { public int size, usage, bind, cpu, misc, stride; }
    [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr data; public int row, depth; }
    [StructLayout(LayoutKind.Sequential)] struct Viewport { public float x, y, w, h, min, max; }

    // The picture is drawn in squares. Each has its share of the list: where it starts, where the bones end that are near it, where those end whose shadow falls on it, and where the thin lines end that cross it. The shader has room for this many.
    const int Bones = 160, Points = 320, Entries = 8192, Squares = 400;
    [StructLayout(LayoutKind.Sequential)] struct Tile { public V4 box; public uint from, near, cast, to; }
    readonly uint[] list = new uint[Entries]; readonly Tile[] tiles = new Tile[Squares]; readonly V4[] cast = new V4[Bones]; readonly V3[] row = new V3[2 * Bones + Points];

    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr sw, uint flags, IntPtr levels, uint nLevels, uint sdk, out IntPtr dev, out int level, out IntPtr ctx);
    [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src, IntPtr n, string name, IntPtr defines, IntPtr include, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr errors);

    static void* Fn(IntPtr o, int i) => (*(void***)o)[i];
    static void Ok(int hr, string what) { if (hr < 0) throw new InvalidOperationException(what + " failed (0x" + hr.ToString("X8") + ")"); }
    static void Release(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }

    Renderer() { Create(); }
    void Create()
    {
        // 1 = graphics card, 5 = WARP, Windows' own software renderer
        int hr = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out _, out ctx);
        Software = hr < 0;
        if (hr < 0) Ok(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out _, out ctx), "Starting Direct3D 11");
        IntPtr a = Compile("vs", "vs_4_0"), b = Compile("fs", "ps_4_0"), s;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 12))(dev, Ptr(a), Size(a), IntPtr.Zero, &s), "Vertex shader"); vs = s;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 15))(dev, Ptr(b), Size(b), IntPtr.Zero, &s), "Pixel shader"); ps = s;
        Release(ref a); Release(ref b);
        cbU = Buffer(sizeof(Uniforms)); cbP = Buffer((sizeof(Prim) + sizeof(V4)) * Bones + sizeof(V4) * Points); cbL = Buffer(sizeof(uint) * Entries); cbT = Buffer(sizeof(Tile) * Squares);
    }
    void Reset()        // the graphics driver was updated or crashed: start over
    {
        foreach (var t in targets) Free(t);
        targets.Clear(); Release(ref cbU); Release(ref cbP); Release(ref cbL); Release(ref cbT); Release(ref vs); Release(ref ps); Release(ref ctx); Release(ref dev); Create();
    }
    static IntPtr Ptr(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Fn(blob, 3))(blob);
    static IntPtr Size(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Fn(blob, 4))(blob);
    static IntPtr Compile(string entry, string target)
    {
        byte[] src; using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("cat.hlsl")) using (var m = new MemoryStream()) { r.CopyTo(m); src = m.ToArray(); }
        int hr = D3DCompile(src, (IntPtr)src.Length, "cat.hlsl", IntPtr.Zero, IntPtr.Zero, entry, target, 1 << 15, 0, out var code, out var err);
        if (hr < 0) throw new InvalidOperationException("Shader: " + (err == IntPtr.Zero ? hr.ToString("X8") : Marshal.PtrToStringAnsi(Ptr(err))));
        Release(ref err); return code;
    }
    IntPtr Buffer(int size)
    {
        var d = new Buf { size = (size + 15) / 16 * 16, bind = 4 }; IntPtr p;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, Buf*, IntPtr, IntPtr*, int>)Fn(dev, 3))(dev, &d, IntPtr.Zero, &p), "Buffer"); return p;
    }
    static void Free(Target t) { Release(ref t.rtv); Release(ref t.tex); Release(ref t.staging); }
    Target For(int w, int h)
    {
        var t = targets.Find(x => x.w == w && x.h == h);
        if (t == null)
        {
            if (targets.Count >= 6) { targets.Sort((a, b) => a.used.CompareTo(b.used)); Free(targets[0]); targets.RemoveAt(0); }
            t = new Target { w = w, h = h }; IntPtr p;
            var make = (delegate* unmanaged[Stdcall]<IntPtr, Tex2D*, IntPtr, IntPtr*, int>)Fn(dev, 5);
            var d = new Tex2D { w = w, h = h, mips = 1, array = 1, format = 87, sampleCount = 1, bind = 0x20 };       // BGRA, render target
            Ok(make(dev, &d, IntPtr.Zero, &p), "Texture"); t.tex = p;
            d.usage = 3; d.bind = 0; d.cpu = 0x20000;                                                                  // staging, readable
            Ok(make(dev, &d, IntPtr.Zero, &p), "Readback texture"); t.staging = p;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 9))(dev, t.tex, IntPtr.Zero, &p), "Render target"); t.rtv = p;
            targets.Add(t);
        }
        t.used = ++clock; return t;
    }

    /// Fills the surface with one frame. `ox`, `oy` is the canvas point at the bottom left corner.
    public void Draw(RigFrame f, Surface to, float scale, float ox = 0, float oy = 0)
    {
        lock (this)
        {
            if (!Try(f, to, scale, ox, oy)) { Reset(); if (!Try(f, to, scale, ox, oy)) throw new InvalidOperationException("The graphics driver stopped responding"); }
        }
    }
    /// Lists what matters in each square: first the bones near it, then those whose shadow falls on it, and the thin lines that cross it. A square without any is left out, so most of the picture costs nothing. Gives the number of squares, or -1 if there is no room for them.
    int Cut(Prim* pr, V4* about, int n, V4* line, int points, ref Uniforms u, float w, float h, float side)
    {
        const float up = 2.669f; float scale = u.view.x, pixel = 1.5f / scale, reach = Math.Max(u.p1.y + (u.fur.x + u.fur.y + u.fur.z > 0.45f ? 9.5f : 6), 8);      // the outline, what melts into it, and the glow around a light coat
        for (int i = 0; i < n; i++)                                            // where a bone is and how far it reaches; the same for its shadow, in units of the ground, where up is 2.669 times as far
        {
            var q = pr[i]; float thick = Math.Max(q.a.w, q.b.w), dx = q.b.x - q.a.x, dy = q.b.y - q.a.y;
            about[i] = new V4((q.a.x + q.b.x) / 2, (q.a.y + q.b.y) / 2, ((float)Math.Sqrt(dx * dx + dy * dy) / 2 + thick) / Math.Min(1, Math.Min(q.low.z, q.low.w)) + reach + pixel, 0);
            float ha = Math.Max(q.low.x, 0), hb = Math.Max(q.low.y, 0), sa = 3.2f + 0.129f * ha, sb = 3.2f + 0.129f * hb, ax = q.a.x + 0.9f * sa, ay = (q.a.y - 0.9272f * ha) * up, bx = q.b.x + 0.9f * sb, by = (q.b.y - 0.9272f * hb) * up;
            cast[i] = new V4((ax + bx) / 2, (ay + by) / 2, (float)Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)) / 2 + thick + Math.Max(sa, sb) + up * pixel, 0);
        }
        int found = 0, used = 0, count = 0;
        // What reaches a row of squares, and how far to the left and the right it does.
        void Reached(int i, V4 q, float low, float high) { float off = Math.Max(Math.Max(low - q.y, q.y - high), 0); if (off < q.z) row[found++] = new V3(i, q.x, (float)Math.Sqrt(q.z * q.z - off * off)); }
        for (int j = 0; j * side * scale < h; j++)
        {
            float y = j * side; found = 0; for (int i = 0; i < n; i++) Reached(i, about[i], y, y + side);
            int near = found; for (int i = 0; i < n; i++) Reached(i, cast[i], y * up, (y + side) * up);
            int shadows = found; for (int i = 0; i < points; i++) if (line[i].w > 0)            // a line from each point to the next
            {
                V4 a = line[i], b = line[i + 1]; float dx = b.x - a.x, dy = b.y - a.y; Reached(i, new V4((a.x + b.x) / 2, (a.y + b.y) / 2, (float)Math.Sqrt(dx * dx + dy * dy) / 2 + Math.Max(a.z, b.z) + pixel, 0), y, y + side);
            }
            for (int i = 0; found > 0 && i * side * scale < w; i++)
            {
                float x = i * side; int from = used, bones = used, all = used; if (used + found > Entries) return -1;
                for (int k = 0; k < found; k++) if (row[k].y + row[k].z > x && row[k].y - row[k].z < x + side) { list[used++] = (uint)row[k].x; if (k < near) bones = used; if (k < shadows) all = used; }
                if (used == from) continue; if (count == Squares) return -1;
                tiles[count++] = new Tile { box = new V4(i * side * scale / w * 2 - 1, j * side * scale / h * 2 - 1, (i + 1) * side * scale / w * 2 - 1, (j + 1) * side * scale / h * 2 - 1), from = (uint)from, near = (uint)bones, cast = (uint)all, to = (uint)used };
            }
        }
        return count;
    }
    bool Try(RigFrame f, Surface to, float scale, float ox, float oy)
    {
        var u = f.u; int n = Math.Min(Bones, f.prims.Count), points = Math.Min(Points, f.lines.Count);
        u.view.x = scale; u.view.y = to.h; u.view.z = n; u.headC.x -= ox; u.headC.y -= oy; u.eyes.x -= ox; u.eyes.y -= oy; u.skull.x -= ox; u.skull.y -= oy;
        byte* bones = stackalloc byte[(sizeof(Prim) + sizeof(V4)) * Bones + sizeof(V4) * Points]; var pr = (Prim*)bones; var about = (V4*)(pr + Bones); var line = about + Bones;
        for (int i = 0; i < n; i++)
        {
            var q = f.prims[i];
            q.a.x -= ox; q.a.y -= oy; q.b.x -= ox; q.b.y -= oy; pr[i] = q;
        }
        for (int i = 0; i < points; i++) { var q = f.lines[i]; q.x -= ox; q.y -= oy; if (i == points - 1) q.w = 0; line[i] = q; }
        int squares = -1; for (float side = 12; squares < 0; side *= 1.5f) squares = Cut(pr, about, n, line, points, ref u, to.w, to.h, side);
        Target t; try { t = For(to.w, to.h); } catch (InvalidOperationException) { return false; }
        var update = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)Fn(ctx, 48);
        update(ctx, cbU, 0, IntPtr.Zero, &u, 0, 0); update(ctx, cbP, 0, IntPtr.Zero, bones, 0, 0); fixed (uint* p = list) update(ctx, cbL, 0, IntPtr.Zero, p, 0, 0); fixed (Tile* p = tiles) update(ctx, cbT, 0, IntPtr.Zero, p, 0, 0);
        IntPtr rtv = t.rtv; IntPtr* cbs = stackalloc IntPtr[4]; cbs[0] = cbU; cbs[1] = cbP; cbs[2] = cbL; cbs[3] = cbT; float* clear = stackalloc float[] { 0, 0, 0, 0 };
        var v = new Viewport { w = to.w, h = to.h, max = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)Fn(ctx, 33))(ctx, 1, &rtv, IntPtr.Zero);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, void>)Fn(ctx, 50))(ctx, rtv, clear);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>)Fn(ctx, 44))(ctx, 1, &v);
        ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Fn(ctx, 24))(ctx, 5);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 11))(ctx, vs, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 9))(ctx, ps, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 7))(ctx, 3, 1, cbs + 3);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 16))(ctx, 0, 3, cbs);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, void>)Fn(ctx, 21))(ctx, 4, (uint)squares, 0, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, t.staging, t.tex);
        Mapped m;
        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, Mapped*, int>)Fn(ctx, 14))(ctx, t.staging, 0, 1, 0, &m) < 0) return false;
        for (int y = 0; y < to.h; y++) System.Buffer.MemoryCopy((byte*)m.data + y * m.row, (byte*)to.bits + y * to.w * 4, to.w * 4, to.w * 4);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, t.staging, 0);
        return true;
    }
}

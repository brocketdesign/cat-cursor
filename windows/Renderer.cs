using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

/// A picture in memory that both the GPU copy and GDI+ can write to. Premultiplied, top row first.
sealed class Surface : IDisposable
{
    public readonly int w, h; public readonly IntPtr bits, dc; public readonly Bitmap bmp;
    readonly IntPtr dib, old;
    public Surface(int w, int h)
    {
        this.w = w; this.h = h; dc = Native.CreateCompatibleDC(IntPtr.Zero);
        var bi = new Native.BITMAPINFO { size = 40, w = w, h = -h, planes = 1, bpp = 32 };
        dib = Native.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero) throw new InvalidOperationException("Windows could not make a picture of " + w + " x " + h);
        old = Native.SelectObject(dc, dib); bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
    }
    public unsafe void Clear() { var p = (uint*)bits; for (int i = 0; i < w * h; i++) p[i] = 0; }
    public void Dispose() { bmp.Dispose(); Native.SelectObject(dc, old); Native.DeleteObject(dib); Native.DeleteDC(dc); }
}

/// Draws the cat with Direct3D 11, which every Windows 10 and 11 has. Without a graphics card it falls back to the processor.
sealed unsafe class Renderer
{
    static Renderer shared; static readonly object gate = new object();
    public static Renderer Shared { get { lock (gate) return shared ?? (shared = new Renderer()); } }
    public bool Software { get; private set; }

    IntPtr dev, ctx, vs, ps, cbU, cbP, blend, sparkVs, sparkPs, cbS;
    sealed class Target { public int w, h; public IntPtr tex, rtv, staging; public long used; }
    readonly List<Target> targets = new List<Target>(); long clock;

    [StructLayout(LayoutKind.Sequential)] struct Tex2D { public int w, h, mips, array, format, sampleCount, sampleQuality, usage, bind, cpu, misc; }
    [StructLayout(LayoutKind.Sequential)] struct Buf { public int size, usage, bind, cpu, misc, stride; }
    [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr data; public int row, depth; }
    [StructLayout(LayoutKind.Sequential)] struct Viewport { public float x, y, w, h, min, max; }
    [StructLayout(LayoutKind.Sequential)] struct BlendDesc { public int coverage, independent, on, src, dst, op, srcA, dstA, opA, mask; fixed int others[56]; }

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
        vs = Shader("cat.hlsl", "vs", true); ps = Shader("cat.hlsl", "fs", false);
        cbU = Buffer(sizeof(Uniforms)); cbP = Buffer(sizeof(Prim) * 100);
        var d = new BlendDesc { on = 1, src = 2, dst = 6, op = 1, srcA = 2, dstA = 6, opA = 1, mask = 15 }; IntPtr p;     // premultiplied "over"
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, BlendDesc*, IntPtr*, int>)Fn(dev, 20))(dev, &d, &p), "Blending"); blend = p;
    }
    void Reset()        // the graphics driver was updated or crashed: start over
    {
        foreach (var t in targets) Free(t);
        targets.Clear(); Release(ref cbU); Release(ref cbP); Release(ref cbS); Release(ref blend); Release(ref sparkVs); Release(ref sparkPs); Release(ref vs); Release(ref ps); Release(ref ctx); Release(ref dev); Create();
    }
    static IntPtr Ptr(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Fn(blob, 3))(blob);
    static IntPtr Size(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Fn(blob, 4))(blob);
    /// Compiling takes the processor seconds, so the result is kept next to the settings. The first 32 bytes say which source it was made from.
    IntPtr Shader(string file, string entry, bool vertex)
    {
        byte[] src, mark; using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream(file)) using (var m = new MemoryStream()) { r.CopyTo(m); src = m.ToArray(); }
        using (var h = SHA256.Create()) mark = h.ComputeHash(src);
        string path = Path.Combine(Store.Folder, "shaders", Path.GetFileNameWithoutExtension(file) + "-" + entry + ".bin");
        try
        {
            var kept = File.Exists(path) ? File.ReadAllBytes(path) : new byte[0];
            if (kept.Length > 32 && kept.Take(32).SequenceEqual(mark) && Load(kept, 32, vertex, out var s) >= 0) return s;     // Direct3D checks it, so a damaged file is just made again
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        int hr = D3DCompile(src, (IntPtr)src.Length, file, IntPtr.Zero, IntPtr.Zero, entry, vertex ? "vs_4_0" : "ps_4_0", 1 << 15, 0, out var code, out var err);
        if (hr < 0) throw new InvalidOperationException("Shader: " + (err == IntPtr.Zero ? hr.ToString("X8") : Marshal.PtrToStringAnsi(Ptr(err))));
        Release(ref err); var made = new byte[32 + (int)Size(code)]; mark.CopyTo(made, 0); Marshal.Copy(Ptr(code), made, 32, made.Length - 32); Release(ref code);
        Ok(Load(made, 32, vertex, out var fresh), file + " " + entry);
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)); string t = path + "." + System.Diagnostics.Process.GetCurrentProcess().Id; File.WriteAllBytes(t, made); File.Delete(path); File.Move(t, path); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }        // then it is compiled again next time
        return fresh;
    }
    int Load(byte[] code, int from, bool vertex, out IntPtr shader)
    {
        IntPtr s = IntPtr.Zero; int hr; fixed (byte* p = &code[from]) hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, vertex ? 12 : 15))(dev, (IntPtr)p, (IntPtr)(code.Length - from), IntPtr.Zero, &s);
        shader = s; return hr;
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
            if (targets.Count >= 10) { targets.Sort((a, b) => a.used.CompareTo(b.used)); Free(targets[0]); targets.RemoveAt(0); }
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

    /// Fills the surface with one frame: the character, a hero's sparks, or the character in front of the sparks. `ox`, `oy` is the canvas point at the bottom left corner.
    public void Draw(RigFrame f, Surface to, float scale, float ox = 0, float oy = 0, List<Spark> sparks = null)
    {
        lock (this)
        {
            if (!Try(f, sparks, to, scale, ox, oy)) { Reset(); if (!Try(f, sparks, to, scale, ox, oy)) throw new InvalidOperationException("The graphics driver stopped responding"); }
        }
    }
    bool Try(RigFrame f, List<Spark> sparks, Surface to, float scale, float ox, float oy)
    {
        Target t; try { t = For(to.w, to.h); } catch (InvalidOperationException) { return false; }
        IntPtr rtv = t.rtv; var v = new Viewport { w = to.w, h = to.h, max = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)Fn(ctx, 33))(ctx, 1, &rtv, IntPtr.Zero);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>)Fn(ctx, 44))(ctx, 1, &v);
        var mix = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, uint, void>)Fn(ctx, 35);
        if (sparks != null)
        {
            float* none = stackalloc float[4]; none[0] = none[1] = none[2] = none[3] = 0;
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, void>)Fn(ctx, 50))(ctx, rtv, none);
            mix(ctx, blend, null, 0xffffffff); Sparks(sparks, new V4(ox, oy, to.w / scale, to.h / scale));
        }
        if (f != null) Character(f, to.h, scale, ox, oy);
        if (sparks != null) mix(ctx, IntPtr.Zero, null, 0xffffffff);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, t.staging, t.tex);
        Mapped m;
        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, Mapped*, int>)Fn(ctx, 14))(ctx, t.staging, 0, 1, 0, &m) < 0) return false;
        for (int y = 0; y < to.h; y++) System.Buffer.MemoryCopy((byte*)m.data + y * m.row, (byte*)to.bits + y * to.w * 4, to.w * 4, to.w * 4);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, t.staging, 0);
        return true;
    }
    const int Batch = 256;
    void Sparks(List<Spark> l, V4 view)
    {
        if (l.Count == 0) return;
        if (sparkVs == IntPtr.Zero) sparkVs = Shader("sparks.hlsl", "vs", true); if (sparkPs == IntPtr.Zero) sparkPs = Shader("sparks.hlsl", "fs", false); if (cbS == IntPtr.Zero) cbS = Buffer(16 + Batch * sizeof(Spark));
        V4* data = stackalloc V4[1 + Batch * 3]; data[0] = view; var to = (Spark*)(data + 1); IntPtr cb = cbS;
        ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Fn(ctx, 24))(ctx, 5);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 11))(ctx, sparkVs, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 9))(ctx, sparkPs, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 7))(ctx, 0, 1, &cb);
        for (int from = 0; from < l.Count; from += Batch)
        {
            int n = Math.Min(Batch, l.Count - from); for (int i = 0; i < n; i++) to[i] = l[from + i];
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)Fn(ctx, 48))(ctx, cbS, 0, IntPtr.Zero, data, 0, 0);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, void>)Fn(ctx, 21))(ctx, 4, (uint)n, 0, 0);
        }
    }
    void Character(RigFrame f, int height, float scale, float ox, float oy)
    {
        var u = f.u; int n = Math.Min(100, f.prims.Count);
        u.view.x = scale; u.view.y = height; u.view.z = n; u.headC.x -= ox; u.headC.y -= oy;
        Prim* pr = stackalloc Prim[100];
        for (int i = 0; i < n; i++)
        {
            var q = f.prims[i];
            q.a.x -= ox; q.a.y -= oy; q.b.x -= ox; q.b.y -= oy; q.sh.x -= ox; q.sh.y -= oy; q.sh.z -= ox; q.sh.w -= oy; pr[i] = q;
        }
        var update = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)Fn(ctx, 48);
        update(ctx, cbU, 0, IntPtr.Zero, &u, 0, 0); update(ctx, cbP, 0, IntPtr.Zero, pr, 0, 0);
        IntPtr* cbs = stackalloc IntPtr[2]; cbs[0] = cbU; cbs[1] = cbP;
        ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Fn(ctx, 24))(ctx, 4);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 11))(ctx, vs, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 9))(ctx, ps, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 16))(ctx, 0, 2, cbs);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, void>)Fn(ctx, 13))(ctx, 3, 0);
    }
}

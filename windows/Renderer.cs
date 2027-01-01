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

    IntPtr dev, ctx, vs, ps, cbU, cbP;
    IntPtr vsS, psS, cbS, bufS, srvS, blendS, rsS; Spark[] sparkArr; int sparkCap; bool sparkInit;
    sealed class Target { public int w, h; public IntPtr tex, rtv, staging; public long used; }
    readonly List<Target> targets = new List<Target>(); long clock;

    [StructLayout(LayoutKind.Sequential)] struct Tex2D { public int w, h, mips, array, format, sampleCount, sampleQuality, usage, bind, cpu, misc; }
    [StructLayout(LayoutKind.Sequential)] struct Buf { public int size, usage, bind, cpu, misc, stride; }
    [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr data; public int row, depth; }
    [StructLayout(LayoutKind.Sequential)] struct Viewport { public float x, y, w, h, min, max; }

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
        cbU = Buffer(sizeof(Uniforms)); cbP = Buffer(sizeof(Prim) * 100);
    }
    void Reset()        // the graphics driver was updated or crashed: start over
    {
        foreach (var t in targets) Free(t);
        targets.Clear(); Release(ref cbU); Release(ref cbP); Release(ref vs); Release(ref ps);
        if (sparkInit) { Release(ref vsS); Release(ref psS); Release(ref cbS); Release(ref bufS); Release(ref srvS); Release(ref blendS); Release(ref rsS); sparkInit = false; sparkCap = 0; }
        Release(ref ctx); Release(ref dev); Create();
    }
    static IntPtr Ptr(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Fn(blob, 3))(blob);
    static IntPtr Size(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Fn(blob, 4))(blob);
    static IntPtr Compile(string entry, string target, string file = "cat.hlsl")
    {
        byte[] src; using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream(file)) using (var m = new MemoryStream()) { r.CopyTo(m); src = m.ToArray(); }
        int hr = D3DCompile(src, (IntPtr)src.Length, file, IntPtr.Zero, IntPtr.Zero, entry, target, 1 << 15, 0, out var code, out var err);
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
    bool Try(RigFrame f, Surface to, float scale, float ox, float oy)
    {
        var u = f.u; int n = Math.Min(100, f.prims.Count);
        u.view.x = scale; u.view.y = to.h; u.view.z = n; u.headC.x -= ox; u.headC.y -= oy;
        Prim* pr = stackalloc Prim[100];
        for (int i = 0; i < n; i++)
        {
            var q = f.prims[i];
            q.a.x -= ox; q.a.y -= oy; q.b.x -= ox; q.b.y -= oy; q.sh.x -= ox; q.sh.y -= oy; q.sh.z -= ox; q.sh.w -= oy; pr[i] = q;
        }
        Target t; try { t = For(to.w, to.h); } catch (InvalidOperationException) { return false; }
        var update = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)Fn(ctx, 48);
        update(ctx, cbU, 0, IntPtr.Zero, &u, 0, 0); update(ctx, cbP, 0, IntPtr.Zero, pr, 0, 0);
        IntPtr rtv = t.rtv; IntPtr* cbs = stackalloc IntPtr[2]; cbs[0] = cbU; cbs[1] = cbP;
        var v = new Viewport { w = to.w, h = to.h, max = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)Fn(ctx, 33))(ctx, 1, &rtv, IntPtr.Zero);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>)Fn(ctx, 44))(ctx, 1, &v);
        ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Fn(ctx, 24))(ctx, 4);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 11))(ctx, vs, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 9))(ctx, ps, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 16))(ctx, 0, 2, cbs);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, void>)Fn(ctx, 13))(ctx, 3, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, t.staging, t.tex);
        Mapped m;
        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, Mapped*, int>)Fn(ctx, 14))(ctx, t.staging, 0, 1, 0, &m) < 0) return false;
        for (int y = 0; y < to.h; y++) System.Buffer.MemoryCopy((byte*)m.data + y * m.row, (byte*)to.bits + y * to.w * 4, to.w * 4, to.w * 4);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, t.staging, 0);
        return true;
    }

    // ---- sparks: the hero powers (see Powers.cs) with the Mac app's spark shader, here in HLSL ----


    [StructLayout(LayoutKind.Sequential)] struct RtBlend { public int enable, src, dst, op, srcA, dstA, opA, mask; }
    [StructLayout(LayoutKind.Sequential)] struct BlendDesc { public int a2c, indep; public RtBlend r0, r1, r2, r3, r4, r5, r6, r7; }
    [StructLayout(LayoutKind.Sequential)] struct RasterDesc { public int fill, cull, frontCCW, depthBias; public float depthBiasClamp, slopeScaledDepthBias; public int depthClip, scissor, multisample, antialiasedLine; }

    void InitSparks()
    {
        IntPtr a = Compile("vs", "vs_5_0", "sparks.hlsl"), b = Compile("ps", "ps_5_0", "sparks.hlsl"), s;   // StructuredBuffer needs shader model 5
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 12))(dev, Ptr(a), Size(a), IntPtr.Zero, &s), "Spark vertex shader"); vsS = s;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 15))(dev, Ptr(b), Size(b), IntPtr.Zero, &s), "Spark pixel shader"); psS = s;
        Release(ref a); Release(ref b);
        cbS = Buffer(16);
        var bd = new BlendDesc { r0 = new RtBlend { enable = 1, src = 2, dst = 6, op = 1, srcA = 2, dstA = 6, opA = 1, mask = 0xF } };   // premultiplied: one, one-minus-src-alpha
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, BlendDesc*, IntPtr*, int>)Fn(dev, 20))(dev, &bd, &s), "Blend state"); blendS = s;
        var rd = new RasterDesc { fill = 3, cull = 1, depthClip = 1 };   // solid, no culling (Metal draws both sides), clip on
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, RasterDesc*, IntPtr*, int>)Fn(dev, 22))(dev, &rd, &s), "Rasterizer state"); rsS = s;
        SparkBuffer(256); sparkInit = true;
    }

    void SparkBuffer(int cap)
    {
        Release(ref bufS); Release(ref srvS);
        var d = new Buf { size = cap * sizeof(Spark), usage = 2, bind = 8, cpu = 0x10000, misc = 0x40, stride = sizeof(Spark) };   // dynamic structured buffer
        IntPtr p; Ok(((delegate* unmanaged[Stdcall]<IntPtr, Buf*, IntPtr, IntPtr*, int>)Fn(dev, 3))(dev, &d, IntPtr.Zero, &p), "Spark buffer"); bufS = p;
        uint* sd = stackalloc uint[6]; sd[0] = 0; sd[1] = 1; sd[2] = 0; sd[3] = (uint)cap; sd[4] = 0; sd[5] = 0;   // DXGI_FORMAT_UNKNOWN, SRV_DIMENSION_BUFFER, first 0, count
        IntPtr sv;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, IntPtr*, int>)Fn(dev, 7))(dev, bufS, (IntPtr*)sd, &sv), "Spark view");
        srvS = sv;
        sparkCap = cap;
    }

    /// Draws the hero's sparks onto `to`: the view rect is in points, y up, and every spark is in points too.
    public void DrawSparks(Surface to, List<Spark> sparks, float vx, float vy, float vw, float vh)
    {
        if (sparks.Count == 0) { to.Clear(); return; }
        lock (this)
        {
            if (!TrySparks(to, sparks, vx, vy, vw, vh)) { Reset(); if (!TrySparks(to, sparks, vx, vy, vw, vh)) throw new InvalidOperationException("The graphics driver stopped responding"); }
        }
    }

    bool TrySparks(Surface to, List<Spark> sparks, float vx, float vy, float vw, float vh)
    {
        if (!sparkInit) InitSparks();
        int n = Math.Min(sparks.Count, 6000);
        if (n > sparkCap) SparkBuffer(Math.Max(n, sparkCap * 2));
        if (sparkArr == null || sparkArr.Length < n) sparkArr = new Spark[sparkCap];
        sparks.CopyTo(0, sparkArr, 0, n);
        Mapped m;
        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, Mapped*, int>)Fn(ctx, 14))(ctx, bufS, 0, 4, 0, &m) < 0) return false;
        fixed (Spark* src = sparkArr) System.Buffer.MemoryCopy(src, (void*)m.data, (long)n * sizeof(Spark), (long)n * sizeof(Spark));
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, bufS, 0);

        Target t; try { t = For(to.w, to.h); } catch (InvalidOperationException) { return false; }
        var view = new V4(vx, vy, vw, vh);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)Fn(ctx, 48))(ctx, cbS, 0, IntPtr.Zero, &view, 0, 0);
        IntPtr rtv = t.rtv; float* clear = stackalloc float[4]; clear[0] = clear[1] = clear[2] = clear[3] = 0;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)Fn(ctx, 33))(ctx, 1, &rtv, IntPtr.Zero);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, void>)Fn(ctx, 50))(ctx, rtv, clear);
        var v = new Viewport { w = to.w, h = to.h, max = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>)Fn(ctx, 44))(ctx, 1, &v);
        ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Fn(ctx, 24))(ctx, 5);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)Fn(ctx, 43))(ctx, rsS);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 11))(ctx, vsS, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 9))(ctx, psS, IntPtr.Zero, 0);
        IntPtr cb = cbS, srv = srvS;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 7))(ctx, 0, 1, &cb);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 25))(ctx, 0, 1, &srv);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 35))(ctx, blendS, IntPtr.Zero, 0xFFFFFFFF);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, void>)Fn(ctx, 21))(ctx, 4, (uint)n, 0, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 35))(ctx, IntPtr.Zero, IntPtr.Zero, 0xFFFFFFFF);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)Fn(ctx, 43))(ctx, IntPtr.Zero);
        IntPtr none = IntPtr.Zero;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 25))(ctx, 0, 1, &none);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, t.staging, t.tex);
        Mapped rd;
        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, Mapped*, int>)Fn(ctx, 14))(ctx, t.staging, 0, 1, 0, &rd) < 0) return false;
        for (int y = 0; y < to.h; y++) System.Buffer.MemoryCopy((byte*)rd.data + y * rd.row, (byte*)to.bits + y * to.w * 4, to.w * 4, to.w * 4);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, t.staging, 0);
        return true;
    }
}

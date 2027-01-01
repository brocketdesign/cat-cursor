using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

/// Draws one live character, or a still picture of one: gallery, icons, test sheets.
static class Still
{
    public static readonly RectangleF Whole = new RectangleF(0, 0, 240, 220);

    /// Draws the character as it is right now. (ox, oy) is the canvas point at the bottom left corner of the picture.
    public static void Live(Surface to, Animator a, Style s, float scale, float ox = 0, float oy = 0, bool bones = false)
    {
        bool pic = s.animal == Animal.picture;
        var f = Rig.Build(a.pose, s, a.heading + a.spin, a.eyes, a.act == Act.loading ? M.frac(a.time * 1.1f) : -1, a.time, 1, a.wind);
        if (pic) to.Clear(); else Renderer.Shared.Draw(f, to, scale, ox, oy);
        bool behind = ToyBehind(a);
        if (behind)
        {
            if (toyLayer == null || toyLayer.w != to.w || toyLayer.h != to.h) { toyLayer?.Dispose(); toyLayer = new Surface(to.w, to.h); }
            toyLayer.Clear();
            using (var g = Graphics.FromImage(toyLayer.bmp)) { Effects.Setup(g, toyLayer.h, scale, ox, oy); Toys.Draw(g, a); }
            CompositeUnder(to, toyLayer);
        }
        if (!pic && !bones && !Effects.Active(a)) return;
        using (var g = Graphics.FromImage(to.bmp)) { Effects.Setup(g, to.h, scale, ox, oy); if (pic) Sticker.Draw(g, a, s); Effects.Draw(g, a, f, s, bones && !pic, behind); }
    }

    /// When the cat faces away, the toy it plays with is on its far side, so the cat's body goes over it (the Mac app puts its effects layer behind the same way).
    public static bool ToyBehind(Animator a) => a.act == Act.play && a.toyShow > 0.02f && Math.Sin(a.heading) > 0.1f;

    [ThreadStatic] static Surface toyLayer;

    /// Puts `layer` under `to` (both premultiplied): the cat keeps its pixels, the layer shows where `to` is see-through.
    static unsafe void CompositeUnder(Surface to, Surface layer)
    {
        uint* d = (uint*)to.bits, l = (uint*)layer.bits;
        for (int i = 0, n = to.w * to.h; i < n; i++)
        {
            uint c = d[i], a = c >> 24; if (a == 255) continue;
            uint t = l[i]; if (t == 0) continue;
            if (a == 0) { d[i] = t; continue; }
            uint k = 255 - a;
            uint b = (c & 255) + (t & 255) * k / 255, g = ((c >> 8) & 255) + ((t >> 8) & 255) * k / 255, r = ((c >> 16) & 255) + ((t >> 16) & 255) * k / 255;
            d[i] = ((a + (t >> 24) * k / 255) << 24) | (r << 16) | (g << 8) | b;
        }
    }

    public static Bitmap Image(Style s, Act act = Act.idle, float t = 0, float heading = -2.3f, float scale = 2, RectangleF? crop = null, float shadow = 1, bool bones = false, Func<Pose, Pose> tweak = null)
    {
        var r = crop ?? Whole; int w = Math.Max(1, (int)(r.Width * scale)), h = Math.Max(1, (int)(r.Height * scale));
        var a = new Animator { heading = heading }; if (act == Act.walk) a.gait = 1.6f; else if (act == Act.run) a.gait = 2.6f;
        a.play(act); a.seek(t);
        using (var to = new Surface(w, h))
        {
            if (s.animal == Animal.picture)
            {
                to.Clear();
                using (var g = Graphics.FromImage(to.bmp)) { Effects.Setup(g, h, scale, r.X, r.Y); Sticker.Put(g, s, 60, 46, 120, 120); }
            }
            else
            {
                var f = Rig.Build(tweak == null ? a.pose : tweak(a.pose), s, heading + a.spin, a.eyes, act == Act.loading ? M.frac(t) : -1, t, shadow, a.wind);
                Renderer.Shared.Draw(f, to, scale, r.X, r.Y);
                using (var g = Graphics.FromImage(to.bmp)) { Effects.Setup(g, h, scale, r.X, r.Y); Effects.Draw(g, a, f, s, bones); }
            }
            return new Bitmap(to.bmp);      // a copy that owns its memory
        }
    }

    /// Just the head, for the taskbar corner icon.
    public static Bitmap Head(Style s, int px)
    {
        float side = s.animal == Animal.bunny ? 106 : 78;
        if (s.animal == Animal.picture) { var b = new Bitmap(px, px, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; Sticker.Use(s, img => g.DrawImage(img, 0, 0, px, px)); } return b; }
        return Image(s, Act.sit, 0, -1.75f, px / side + 0.0001f, new RectangleF(120 - side / 2, 92, side, side), 0, false, p => { p.headPitch = 0.3f; p.headRoll = 0.1f; p.eyeOpen = 1; p.earBack = 0; return p; });
    }

    /// The head in a round badge. Its middle is the picture's middle, so text beside it lines up.
    public static Bitmap Badge(Style s, int px)
    {
        var b = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b)) using (var gold = new SolidBrush(Style.Rgb(Model.Red ? "D9566D" : "F3CB57")))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.FillEllipse(gold, 0, 0, px, px);
            if (s.animal == Animal.picture) { Sticker.Use(s, img => g.DrawImage(img, px * 0.12f, px * 0.12f, px * 0.76f, px * 0.76f)); return b; }
            float side = s.animal == Animal.bunny ? 124 : 96, y = s.animal == Animal.bunny ? 78 : 74;
            using (var i = Image(s, Act.sit, 0, -1.75f, px / side + 0.0001f, new RectangleF(120 - side / 2, y, side, side), 0, false, p => { p.headPitch = 0.3f; p.headRoll = 0.1f; p.eyeOpen = 1; p.earBack = 0; p.tailSide = 0; p.tailUp = 0; return p; }))
            using (var q = new TextureBrush(i)) g.FillEllipse(q, 0, 0, px, px);
        }
        return b;
    }

    public static Bitmap AppIcon(Style s, int px)
    {
        var b = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b)) using (var path = new GraphicsPath())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
            float m = px * 0.02f, w = px - 2 * m, r = w * 0.45f;
            path.AddArc(m, m, r, r, 180, 90); path.AddArc(m + w - r, m, r, r, 270, 90); path.AddArc(m + w - r, m + w - r, r, r, 0, 90); path.AddArc(m, m + w - r, r, r, 90, 90); path.CloseFigure();
            using (var q = new LinearGradientBrush(new PointF(0, 0), new PointF(0, px), Style.Rgb(Model.Red ? "DE5F76" : "F3CB57"), Style.Rgb(Model.Red ? "A92C46" : "DDA526"))) g.FillPath(q, path);
            if (s.animal == Animal.picture) { Sticker.Use(s, img => g.DrawImage(img, px * 0.13f, px * 0.13f, px * 0.74f, px * 0.74f)); return b; }
            float side = s.animal == Animal.bunny ? 132 : 95;
            using (var i = Image(s, Act.sit, 0, -1.85f, px / side + 0.0001f, new RectangleF(120 - side / 2, 80, side, side), 0, false, p => { p.headRoll = 0.1f; p.headPitch = 0.3f; p.tailSide = 0; p.tailUp = 0; p.eyeOpen = 1; p.earBack = 0; return p; }))
            using (var q = new TextureBrush(i)) g.FillPath(q, path);
        }
        return b;
    }

    /// Writes an .ico with the usual sizes.
    public static void Ico(Style s, string path)
    {
        var sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }; var parts = new List<byte[]>();
        foreach (int n in sizes) using (var big = AppIcon(s, n * 4)) using (var b = new Bitmap(n, n, PixelFormat.Format32bppArgb)) using (var g = Graphics.FromImage(b)) using (var m = new MemoryStream())
                { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(big, new Rectangle(0, 0, n, n)); g.Flush(); b.Save(m, ImageFormat.Png); parts.Add(m.ToArray()); }
        using (var o = new BinaryWriter(File.Create(path)))
        {
            o.Write((short)0); o.Write((short)1); o.Write((short)sizes.Length); int at = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) { o.Write((byte)sizes[i]); o.Write((byte)sizes[i]); o.Write((short)0); o.Write((short)1); o.Write((short)32); o.Write(parts[i].Length); o.Write(at); at += parts[i].Length; }
            foreach (var p in parts) o.Write(p);
        }
    }

    /// The same contact sheet as the Mac app's --sheet, so the two can be compared side by side.
    public static void Sheet(string path)
    {
        var acts = new (Act a, float[] t)[] { (Act.idle, new[] { 0, 0.6f, 1.2f, 1.7f }), (Act.walk, new[] { 0, 0.15f, 0.3f, 0.45f }), (Act.run, new[] { 0, 0.1f, 0.2f, 0.3f }), (Act.sit, new[] { 0, 0.8f, 1.6f, 2.4f }), (Act.loading, new[] { 0, 0.4f, 0.9f, 1.3f }), (Act.sleep, new[] { 0.6f, 1.5f, 2.4f, 3.3f }),
            (Act.leftPaw, new[] { 0.03f, 0.12f, 0.2f, 0.4f }), (Act.rightPaw, new[] { 0.03f, 0.12f, 0.2f, 0.4f }), (Act.bothPaws, new[] { 0.03f, 0.12f, 0.2f, 0.4f }), (Act.fall, new[] { 0.2f, 0.5f, 1.4f, 2.4f }), (Act.purr, new[] { 0.2f, 0.7f, 1.0f, 1.5f }), (Act.stretch, new[] { 0.1f, 0.3f, 0.6f, 1.0f }),
            (Act.meow, new[] { 0.08f, 0.3f, 0.6f, 1.0f }), (Act.roll, new[] { 0, 0.3f, 0.7f, 1.0f }), (Act.drag, new[] { 0, 0.2f, 0.4f, 0.6f }), (Act.wake, new[] { 0.05f, 0.3f, 0.5f, 0.8f }) };
        const int cw = 200, chh = 184; var B = Style.Builtins;
        using (var sheet = new Bitmap(cw * 8, chh * 13, PixelFormat.Format32bppPArgb)) using (var g = Graphics.FromImage(sheet))
        {
            g.Clear(Style.Rgb("E8E8E8")); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
            void Put(Bitmap i, int col, int row) { using (i) g.DrawImage(i, new Rectangle(col * cw, row * chh, cw, chh)); }
            for (int n = 0; n < acts.Length; n++) for (int k = 0; k < 4; k++) Put(Image(B[0], acts[n].a, acts[n].t[k], scale: 1), n % 2 * 4 + k, n / 2);
            for (int k = 0; k < 8; k++) Put(Image(B[0], Act.walk, 0.2f, k * M.PI / 4, 1), k, 8);
            for (int k = 0; k < 8; k++) Put(Image(B[1], Act.walk, 0.2f, k * M.PI / 4, 1), k, 9);
            for (int k = 0; k < B.Length; k++) Put(Image(B[k], k < 8 ? Act.idle : Act.sit, scale: 1), k % 8, 10 + k / 8);
            for (int k = 0; k < 4; k++) Put(Image(B[k + 6], Act.walk, 0.2f, -0.6f, 1), 4 + k, 11);
            for (int k = 0; k < 8; k++) Put(Image(B[k + 2], new[] { Act.sit, Act.sleep, Act.meow, Act.run }[k % 4], k % 4 == 2 ? 0.3f : 1.5f, scale: 1, bones: k == 7), k, 12);
            sheet.Save(path, ImageFormat.Png);
        }
    }

    /// Test sheet: every hero running, turning, tapping and resting, on light and dark.
    public static void Heroes(string path)
    {
        var list = Style.Builtins.Where(x => x.power != Power.none).ToArray(); int W = 1560, H = 260 * list.Length; float k = 0.9f;
        using (var sheet = new Bitmap(W, H, PixelFormat.Format32bppPArgb)) using (var g = Graphics.FromImage(sheet))
        {
            for (int n = 0; n < list.Length; n++)
            {
                var s = list[n]; int y0 = 260 * n;
                using (var light = new SolidBrush(Style.Rgb("F4F4F2"))) g.FillRectangle(light, 0, y0, 1040, 260);
                using (var dark = new SolidBrush(Style.Rgb("23252B"))) g.FillRectangle(dark, 1040, y0, 520, 260);
                for (int col = 0; col < 3; col++)
                {
                    var f = new Follower(); var p = new Powers(); f.size = k; f.jump(new P2(60, 90)); double dt = 1 / 60.0; int end = col == 1 ? 70 : 34;
                    for (int i = 0; i < end; i++)
                    {
                        var m = new MouseSample();
                        m.p = col == 1 ? new P2(260, 90) : new P2(60 + i * 12.5, 95 + 45 * Math.Sin(i * 0.12));
                        if (col == 1) { m.leftClicks = i == 60 ? 1 : 0; if (i == 0) f.jump(new P2(230, 90)); }
                        f.step(dt, m); double h = f.anim.heading;
                        p.Step(dt, s.power, s, f.pos, k, f.anim.act, f.cue, new P2(f.pos.x + Math.Cos(h) * 33 * k, f.pos.y + Math.Sin(h) * 14 * k));
                    }
                    using (var sp = new Surface(520, 260))
                    {
                        Renderer.Shared.DrawSparks(sp, p.Sparks(s, k), 0, 0, 520, 260);
                        g.DrawImage(sp.bmp, new Rectangle(col * 520, y0, 520, 260));
                    }
                    var a = f.anim; var r = Rig.Build(a.pose, s, a.heading, a.eyes, -1, a.time, 1, a.wind);
                    using (var cs = new Surface((int)(240 * k), (int)(220 * k)))
                    {
                        Renderer.Shared.Draw(r, cs, k, 0, 0);
                        g.DrawImage(cs.bmp, new RectangleF(col * 520 + (float)(f.pos.x - 120 * k), y0 + 260 - (float)(f.pos.y - 58 * k + 220 * k), 240 * k, 220 * k));
                    }
                }
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }
}

/// "Picture" characters: an emoji or the user's own image with a sticker edge.
static class Sticker
{
    static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
    const int N = 360;

    /// Uses a cached sticker bitmap under the cache lock, since GDI+ forbids reading one Bitmap from multiple threads at once.
    public static void Use(Style s, Action<Bitmap> draw)
    {
        string key = $"{s.emoji}|{s.imageFile}|{s.outline}|{s.outlineWidth}";
        lock (cache)
        {
            if (!cache.TryGetValue(key, out var hit))
            {
                if (cache.Count > 30) { foreach (var old in cache.Values) old.Dispose(); cache.Clear(); }
                cache[key] = hit = Make(s);
            }
            draw(hit);
        }
    }
    static Bitmap Make(Style s)
    {
        var o = new Bitmap(N, N, PixelFormat.Format32bppPArgb);
        using (var art = new Surface(N, N)) using (var g = Graphics.FromImage(o))
        {
            art.Clear(); bool done = false;
            if (s.imageFile != null) try
                {
                    using (var i = System.Drawing.Image.FromFile(Path.Combine(Store.Folder, Path.GetFileName(s.imageFile)))) using (var q = Graphics.FromImage(art.bmp))
                    { float k = Math.Min(300f / i.Width, 300f / i.Height), w = i.Width * k, h = i.Height * k; q.InterpolationMode = InterpolationMode.HighQualityBicubic; q.DrawImage(i, 180 - w / 2, 330 - h, w, h); done = true; }
                }
                catch (Exception e) when (e is IOException || e is OutOfMemoryException || e is ArgumentException) { }     // the picture was removed or is damaged
            if (!done) ColorText.Draw(art, string.IsNullOrEmpty(s.emoji) ? "\U0001F43E" : s.emoji, 230);
            var edge = Style.Rgb(s.outline); float width = 10 * s.outlineWidth;
            var tint = new ColorMatrix(new[] { new float[5], new float[5], new float[5], new float[] { 0, 0, 0, 1, 0 }, new[] { edge.R / 255f, edge.G / 255f, edge.B / 255f, 0, 1 } });
            using (var at = new ImageAttributes())
            {
                at.SetColorMatrix(tint);
                for (int i = 0; i < 32; i++)
                {
                    double q = i / 32.0 * 2 * Math.PI; float x = (float)Math.Cos(q) * width, y = (float)Math.Sin(q) * width;
                    g.DrawImage(art.bmp, new[] { new PointF(x, y), new PointF(x + N, y), new PointF(x, y + N) }, new RectangleF(0, 0, N, N), GraphicsUnit.Pixel, at);
                }
            }
            g.DrawImage(art.bmp, new Rectangle(0, 0, N, N));
        }
        return o;
    }
    /// Draws into y-up canvas units.
    public static void Put(Graphics g, Style s, float x, float y, float w, float h) => Use(s, img => g.DrawImage(img, new[] { new PointF(x, y + h), new PointF(x + w, y + h), new PointF(x, y) }));

    public static void Draw(Graphics g, Animator a, Style s)
    {
        double t = a.t, T = a.time, w = a.phase * 2 * Math.PI, left = Math.Cos(a.heading) <= 0 ? 1 : -1, x = 0, y = 0, rot = 0, sx = 1, sy = 1;
        switch (a.act)
        {
            case Act.walk: case Act.drag: y = Math.Abs(Math.Sin(w)) * 9; rot = Math.Sin(w) * 0.12; sy = 1 + Math.Sin(w * 2) * 0.05; sx = 2 - sy; break;
            case Act.run: y = Math.Abs(Math.Sin(w)) * 16; rot = left * 0.2 + Math.Sin(w) * 0.08; sy = 1 + Math.Abs(Math.Sin(w)) * 0.1; sx = 2 - sy; break;
            case Act.leftPaw: case Act.rightPaw: case Act.bothPaws: { double k = t < 0.07 ? t / 0.07 : Math.Max(0, 1 - (t - 0.07) / 0.3); sy = 1 - 0.25 * k; sx = 1 + 0.2 * k; rot = left * 0.18 * k; break; }
            case Act.fall: rot = t < 0.8 ? t / 0.8 * 4 * Math.PI : Math.PI * 0.5 * left * Math.Min(1, Math.Max(0, (2.6 - t) * 3)); y = t < 0.8 ? 8 : 0; break;
            case Act.purr: rot = Math.Sin(T * 12) * 0.12; x = Math.Sin(T * 40) * 0.8; break;
            case Act.roll: rot = a.rollAngle * left; break;
            case Act.sleep: { double k = Math.Min(1, t * 2); sy = 1 - 0.28 * k + Math.Sin(T * 1.6) * 0.03; sx = 1 + 0.14 * k; break; }
            case Act.meow: sy = 1 + Math.Sin(Math.Min(1, t) * Math.PI) * 0.14; sx = 2 - sy; break;
            case Act.stretch: case Act.wake: sx = 1 + Math.Sin(Math.Min(1, t) * Math.PI) * 0.22; sy = 2 - sx; break;
            case Act.loading: rot = Math.Sin(T * 3) * 0.15; break;
            case Act.play: rot = left * 0.08 + Math.Sin(T * 8) * 0.1; y = Math.Abs(Math.Sin(T * 4)) * 7; sy = 1 + Math.Sin(T * 8) * 0.05; sx = 2 - sy; break;
            default: sy = 1 + Math.Sin(T * 2.4) * 0.025; sx = 2 - sy; break;
        }
        const float D = 78; bool spin = a.act == Act.roll || a.act == Act.fall; float foot = spin ? 0.5f : s.imageFile == null ? 0.2f : 0.08f;
        using (var b = new SolidBrush(Color.FromArgb(33, 0, 0, 0))) g.FillEllipse(b, 122 - 28 * (float)sx, 50, 60 * (float)sx, 16);
        var st = g.Save();
        g.TranslateTransform(120 + (float)x, 58 + (float)y + (spin ? D * 0.42f : 0)); g.RotateTransform((float)(rot * 57.29578)); g.ScaleTransform((float)sx, (float)sy);
        Put(g, s, -D / 2, -D * foot, D, D); g.Restore(st);
    }
}

/// Draws an emoji in colour. GDI+ only knows black and white ones, Direct2D has the coloured set.
static unsafe class ColorText
{
    struct Props { public int type, format, alpha; public float dpiX, dpiY; public int usage, minLevel; }
    [System.Runtime.InteropServices.DllImport("d2d1.dll")] static extern int D2D1CreateFactory(int type, ref Guid iid, IntPtr options, out IntPtr factory);
    [System.Runtime.InteropServices.DllImport("dwrite.dll")] static extern int DWriteCreateFactory(int type, ref Guid iid, out IntPtr factory);
    static void* Fn(IntPtr o, int i) => (*(void***)o)[i];
    static void Ok(int hr) { if (hr < 0) throw new InvalidOperationException("Direct2D 0x" + hr.ToString("X8")); }

    public static void Draw(Surface to, string s, float size)
    {
        IntPtr d2 = IntPtr.Zero, dw = IntPtr.Zero, rt = IntPtr.Zero, brush = IntPtr.Zero, fmt = IntPtr.Zero;
        try
        {
            var i2 = new Guid("06152247-6f50-465a-9245-118bfd3b6007"); var iw = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
            Ok(D2D1CreateFactory(0, ref i2, IntPtr.Zero, out d2)); Ok(DWriteCreateFactory(0, ref iw, out dw));
            var p = new Props { format = 87, alpha = 1, dpiX = 96, dpiY = 96 }; IntPtr o;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, Props*, IntPtr*, int>)Fn(d2, 16))(d2, &p, &o)); rt = o;
            int* rc = stackalloc int[4]; rc[2] = to.w; rc[3] = to.h;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, int>)Fn(rt, 57))(rt, to.dc, rc));
            fixed (char* fam = "Segoe UI Emoji", loc = "en-us")
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, char*, IntPtr, int, int, int, float, char*, IntPtr*, int>)Fn(dw, 15))(dw, fam, IntPtr.Zero, 400, 0, 5, size, loc, &o));
            fmt = o;
            ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Fn(fmt, 3))(fmt, 2); ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Fn(fmt, 4))(fmt, 2);     // centred both ways
            float* black = stackalloc float[4]; black[0] = black[1] = black[2] = 0; black[3] = 1;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, float*, IntPtr, IntPtr*, int>)Fn(rt, 8))(rt, black, IntPtr.Zero, &o)); brush = o;
            float* box = stackalloc float[4]; box[0] = -100; box[1] = 0; box[2] = to.w + 100; box[3] = to.h;
            float* none = stackalloc float[4]; none[0] = none[1] = none[2] = none[3] = 0;
            ((delegate* unmanaged[Stdcall]<IntPtr, void>)Fn(rt, 48))(rt);
            ((delegate* unmanaged[Stdcall]<IntPtr, float*, void>)Fn(rt, 47))(rt, none);
            fixed (char* c = s) ((delegate* unmanaged[Stdcall]<IntPtr, char*, int, IntPtr, float*, IntPtr, int, int, void>)Fn(rt, 27))(rt, c, s.Length, fmt, box, brush, 4, 0);     // 4 = colour fonts
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int>)Fn(rt, 49))(rt, IntPtr.Zero, IntPtr.Zero));
            Native.GdiFlush();
        }
        finally { foreach (var x in new[] { brush, fmt, rt, dw, d2 }) if (x != IntPtr.Zero) System.Runtime.InteropServices.Marshal.Release(x); }
    }
}

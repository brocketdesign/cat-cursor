using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

/// Hand-drawn extras around the character: speech bubble, Zzz, hearts, stars, tap marks. Canvas units, y up.
static class Effects
{
    static readonly Color White = Style.Rgb("FAFAF7");
    static readonly FontFamily Bubble = new[] { "Comic Sans MS", "Segoe Print", "Segoe UI Black", "Segoe UI" }.Select(n => { try { return new FontFamily(n); } catch (ArgumentException) { return null; } }).FirstOrDefault(f => f != null) ?? FontFamily.GenericSansSerif;

    /// The hand-written font only knows European letters, and GDI+ doesn't look for others by itself.
    static FontFamily BubbleFor(string s)
    {
        foreach (char c in s ?? "")
        {
            string n = c >= 0x3040 && c < 0x3100 ? "Yu Gothic UI" : c >= 0x2E80 && c < 0xA000 || c >= 0xFF00 && c < 0xFFEF ? (Lang.Now.code.StartsWith("ja") ? "Yu Gothic UI" : "Microsoft YaHei") : c >= 0xAC00 && c < 0xD7B0 ? "Malgun Gothic" : c >= 0x0900 && c < 0x0E00 ? "Nirmala UI" : c >= 0x0E00 && c < 0x0F00 ? "Leelawadee UI" : null;
            if (n == null) continue;
            lock (fonts) { if (!fonts.TryGetValue(n, out var f)) { try { f = new FontFamily(n); } catch (ArgumentException) { f = FontFamily.GenericSansSerif; } fonts[n] = f; } return f; }
        }
        return Bubble;
    }
    static readonly System.Collections.Generic.Dictionary<string, FontFamily> fonts = new System.Collections.Generic.Dictionary<string, FontFamily>();

    public static bool Active(Animator a, Style s = null) => s?.animal == Animal.vader || a.toyShow > 0.02f || a.act == Act.leftPaw || a.act == Act.rightPaw || a.act == Act.bothPaws || a.act == Act.sleep || a.act == Act.meow || a.act == Act.purr || a.act == Act.fall;

    /// Sets up `g` so that canvas units, y up, land on the picture.
    public static void Setup(Graphics g, int h, float scale, float ox = 0, float oy = 0)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.ResetTransform(); g.TranslateTransform(-ox * scale, h + oy * scale); g.ScaleTransform(scale, -scale);
    }
    static float Sin(double x) => (float)Math.Sin(x);
    static float Cos(double x) => (float)Math.Cos(x);
    static Color Fade(Color c, double k) => Color.FromArgb((int)(c.A * Math.Max(0, Math.Min(1, k))), c);
    static Color Grey(double w, double k) => Fade(Color.FromArgb((int)(w * 255), (int)(w * 255), (int)(w * 255)), k);

    public static void Draw(Graphics g, Animator a, RigFrame f, Style s, bool bones = false)
    {
        float t = a.t, hx = f.head.x, hy = f.head.y, top = f.earTop.y; var accent = Style.Rgb(s.accent);
        if (a.toyShow > 0.02f) Toys.Draw(g, a);
        Weapon(g, a, f, s);
        switch (a.act)
        {
            case Act.leftPaw: case Act.rightPaw: case Act.bothPaws:
            {
                if (s.animal == Animal.godzilla || s.animal == Animal.vader) break;
                float k = (t - 0.09f) / 0.3f; if (k <= 0 || k >= 1) break;
                double way = Math.Atan2(Math.Sin(a.heading) * 0.42, Math.Cos(a.heading));
                for (int i = -2; i <= 2; i++)
                {
                    double q = way + i * 0.5; float r0 = 9 + 7 * k, r1 = r0 + 7 * (1 - k * 0.6f), ux = Cos(q), uy = Sin(q) * 0.75f;
                    Line(g, new[] { new PointF(f.paw.x + ux * r0, f.paw.y + uy * r0), new PointF(f.paw.x + ux * r1, f.paw.y + uy * r1) }, Grey(0.1, 1 - k), 1.7f, Fade(White, 0.8 * (1 - k)));
                }
                break;
            }
            case Act.sleep when t > 1.2f:
                for (int i = 0; i < 3; i++)
                {
                    float k = ((t - 1.2f) / 2.7f + i / 3f) % 1;
                    Text(g, "Z", hx + 12 + 17 * k + Sin(k * 7) * 2, top + 2 + 36 * k, 9 + 9 * k, Grey(0.15, Math.Min(1, k * 6) * (1 - k)), White, 0.15f);
                }
                break;
            case Act.meow:
            {
                if (s.animal == Animal.godzilla) break;
                float pop = Math.Min(1, t / 0.13f), fade = Math.Max(0, (t - 0.88f) / 0.22f), size = (0.62f + 0.5f * a.loudness) * (pop < 1 ? pop * 1.12f : 1) * (1 - fade * 0.35f), al = 1 - fade;
                if (size <= 0.05f) break;
                float left = Math.Cos(a.heading) > 0.2 ? 1 : -1, w = Math.Max(60, Width(s.Says, 23) + 28), half = w / 2 * size;
                float x = Math.Min(Math.Max(hx + left * 26, half + 4), Rig.CanvasW - half - 4), y = Math.Min(top + 24, Rig.CanvasH - 21);
                var st = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size, size);
                foreach (var (dx, dy, r) in new[] { (-left * 14, -24f, 4.2f), (-left * 18, -32f, 2.6f) }) Oval(g, new RectangleF(dx - r, dy - r * 0.85f, 2 * r, 1.7f * r), 2, al);
                g.RotateTransform((Sin(t * 18) * 0.02f + 0.02f) * 57.3f);
                Oval(g, new RectangleF(-w / 2, -17, w, 34), 3, al);
                Text(g, s.Says, 0, 0, 23, Grey(0.04, al), null, 0.03f); g.Restore(st);
                break;
            }
            case Act.purr:
            {
                for (int i = 0; i < 4; i++)
                {
                    float k = t / 1.5f - i * 0.16f; if (k <= 0 || k >= 1) continue;
                    Heart(g, hx + (i % 2 == 0 ? 1 : -1) * (17 + i * 4) + Sin(k * 8) * 2, top - 8 + 34 * k, 5.5f + i % 3 * 1.6f, Fade(accent, 1 - k * k), Fade(White, 1 - k * k));
                }
                float v = Sin(t * 45);
                foreach (int side in new[] { -1, 1 }) for (int i = 0; i < 2; i++)
                    {
                        float x = 120 + side * ((i == 0 ? 46 : 51) + v), c = x + side * 10 / 3f;
                        using (var p = Round(Grey(0.45, i == 0 ? 0.75 : 0.35), 1.6f)) g.DrawBezier(p, x, 82, c, 89.3f, c, 96.7f, x, 104);
                    }
                break;
            }
            case Act.fall when t > 0.8f:
            {
                double fade = Math.Min(1, (t - 0.8) * 5) * Math.Min(1, Math.Max(0, (2.6 - t) * 4));
                for (int i = 0; i < 5; i++) { double q = i / 5.0 * 2 * Math.PI + t * 4; Star(g, hx + Cos(q) * 23, hy + 27 + Sin(q) * 7, 4.2f - Sin(q), Fade(accent, fade), Fade(White, fade)); }
                break;
            }
        }
        if (!bones) return;
        var cols = new[] { "E8536B", "4FB3E0", "E8536B", "4FB3E0", "9A6BE8", "E5B437", "62D08C", "62D08C" };
        for (int i = 0; i < f.bones.Count; i++)
        {
            var col = Style.Rgb(cols[i % 8]); var pts = f.bones[i].Select(p => new PointF(p.x, p.y)).ToArray();
            Line(g, pts, col, 1.3f, null);
            using (var p = new Pen(col, 0.7f)) foreach (var q in pts) { g.FillEllipse(Brushes.White, q.X - 1.5f, q.Y - 1.5f, 3, 3); g.DrawEllipse(p, q.X - 1.5f, q.Y - 1.5f, 3, 3); }
        }
    }

    // In-canvas beam and blade effects are attached to projected rig joints.
    static void Weapon(Graphics g, Animator a, RigFrame f, Style s)
    {
        if (s.animal != Animal.godzilla && s.animal != Animal.vader) return;
        bool attack = a.act == Act.leftPaw || a.act == Act.rightPaw || a.act == Act.bothPaws;
        float x = f.attackBase.x, y = f.attackBase.y, t = a.t, dx, dy, length, width, alpha = 1;
        if (s.animal == Animal.godzilla)
        {
            if (!attack && a.act != Act.meow) return;
            float duration = a.act == Act.meow ? 1.1f : 0.42f;
            alpha = Math.Min(1, t / 0.08f) * Math.Min(1, Math.Max(0, duration - t) / 0.10f);
            if (alpha <= 0) return;
            float norm = Math.Max(0.08f, (float)Math.Sqrt(f.attackDir.x * f.attackDir.x + f.attackDir.y * f.attackDir.y));
            dx = f.attackDir.x / norm; dy = f.attackDir.y / norm; length = 85 * Math.Min(1, t / 0.11f); width = 8 + Sin(t * 35) * 1.3f;
        }
        else
        {
            if (a.act == Act.sleep && t > 0.5f) return;
            float sign = Cos(a.heading) > 0 ? 1 : -1, phase = attack ? Math.Min(1, t / 0.42f) : 0;
            double angle = Math.PI / 2 - sign * (0.30 + (attack ? Math.Sin(phase * Math.PI) * 1.9 : 0));
            dx = Cos(angle); dy = Sin(angle); length = 49; width = 3.6f;
        }
        if (dx > 0.001f) length = Math.Min(length, (Rig.CanvasW - 10 - x) / dx);
        if (dx < -0.001f) length = Math.Min(length, (10 - x) / dx);
        if (dy > 0.001f) length = Math.Min(length, (Rig.CanvasH - 10 - y) / dy);
        if (dy < -0.001f) length = Math.Min(length, (10 - y) / dy);
        if (length <= 1) return;
        var points = new[] { new PointF(x, y), new PointF(x + dx * length, y + dy * length) };
        var color = Style.Rgb(s.accent);
        Line(g, points, Fade(color, alpha * 0.18), width * 3.6f, null);
        Line(g, points, Fade(color, alpha * 0.58), width * 1.9f, null);
        Line(g, points, Fade(color, alpha), width, null);
        Line(g, points, Fade(Color.White, alpha), width * 0.44f, null);
    }

    static Pen Round(Color c, float w) => new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    static void Line(Graphics g, PointF[] p, Color c, float w, Color? halo)
    {
        if (halo is Color h) using (var q = Round(h, w + 2.4f)) g.DrawLines(q, p);
        using (var q = Round(c, w)) g.DrawLines(q, p);
    }
    static void Oval(Graphics g, RectangleF r, float w, float al)
    {
        using (var b = new SolidBrush(Fade(Color.White, al))) g.FillEllipse(b, r);
        using (var p = new Pen(Grey(0.04, al), w)) g.DrawEllipse(p, r);
        if (r.Width > 30) using (var p = new Pen(Grey(0.04, al), w * 0.55f)) { var q = r; q.Inflate(0.6f, -1); q.Offset(1.1f, -0.8f); g.DrawEllipse(p, q); }
    }
    static float Width(string s, float size) { using (var p = new GraphicsPath()) { p.AddString(s, BubbleFor(s), (int)FontStyle.Bold, size, new PointF(0, 0), StringFormat.GenericTypographic); return p.GetBounds().Width; } }
    static void Text(Graphics g, string s, float x, float y, float size, Color c, Color? halo, float tilt)
    {
        if (string.IsNullOrEmpty(s) || c.A == 0) return;
        using (var p = new GraphicsPath())
        {
            p.AddString(s, BubbleFor(s), (int)FontStyle.Bold, size, new PointF(0, 0), StringFormat.GenericTypographic);
            var b = p.GetBounds(); var st = g.Save();
            g.TranslateTransform(x, y); g.RotateTransform(tilt * 57.3f); g.ScaleTransform(1, -1); g.TranslateTransform(-b.X - b.Width / 2, -b.Y - b.Height / 2);
            if (halo is Color h) using (var q = Round(Fade(h, c.A / 255.0 * 0.9), size * 0.2f)) g.DrawPath(q, p);
            using (var q = new SolidBrush(c)) g.FillPath(q, p);
            g.Restore(st);
        }
    }
    static void Shape(Graphics g, GraphicsPath p, Color c, Color halo) { using (var q = Round(halo, 2.4f)) g.DrawPath(q, p); using (var b = new SolidBrush(c)) g.FillPath(b, p); }
    static void Heart(Graphics g, float x, float y, float r, Color c, Color halo)
    {
        PointF Q(float a, float b) => new PointF(x + a * r, y + b * r);
        using (var p = new GraphicsPath()) { p.AddBezier(Q(0, -0.9f), Q(-1.5f, 0.1f), Q(-0.8f, 1.25f), Q(0, 0.5f)); p.AddBezier(Q(0, 0.5f), Q(0.8f, 1.25f), Q(1.5f, 0.1f), Q(0, -0.9f)); p.CloseFigure(); Shape(g, p, c, halo); }
    }
    static void Star(Graphics g, float x, float y, float r, Color c, Color halo)
    {
        using (var p = new GraphicsPath())
        {
            p.AddPolygon(Enumerable.Range(0, 10).Select(i => { double q = i / 10.0 * 2 * Math.PI + Math.PI / 2; float k = i % 2 == 0 ? r : r * 0.48f; return new PointF(x + Cos(q) * k, y + Sin(q) * k); }).ToArray());
            Shape(g, p, c, halo);
        }
    }
}

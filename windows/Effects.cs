using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

/// Hand-drawn extras around the character: speech bubble, Zzz, hearts, stars, tap marks. Canvas units, y up.
static class Effects
{
    static readonly Color White = Style.Rgb("FAFAF7"), Ink = Style.Rgb("2B2B2B");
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

    public static bool Active(Animator a) => a.toyShow > 0.02f || a.act == Act.leftPaw || a.act == Act.rightPaw || a.act == Act.bothPaws || a.act == Act.sleep || a.act == Act.meow || a.act == Act.purr || a.act == Act.fall || a.act == Act.wake && a.t < 0.3f;

    /// Sets up `g` so that canvas units, y up, land on the picture.
    public static void Setup(Graphics g, int h, float scale, float ox = 0, float oy = 0)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.ResetTransform(); g.TranslateTransform(-ox * scale, h + oy * scale); g.ScaleTransform(scale, -scale);
    }
    static float Sin(double x) => (float)Math.Sin(x);
    static float Cos(double x) => (float)Math.Cos(x);
    static float Rise(double x) { double k = Math.Min(Math.Max(x, 0), 1); return (float)(k * k * (3 - 2 * k)); }
    static Color Fade(Color c, double k) => Color.FromArgb((int)(c.A * Math.Max(0, Math.Min(1, k))), c);
    static Color Grey(double w, double k) => Fade(Color.FromArgb((int)(w * 255), (int)(w * 255), (int)(w * 255)), k);

    /// Where a paw has come down a ring runs out over the ground, quickly at first, and fades. It lies under the cat.
    public static bool Waves(Animator a) { float u = (a.time - a.landed) / 0.5f; return u >= 0 && u < 1; }
    public static void Wave(Graphics g, Animator a)
    {
        if (!Waves(a)) return;
        var p = Follower.Paw(a.heading, 1); float q = 1 - (a.time - a.landed) / 0.5f, r = 48 * (1 - q * q * q * q), x = 120 + (a.landedAt?.x ?? (float)p.x), y = 58 + (a.landedAt?.y ?? (float)p.y); if (r < 0.1f) return;
        using (var b = new SolidBrush(Grey(0, 0.075 * q))) g.FillEllipse(b, x - r, y - r * Rig.CamS, 2 * r, 2 * r * Rig.CamS);
        using (var b = new Pen(Fade(Style.Rgb("F6F6F3"), 0.95 * q * q), 1.6f)) g.DrawEllipse(b, x - r, y - r * Rig.CamS, 2 * r, 2 * r * Rig.CamS);
    }

    public static void Draw(Graphics g, Animator a, RigFrame f, Style s, bool bones = false)
    {
        float t = a.t, hx = f.head.x, hy = f.head.y, top = f.earTop.y, side = Math.Cos(a.heading) <= 0 ? 1 : -1; var accent = Style.Rgb(s.accent);      // side: which way its body is, seen from its head
        if (a.toyShow > 0.02f) Toys.Draw(g, a);
        switch (a.act)
        {
            case Act.leftPaw: case Act.rightPaw: case Act.bothPaws:
            {
                // Five short strokes shoot out over the ground around the paw. The one that would lie on the leg is left out.
                float k = (t - Animator.Contact) / 0.15f, on = 1 - Rise((k - 0.65f) / 0.35f), r0 = 11 + 12 * k * (2 - k); if (k < 0 || k >= 1) break;
                for (int i = -2; i <= 2; i++)
                {
                    double q = a.heading + i * Math.PI / 5; float r1 = r0 + (i % 2 == 0 ? 9.8f : 6.6f), ux = Cos(q), uy = Sin(q) * Rig.CamS;
                    if (Math.Sin(q) > 0.8) continue;
                    Line(g, new[] { new PointF(f.paw.x + ux * r0, f.paw.y + uy * r0), new PointF(f.paw.x + ux * r1, f.paw.y + uy * r1) }, Fade(Ink, on), 2, Fade(White, on));
                }
                break;
            }
            case Act.sleep when t > 1.06f:
            case Act.wake when t < 0.25f:
            {
                // Every 1.2 seconds a Z leaves the ears and drifts up. It grows and leans over on its way. When the cat wakes up they are gone at once.
                float show = a.act == Act.sleep ? Rise((t - 1.06f) / 0.12f) : 1 - t / 0.25f;
                for (int i = 0; i < 3; i++)
                {
                    float age = (a.time + i * 1.2f) % 3.6f; if (age >= 3.34f) continue;
                    Snore(g, hx + side * (19.9f + 4.96f * age + 2.3f * Sin(1.96f * age)), hy + 22.6f + 9.43f * age, 4.5f + 1.55f * age, Grey(0.23, show * Math.Min(1, Math.Min(age * 2.4f, (3.34f - age) * 1.5f))), White, side * (0.09f * age - 0.02f));
                }
                break;
            }
            case Act.meow:
            {
                // It pops up in front of the ears and shrinks away again.
                float grow = 1 - (float)Math.Pow(1 - Math.Min(1, Math.Max(0, (t - 0.028f) / 0.166f)), 2), k = grow - (float)Math.Pow(Math.Max(0, (t - 0.749f) / 0.262f), 2), loud = 0.65f + 0.5f * a.loudness, size = loud * k, al = Math.Min(1, 4 * k - 1.6f);
                if (k <= 0.4f) break;
                float left = Math.Cos(a.heading) > 0.2 ? 1 : -1, w = Math.Max(60, Width(s.Says, 18) + 20), half = w / 2 * loud;
                float x = Math.Min(Math.Max(hx + left * 28.5f, half + 4), Rig.CanvasW - half - 4), y = Math.Min(top + 28.8f, Rig.CanvasH - 3 - 17 * size);
                var st = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size, size);
                foreach (var (dx, dy, r) in new[] { (-left * 15.1f, -21.6f, 4.1f), (-left * 20.8f, -29f, 2.3f) }) Oval(g, new RectangleF(dx - r, dy - r * 0.76f, 2 * r, 1.52f * r), 1.8f, al, 1.9f);
                Oval(g, new RectangleF(-w / 2, -15.4f, w, 30.8f), 2.6f, al);
                Text(g, s.Says, 0, 0, 18, Grey(0.04, al), null, 0.03f); g.Restore(st);
                break;
            }
            case Act.purr:
            {
                // Hearts beside the ears, two on one side and then one on the other, and a hum around the body.
                float show = Rise((t - 0.4f) / 0.25f) * (1 - Rise((t - 2.22f) / 0.25f));
                for (int i = -2; i < 6; i++)
                {
                    float k = (t - i * 0.425f) / 1.2f, way = (i + 6) % 3 == 2 ? -1 : 1; if (k <= 0 || k >= 1 || show <= 0) continue;
                    float on = show * Math.Min(1, k * 8) * (1 - Rise((k - 0.72f) / 0.28f));
                    Heart(g, hx + way * (26 + 9 * k * k) + 1.2f * Sin(k * 8 + i), hy + 14 + 34 * k, 3.6f + 1.4f * Math.Min(1, k * 2.4f), Fade(accent, on), Fade(White, on));
                }
                // Three lines on each side run outwards from whatever is widest, the head or the hips.
                float hum = Rise((t - 0.195f) / 0.21f) * (1 - Rise((t - 2.145f) / 0.26f)); V2 hip = f.bones[5][0], chest = f.bones[5][2];
                foreach (int way in new[] { -1, 1 }) for (int i = 0; i < 3; i++)
                    {
                        float u = (1.6f * t + i / 3f) % 1, on = hum * Rise(u / 0.245f) * (1 - Rise((u - 0.55f) / 0.45f));
                        float x = Math.Max(way * hx + 32.3f, way * hip.x + 24.5f) + 12.4f * u, y = chest.y + 2.5f, h = 8.8f + 4.2f * u, c = way * (x + 0.6f);
                        using (var p = Round(Grey(0.5, 0.9 * on), 1.6f)) g.DrawBezier(p, way * (x - 1.8f), y - h, c, y - h / 3, c, y + h / 3, way * (x - 1.8f), y + h);
                    }
                break;
            }
            case Act.fall when t > 1.835f:
            {
                // Stars circle over its head. The ring and the stars grow while they appear.
                float on = Rise((t - 1.835f) / 0.215f) * (1 - Rise((t - 3.035f) / 0.1f)), wide = 0.62f + 0.38f * on;
                for (int i = 0; i < 5; i++) { double q = i / 5.0 * 2 * Math.PI - t * 5.345; Star(g, hx + side * Cos(q) * 26 * wide, hy + 41.5f + Sin(q) * 10.5f * wide, (3.7f - 0.8f * Sin(q)) * (0.25f + 0.75f * on), Fade(accent, on), Fade(White, on)); }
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

    static Pen Round(Color c, float w) => new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    static void Line(Graphics g, PointF[] p, Color c, float w, Color? halo)
    {
        if (halo is Color h) using (var q = Round(h, w + 2.4f)) g.DrawLines(q, p);
        using (var q = Round(c, w)) g.DrawLines(q, p);
    }
    static void Oval(Graphics g, RectangleF r, float w, float al, float halo = 0)
    {
        if (halo > 0) using (var p = new Pen(Fade(Color.White, al), w + 2 * halo)) g.DrawEllipse(p, r);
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
    /// A hand-drawn Z.
    static void Snore(Graphics g, float x, float y, float w, Color c, Color halo, float tilt)
    {
        float h = w * 1.19f; PointF Q(float a, float b) => new PointF(x + (a * w * Cos(tilt) - b * h * Sin(tilt)) * 0.5f, y + (a * w * Sin(tilt) + b * h * Cos(tilt)) * 0.5f);
        Line(g, new[] { Q(-1, 0.94f), Q(1, 1), Q(-1, -1), Q(1, -0.9f) }, c, 1.9f, Fade(halo, c.A / 255.0));
    }
    static void Heart(Graphics g, float x, float y, float r, Color c, Color halo)
    {
        PointF Q(float a, float b) => new PointF(x + a * r, y + b * r);
        using (var p = new GraphicsPath()) { p.AddBezier(Q(0, -1.15f), Q(-1.75f, 0.05f), Q(-1, 1.55f), Q(0, 0.62f)); p.AddBezier(Q(0, 0.62f), Q(1, 1.55f), Q(1.75f, 0.05f), Q(0, -1.15f)); p.CloseFigure(); Shape(g, p, c, halo); }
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

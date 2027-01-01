using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using static M;

/// What the character plays with when it is left alone. The same as Toys.swift on the Mac.
enum Plaything { none, any, yarn, mouse, feather, fish }

struct Spot { public V3 p; public float turn; public bool back; }

static class Toys
{
    public static readonly Plaything[] Real = { Plaything.yarn, Plaything.mouse, Plaything.feather, Plaything.fish };
    public static Plaything Read(string s) => Enum.TryParse(s, out Plaything p) && Enum.IsDefined(typeof(Plaything), p) ? p : Plaything.yarn;
    public static Plaything Pick(this Plaything p) => p == Plaything.any ? Real[Math.Min(3, (int)random(0, 4))] : p == Plaything.none ? Plaything.yarn : p;

    /// One tap of the ball: from which side, how far along, and whether it flies up this time.
    static void Bat(float t, out float side, out float q, out bool high) { float c = t / 0.75f; int n = (int)c; side = n % 2 == 0 ? 1 : -1; q = frac(c); high = n % 5 == 4; }

    /// Where the toy is after `t` seconds of play, in cat space. The cat's pose follows the same clock.
    public static Spot At(this Plaything toy, float t)
    {
        var s = new Spot();
        switch (toy)
        {
            case Plaything.mouse:
            {
                float u = t % 5.6f, g = 2 * PI * smooth(u / 2.8f);
                s.p = new V3(48 + 7 * sin(2 * g), 22 * sin(g), 5); s.back = u < 2.8f && cos(g) < 0;
                if (u > 3.1f && u < 4.6f) { s.p.y = sin(t * 42) * 0.7f; s.turn = sin(t * 31) * 0.05f; }
                break;
            }
            case Plaything.feather:
                s.p = new V3(37 + 3 * sin(t * 2.3f), 15 * sin(t * 1.9f), 47 + 9 * sin(t * 3.1f)); s.turn = 0.45f * sin(t * 1.9f + 1.2f) + 0.12f * sin(t * 9); break;
            case Plaything.fish:
            {
                float u = t % 6.4f; V3 floor = new V3(42, 0, 6), held = new V3(-1, 0, 53);
                if (u < 2.1f) { float q = frac(u / 0.7f), hop = 4 * q * (1 - q); s.p = floor + new V3(0, 0, 13 * hop); s.turn = sin(q * 2 * PI) * 0.5f; }
                else if (u < 5.4f) { float k = smooth((u - 2.1f) / 0.4f); s.p = V3.Mix(floor, held, k) + new V3(0, sin(t * 15) * 0.8f * k, sin(t * 15) * 1.2f * k + 10 * sin(k * PI)); s.turn = k * (0.25f + sin(t * 15) * 0.09f); }
                else { float k = smooth((u - 5.4f) / 0.5f); s.p = V3.Mix(held, floor, k) + new V3(0, 0, 10 * sin(k * PI)); s.turn = (1 - k) * 0.25f; }
                break;
            }
            default:
            {
                Bat(t, out float a, out float q, out bool high); float e = 1 - (1 - q) * (1 - q);
                s.p = new V3(42, a * 12 * (1 - 2 * e), 8.5f + (high ? 34 : 4) * 4 * q * (1 - q)); s.turn = -s.p.y / 8.5f; break;
            }
        }
        return s;
    }

    /// The pose that goes with the toy.
    public static void Pose(this Plaything toy, ref Pose p, float t)
    {
        const float floor = global::Pose.Floor; float y = toy.At(t).p.y, z = toy.At(t).p.z;
        V3 root = new V3(-13, 0, -4); float up = 0.35f, curl = 0.1f, side = sin(t * 5) * 0.6f;
        switch (toy)
        {
            case Plaything.mouse:
            {
                float u = t % 5.6f; root = new V3(-13, 0, 3); up = 1;
                if (u < 2.8f)           // low in front, back end wiggling
                {
                    float w = u > 1.7f ? 1 : 0.3f;
                    p.hip = new V3(-18, sin(t * 17) * 2.6f * w, 34); p.chest = new V3(11, 0, 20); p.head = new V3(21, y * 0.22f, 39); p.headPitch = -0.12f; p.headYaw = y * 0.034f;
                    p.fl = new V3(26, 7.5f, floor); p.fr = new V3(26, -7.5f, floor); side = sin(t * 9) * 0.5f;
                }
                else if (u < 3.1f)      // jump
                {
                    p.lift = 15 * sin((u - 2.8f) / 0.3f * PI); p.squash = 0.07f;
                    p.hip = new V3(-15, 0, 34); p.chest = new V3(18, 0, 32); p.head = new V3(29, 0, 54); p.headPitch = -0.25f; p.fl = new V3(36, 7, 20); p.fr = new V3(36, -7, 20); p.flToes = -0.2f; p.frToes = -0.2f;
                }
                else if (u < 4.6f)      // got it
                {
                    float b = sin(t * 12) * 1.3f;
                    p.hip = new V3(-18, 0, 36); p.chest = new V3(15, 0, 20); p.head = new V3(25.5f, 0, 39 + b); p.headPitch = -0.3f + b * 0.04f; p.headRoll = sin(t * 6) * 0.12f;
                    p.fl = new V3(41, 6.5f, 7); p.fr = new V3(41, -6.5f, 7); p.squash = u < 3.25f ? -0.1f : 0; side = sin(t * 11) * 0.5f;
                }
                else { p.hip = new V3(-17, 0, 29); p.chest = new V3(12, 0, 30); p.head = new V3(21, 0, 54); p.headRoll = 0.2f; p.headPitch = -0.1f; p.fl = new V3(24, 8.5f, floor); p.fr = new V3(20, -8.5f, floor); }
                break;
            }
            case Plaything.feather:
            {
                float c = t / 0.7f, q = frac(c); bool jump = (int)c % 4 == 3, left = y > 0;
                p.hip = new V3(-7, 0, 16); p.chest = new V3(3.5f, 0, 38); p.head = new V3(10, y * 0.18f, 67); p.hipR = 1.41f; p.midR = 1.28f; p.chestR = 1.13f; p.bib = 0.4f;
                p.fl = new V3(18, 8, floor); p.fr = new V3(18, -8, floor); p.hl = new V3(8, 17.5f, floor); p.hr = new V3(8, -17.5f, floor); p.headYaw = y * 0.03f; p.headPitch = 0.1f + (z - 47) * 0.02f; p.headRoll = y * 0.01f;
                if (jump && q < 0.6f) { float k = sin(q / 0.6f * PI); p.lift = 9 * k; p.hip.z += 8 * k; p.squash = 0.06f * k; p.fl = new V3(31, y + 5, z - 8); p.fr = new V3(31, y - 5, z - 8); p.flToes = 0.6f; p.frToes = 0.6f; }
                else
                {
                    bool hit = q < 0.45f; var to = hit ? new V3(30, y, z - 6 + 6 * cos(q / 0.45f * PI)) : new V3(23, left ? 8 : -8, 27); float toes = hit ? 0.5f : -0.5f;
                    if (left) { p.fl = to; p.flToes = toes; } else { p.fr = to; p.frToes = toes; }
                }
                break;
            }
            case Plaything.fish:
            {
                float u = t % 6.4f;
                if (u < 2.1f)
                {
                    float q = frac(u / 0.7f); bool left = (int)(u / 0.7f) % 2 == 0;
                    Crouch(ref p); p.head.z += (z - 6) * 0.35f; p.headPitch = -0.3f + (z - 6) * 0.025f;
                    var paw = q < 0.25f ? new V3(38, left ? 3 : -3, 9) : new V3(28, left ? 7 : -7, floor + 14 * smooth((q - 0.6f) / 0.3f)); if (left) p.fl = paw; else p.fr = paw;
                }
                else if (u < 5.4f)      // on its back, hugging and kicking
                {
                    float k = sin(t * 15) * 6;
                    p.rollX = PI * 0.92f; p.lift = 2; p.hip = new V3(-18, 0, 33); p.chest = new V3(13, 0, 34); p.head = new V3(32, 0, 32); p.headPitch = -0.6f; p.headYaw = 0.3f;
                    p.fl = new V3(10, 9, -1); p.fr = new V3(10, -9, -1); p.hl = new V3(-15 + k, 8, 3); p.hr = new V3(-15 - k, -8, 3); p.flToes = -0.7f; p.frToes = -0.7f; p.hlToes = -0.9f; p.hrToes = -0.9f;
                    root = new V3(-14, 0, 0); up = 0; curl = 0.03f;
                }
                else Crouch(ref p);
                break;
            }
            default:
            {
                Bat(t, out float a, out float q, out bool high);
                Crouch(ref p); p.head.y = y * 0.3f; p.headYaw = y * 0.035f; p.headRoll = -y * 0.008f;
                if (high) { p.head.z += (z - 8) * 0.3f; p.headPitch += (z - 8) * 0.022f; }
                V3 hit = new V3(36, a * (12 - 10 * min(1, q / 0.25f)), 11), wait = new V3(30, -a * 13, 7 + 11 * smooth((q - 0.45f) / 0.3f));
                if (q < 0.35f) { if (a > 0) p.fl = hit; else p.fr = hit; }
                if (q > 0.45f) { if (a > 0) { p.fr = wait; p.frToes = -0.4f; } else { p.fl = wait; p.flToes = -0.4f; } }
                break;
            }
        }
        p.Tail(root, up, curl, side, sin(t * 5 - 0.9f) * 0.12f);
    }
    static void Crouch(ref Pose p)
    {
        const float floor = global::Pose.Floor; p.hip = new V3(-11, 0, 17); p.chest = new V3(6, 0, 30); p.head = new V3(18, 0, 54); p.hipR = 1.35f; p.midR = 1.24f; p.chestR = 1.1f; p.bib = 0.6f; p.headPitch = -0.22f;
        p.fl = new V3(19, 8, floor); p.fr = new V3(19, -8, floor); p.hl = new V3(1, 16, floor); p.hr = new V3(1, -16, floor);
    }
    public static bool Happy(this Plaything toy, float t) => toy == Plaything.mouse ? t % 5.6f > 3.2f && t % 5.6f < 4.6f : toy == Plaything.fish && t % 6.4f > 2.6f && t % 6.4f < 5.3f;

    // ---- drawings. Canvas units, y up.
    public static void Draw(Graphics g, Animator a)
    {
        var s = a.toy.At(a.toyTime); float h = a.heading, k = a.toyShow;
        PointF On(V3 v) => new PointF(120 + v.x * cos(h) - v.y * sin(h), 58 + (v.x * sin(h) + v.y * cos(h)) * Rig.CamS + v.z * Rig.CamC);
        PointF p = On(s.p), low = On(new V3(s.p.x, s.p.y, 0)); float far = max(0.4f, 1 - s.p.z / 90), w = a.toy == Plaything.fish ? 26 : 19;
        using (var b = new SolidBrush(Color.FromArgb((int)(clamp01(0.15f * k * far) * 255), 0, 0, 0))) g.FillEllipse(b, low.X - w / 2 * far + 2, low.Y - 4, w * far, 6.5f * far);
        if (a.toy == Plaything.feather)     // the string goes up and fades
        {
            var top = new PointF(120 + (p.X - 120) * 0.45f, Rig.CanvasH - 4); PointF Q(float q) => new PointF(p.X + (top.X - p.X) * q * q, p.Y + (top.Y - p.Y) * q);
            for (int i = 0; i < 14; i++) using (var n = Round(Color.FromArgb((int)(clamp01((1 - i / 14f) * 0.9f * k) * 255), Style.Rgb("8A6A5A")), 1.3f)) g.DrawLine(n, Q(i / 14f), Q((i + 1) / 14f));
        }
        if (k < 0.02f) return;
        var st = g.Save(); g.TranslateTransform(p.X, p.Y); g.ScaleTransform(k * (s.back ? -1 : 1), k); g.RotateTransform(s.turn * (cos(h) <= 0 ? -1 : 1) * 57.29578f); a.toy.Paint(g, a.toyTime); g.Restore(st);
    }
    static Pen Round(Color c, float w) => new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    static PointF P(float x, float y) => new PointF(x, y);
    static GraphicsPath Oval(float x, float y, float rx, float ry) { var p = new GraphicsPath(); p.AddEllipse(x - rx, y - ry, 2 * rx, 2 * ry); return p; }
    static void Bow(GraphicsPath p, PointF a, PointF b, PointF c) => p.AddBezier(a, P(a.X + (b.X - a.X) * 2 / 3, a.Y + (b.Y - a.Y) * 2 / 3), P(c.X + (b.X - c.X) * 2 / 3, c.Y + (b.Y - c.Y) * 2 / 3), c);
    static GraphicsPath Arc(PointF a, PointF b, PointF c) { var p = new GraphicsPath(); Bow(p, a, b, c); return p; }
    static GraphicsPath Curve(PointF a, PointF b, PointF c, PointF d) { var p = new GraphicsPath(); p.AddBezier(a, b, c, d); return p; }

    /// One toy around (0, 0), about 26 units wide.
    public static void Paint(this Plaything toy, Graphics g, float t)
    {
        var all = new List<GraphicsPath>(); GraphicsPath Keep(GraphicsPath p) { all.Add(p); return p; }
        void Edge(params GraphicsPath[] l) { using (var n = Round(Style.Rgb("FAFAF7"), 3.6f)) foreach (var p in l) g.DrawPath(n, p); }
        void Fill(GraphicsPath p, string k) { using (var b = new SolidBrush(Style.Rgb(k))) g.FillPath(b, p); using (var n = Round(Color.FromArgb(56, 0, 0, 0), 0.7f)) g.DrawPath(n, p); }
        void Line(GraphicsPath p, string k, float w, float al = 1) { using (var n = Round(Color.FromArgb((int)(al * 255), Style.Rgb(k)), w)) g.DrawPath(n, p); }
        switch (toy)
        {
            case Plaything.mouse:
            {
                float wag = sin(t * 14) * 3, w = 1.2f + abs(cos(t * 9)) * 3.4f;
                var tail = Keep(Curve(P(-10, -2), P(-15, -5), P(-18, 5 - wag), P(-23, 1 + wag))); var body = Keep(new GraphicsPath()); body.AddBezier(P(13, -2), P(8, 11), P(-11, 12), P(-11, -4)); body.AddBezier(P(-11, -4), P(-9, -6), P(10, -6), P(13, -2)); body.CloseFigure();
                var key = Keep(new GraphicsPath()); key.AddLine(-3, 6, -3, 10); key.StartFigure(); key.AddEllipse(-3 - w, 10, w, 4.4f); key.StartFigure(); key.AddEllipse(-3, 10, w, 4.4f); var ear = Keep(Oval(3.5f, 6, 3.6f, 3.8f));
                Edge(tail, body, ear, key); Line(tail, "E58B98", 1.8f); Line(key, "D9A02B", 1.7f); Fill(body, "9AA6B5"); Fill(ear, "B9C3CF"); Fill(Keep(Oval(3.7f, 5.8f, 2, 2.2f)), "F0A9B4"); Fill(Keep(Oval(8, 1.6f, 1.2f, 1.4f)), "1D1D1F"); Fill(Keep(Oval(13, -1.6f, 1.4f, 1.3f)), "E58B98"); break;
            }
            case Plaything.feather:
            {
                float f = sin(t * 11) * 0.06f; var l = new List<GraphicsPath>(); var turns = new[] { -0.62f - f, 0.62f + f, 0 };
                for (int i = 0; i < 3; i++) { float n = i == 2 ? 19 : 15; var p = Keep(new GraphicsPath()); p.AddBezier(P(0, 0), P(-6.5f, -n * 0.35f), P(-4, -n * 0.9f), P(0, -n)); p.AddBezier(P(0, -n), P(4, -n * 0.9f), P(6.5f, -n * 0.35f), P(0, 0)); p.CloseFigure(); using (var m = new Matrix()) { m.Rotate(turns[i] * 57.29578f); p.Transform(m); } l.Add(p); }
                var bead = Keep(Oval(0, 0, 2.8f, 2.8f)); Edge(l.Concat(new[] { bead }).ToArray()); var cols = new[] { "37A6A0", "F0A33A", "E0567A" }; for (int i = 0; i < 3; i++) Fill(l[i], cols[i]);
                foreach (float q in turns) { var p = Keep(new GraphicsPath()); p.AddLine(0, 0, sin(q) * 11, -cos(q) * 11); Line(p, "FFFFFF", 0.9f, 0.7f); } Fill(bead, "7A4B2E"); break;
            }
            case Plaything.fish:
            {
                float w = sin(t * 13) * 2; var fin = Keep(new GraphicsPath()); fin.AddLine(-8, 0, -16.5f, 6.5f + w); Bow(fin, P(-16.5f, 6.5f + w), P(-12.5f, w), P(-16.5f, -6.5f + w)); fin.CloseFigure();
                var body = Keep(new GraphicsPath()); body.AddBezier(P(14, 0), P(8, 10.5f), P(-4, 9), P(-10, 0)); body.AddBezier(P(-10, 0), P(-4, -9), P(8, -10.5f), P(14, 0)); body.CloseFigure();
                Edge(fin, body); Fill(fin, "F08A4B"); Fill(body, "4FA9D8"); foreach (float x in new[] { -4.5f, -0.5f, 3.5f }) Line(Keep(Arc(P(x, 4.6f), P(x + 2.6f, 0), P(x, -4.6f))), "FFFFFF", 1.2f, 0.75f);
                var eye = Keep(new GraphicsPath()); eye.AddLine(7.6f, 3, 10, 0.6f); eye.StartFigure(); eye.AddLine(10, 3, 7.6f, 0.6f); Line(eye, "1D1D1F", 1.1f); break;
            }
            default:
            {
                string k = Model.Accent; var o = Keep(Oval(0, 0, 8.5f, 8.5f)); var end = Keep(Curve(P(6, -6), P(10, -11), P(12, -1), P(17, -5)));
                Edge(o, end); Line(end, k, 1.5f); Fill(o, k); var st = g.Save(); g.SetClip(o, CombineMode.Intersect);
                foreach (var q in new[] { Arc(P(-2, -8), P(-6, -1), P(-1, 8)), Arc(P(2, -8), P(-1, -1), P(4, 7)) }) Line(Keep(q), "000000", 1, 0.25f);
                foreach (var q in new[] { Arc(P(-8, 3), P(1, 8), P(8, 1)), Arc(P(-8, -1), P(1, 4), P(8, -2)), Arc(P(-7, -5), P(1, 0), P(7, -5)) }) Line(Keep(q), "FFFFFF", 1, 0.6f);
                g.Restore(st); break;
            }
        }
        foreach (var p in all) p.Dispose();
    }
    /// For the tiles in the settings.
    public static Bitmap Picture(Plaything toy, int px)
    {
        var b = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            Effects.Setup(g, px, px / 38f);
            if (toy == Plaything.any) for (int i = 0; i < 4; i++) { var st = g.Save(); g.TranslateTransform(i % 2 == 0 ? 10.3f : 27.7f, i < 2 ? 28 : 9.5f); g.ScaleTransform(0.52f, 0.52f); if (Real[i] == Plaything.feather) g.TranslateTransform(0, 9); Real[i].Paint(g, 0.1f); g.Restore(st); }
            else if (toy == Plaything.none) using (var n = Round(Color.FromArgb(90, 0, 0, 0), 1.7f)) { g.DrawEllipse(n, 9.9f, 9.9f, 18.2f, 18.2f); g.DrawLine(n, 12.6f, 12.6f, 25.4f, 25.4f); }
            else { g.TranslateTransform(19 + (toy == Plaything.mouse ? 3 : 0), 19 + (toy == Plaything.feather ? 9 : toy == Plaything.mouse ? -3 : 0)); g.ScaleTransform(1.05f, 1.05f); toy.Paint(g, 0.1f); }
        }
        return b;
    }
    /// Test sheet: every toy, played with the real springs, a picture every 0.35 s.
    public static void Sheet(string path)
    {
        const int cw = 200, chh = 184, cols = 18;
        using (var o = new Bitmap(cw * 9, chh * 8, PixelFormat.Format32bppPArgb)) using (var g = Graphics.FromImage(o))
        {
            g.Clear(Style.Rgb("F4F4F2"));
            for (int n = 0; n < 4; n++)
            {
                var a = new Animator { heading = n % 2 == 0 ? -2.35f : -0.8f, toys = Real[n] }; a.play(Act.play); var s = Style.Builtins[new[] { 1, 0, 8, 4 }[n]];
                for (int k = 0; k < cols; k++) { for (int i = 0; i < 21; i++) a.step(1 / 60f); using (var to = new Surface(cw, chh)) { Still.Live(to, a, s, cw / 240f); Native.GdiFlush(); g.DrawImage(to.bmp, k % 9 * cw, (n * 2 + k / 9) * chh); } }
            }
            o.Save(path, ImageFormat.Png);
        }
    }
}

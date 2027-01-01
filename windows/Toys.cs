using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using static M;

/// What the character plays with when it is left alone. The same as Toys.swift on the Mac.
enum Plaything { none, any, yarn, mouse, feather, fish, wheel, walnut }

/// One walnut. `u` is the time since it appeared (null: no nut now); `held`, `stuffed`: how far it is into the paws and into the mouth, 0 to 1.
struct Nut { public float? u; public float size, held, turn, stuffed, left, right; public bool gnaw, pleased, chew; }

struct Spot { public V3 p; public float turn; public bool back; }

static class Toys
{
    public static readonly Plaything[] Real = { Plaything.yarn, Plaything.mouse, Plaything.feather, Plaything.fish };
    public static Plaything Read(string s) => Enum.TryParse(s, out Plaything p) && Enum.IsDefined(typeof(Plaything), p) && !p.Rodents() ? p : Plaything.yarn;
    public static Plaything Pick(this Plaything p) => p == Plaything.any ? Real[Math.Min(3, (int)random(0, 4))] : p == Plaything.none ? Plaything.yarn : p;

    /// The toys to choose from. A rodent has its wheel and no use for a cat's toys, so for it any toy means the wheel.
    /// Nothing extra is saved: a cat finds its own toy again after a hamster has been here.
    public static Plaything[] Choices(bool rodent) => rodent ? new[] { Plaything.none, Plaything.wheel } : new[] { Plaything.none, Plaything.any }.Concat(Real).ToArray();
    /// Only for rodents. They have no choice to make: the wheel and the walnut take turns, a new one each time it starts to play.
    public static bool Rodents(this Plaything p) => p == Plaything.wheel || p == Plaything.walnut;
    public static Plaything Suited(this Plaything p, bool rodent) => p == Plaything.none ? p : rodent ? Plaything.wheel : p;

    /// The walnuts after `t` seconds. It finds one, picks it up, gnaws, turning it between bites, and stuffs it into a cheek. The second
    /// goes into the other cheek. Then it sits there, full and pleased, chews, and the cheeks empty before the next round.
    /// Without `pouches` there is one nut, which gets smaller bite by bite until it is gone.
    public static Nut Walnut(float t, bool pouches = true)
    {
        if (!pouches)
        {
            float v = t % 12.6f, bites = max(0, min(v - 1.8f, 7.6f)) / 0.95f, turned = (float)Math.Floor(bites) + smooth((frac(bites) - 0.74f) / 0.24f);
            return new Nut { u = v < 9.75f ? v : (float?)null, held = smooth((v - 1.15f) / 0.45f), gnaw = v > 1.8f && v < 9.4f && frac(bites) < 0.72f, turn = turned * 1.1f, size = 1 - 0.075f * turned,
                stuffed = smooth((v - 9.4f) / 0.3f), pleased = v > 9.9f && v < 12.2f, chew = v > 9.75f && v < 11.2f };
        }
        const float one = 6.4f; float q = t % (2 * one + 3.6f);
        if (q >= 2 * one) { float r = q - 2 * one, k = 1 - smooth((r - 1.3f) / 1.9f); return new Nut { size = 1, left = k, right = k, pleased = r < 1.3f, chew = r > 1.3f && r < 3.3f }; }
        float u = q % one, bite = max(0, min(u - 1.8f, 2.85f)) / 0.95f, full = smooth((u - 4.95f) / 0.25f); bool second = q >= one;
        return new Nut { u = u < 5.2f ? u : (float?)null, size = 1, held = smooth((u - 1.15f) / 0.45f), gnaw = u > 1.8f && u < 4.65f && frac(bite) < 0.72f, turn = ((float)Math.Floor(bite) + smooth((frac(bite) - 0.74f) / 0.24f)) * 1.1f,
            stuffed = smooth((u - 4.75f) / 0.4f), left = second ? 1 : full, right = second ? full : 0, pleased = u > 5.35f };
    }

    /// The running wheel after `t` seconds: how far it has turned, how fast the runner goes (0 to 1) and how far up the rim it is
    /// carried (radians, + is forward). It speeds up, stops dead, and the wheel swings it back and forth before it rests.
    /// Once in a while (`flip`) it stops a moment too late on the first round: the wheel takes it all the way over the top.
    public static (float run, float turn, float speed, float swing, float clock) Wheel(float t, bool flip = false)
    {
        const float period = 10, rate = 5; float u = t % period;
        if (flip && t < period && u > 5.6f) { float x = (u - 5.6f) * 120; int i = Math.Min((int)x, overTop.Length - 2); float g = mix(overTop[i], overTop[i + 1], min(1, x - i)); return (21.75f, g - 21.75f, 0, g + 0.1f * (1 - smooth((u - 5.6f) / 0.2f)), u); }
        float d = max(0, min(u - 5.6f, 0.4f)), done = u < 2.5f ? u * u / 5 : 1.25f + (min(u, 5.6f) - 2.5f) + d - d * d / 0.8f;
        float run = rate * ((float)Math.Floor(t / period) * 4.55f + done) - (flip && t >= period ? 1 : 0);      // (after a flip the wheel goes on from where it stopped)
        float s = max(0, u - 5.85f), swing = -0.45f * (float)Math.Exp(-1.5 * s) * sin(4.4f * s);
        return (run, swing - run, u < 5.6f ? min(1, u / 2.5f) : 1 - d / 0.4f, swing, u);
    }
    /// Over the top: the angle of a weight that holds on to a turning wheel, 120 times a second. It only just gets over, then the paws brake.
    static readonly float[] overTop = Fling();
    static float[] Fling() { var l = new float[560]; float g = 0, v = -5; for (int i = 0; i < l.Length; i++) { l[i] = g; v -= (4.6f * sin(g) + (g < -5 ? 3 : 0.1f) * v) / 120; g += v / 120; } return l; }
    /// Inside radius of the wheel: roomy, so that nose and tail end stay clear of the rim, and more so for a long rat.
    public static float WheelSize(Rodent? k) => 70 + 10 * k.GetValueOrDefault().length;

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
        float y = toy.At(t).p.y, z = toy.At(t).p.z;
        p.tailBase = new V3(-13, 0, -4); p.tailUp = 0.35f; p.tailCurl = 0.1f; p.tailSide = sin(t * 5) * 0.6f; p.tailSideCurl = sin(t * 5 - 0.9f) * 0.12f;
        switch (toy)
        {
            case Plaything.mouse:
            {
                float u = t % 5.6f; p.tailBase = new V3(-11, 0, 5); p.tailUp = 1;
                if (u < 2.8f)           // low in front, back end wiggling
                {
                    float w = u > 1.7f ? 1 : 0.3f;
                    p.hip = new V3(-15, sin(t * 17) * 2.6f * w, 33); p.chest = new V3(9, 0, 20); p.head = new V3(20, y * 0.22f, 35); p.headPitch = -0.12f; p.headYaw = y * 0.034f;
                    p.fl = new V3(25, 6, 5); p.fr = new V3(25, -6, 5); p.tailSide = sin(t * 9) * 0.5f;
                }
                else if (u < 3.1f)      // jump
                {
                    p.lift = 15 * sin((u - 2.8f) / 0.3f * PI); p.squash = 0.07f;
                    p.hip = new V3(-10, 0, 35); p.chest = new V3(15, 0, 33); p.head = new V3(28, 0, 49); p.headPitch = -0.25f; p.fl = new V3(36, 6, 20); p.fr = new V3(36, -6, 20);
                }
                else if (u < 4.6f)      // got it
                {
                    float b = sin(t * 12) * 1.3f;
                    p.hip = new V3(-13, 0, 36); p.chest = new V3(15, 0, 21); p.head = new V3(25, 0, 38 + b); p.headPitch = -0.3f + b * 0.04f; p.headRoll = sin(t * 6) * 0.12f;
                    p.fl = new V3(42, 6, 7); p.fr = new V3(42, -6, 7); p.squash = u < 3.25f ? -0.1f : 0; p.tailSide = sin(t * 11) * 0.5f;
                }
                else { p.hip = new V3(-14, 0, 28); p.chest = new V3(6, 0, 29); p.head = new V3(17, 0, 51); p.headRoll = 0.2f; p.headPitch = -0.1f; p.fl = new V3(24, 7, 5); p.fr = new V3(20, -7, 5); }
                break;
            }
            case Plaything.feather:
            {
                float c = t / 0.7f, q = frac(c); bool jump = (int)c % 4 == 3, left = y > 0;
                p.hip = new V3(-9, 0, 18); p.chest = new V3(3, 0, 38); p.head = new V3(9, y * 0.18f, 63); p.hipR = 18; p.chestR = 14;
                p.fl = new V3(13, 6, 5); p.fr = new V3(13, -6, 5); p.hl = new V3(3, 11, 5); p.hr = new V3(3, -11, 5); p.headYaw = y * 0.03f; p.headPitch = 0.1f + (z - 47) * 0.02f; p.headRoll = y * 0.01f;
                if (jump && q < 0.6f) { float k = sin(q / 0.6f * PI); p.lift = 9 * k; p.hip.z += 8 * k; p.squash = 0.06f * k; p.fl = new V3(31, y + 5, z - 8); p.fr = new V3(31, y - 5, z - 8); }
                else { var to = q < 0.45f ? new V3(30, y, z - 6 + 6 * cos(q / 0.45f * PI)) : new V3(23, left ? 8 : -8, 27); if (left) p.fl = to; else p.fr = to; }
                break;
            }
            case Plaything.fish:
            {
                float u = t % 6.4f;
                if (u < 2.1f)
                {
                    float q = frac(u / 0.7f); bool left = (int)(u / 0.7f) % 2 == 0;
                    Crouch(ref p); p.head.z += (z - 6) * 0.35f; p.headPitch = -0.3f + (z - 6) * 0.025f;
                    var paw = q < 0.25f ? new V3(38, left ? 3 : -3, 9) : new V3(28, left ? 7 : -7, 5 + 14 * smooth((q - 0.6f) / 0.3f)); if (left) p.fl = paw; else p.fr = paw;
                }
                else if (u < 5.4f)      // on its back, hugging and kicking
                {
                    float k = sin(t * 15) * 6;
                    p.rollX = PI * 0.92f; p.lift = 2; p.hip = new V3(-16, 0, 33); p.chest = new V3(12, 0, 34); p.head = new V3(31, 0, 33); p.headPitch = -0.6f; p.headYaw = 0.3f;
                    p.fl = new V3(13, 9, -4); p.fr = new V3(13, -9, -4); p.hl = new V3(-15 + k, 7, -2); p.hr = new V3(-15 - k, -7, -2); p.tailUp = 0; p.tailCurl = 0.03f; p.tailBase = new V3(-13, 0, 0);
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
                if (q > 0.45f) { if (a > 0) p.fr = wait; else p.fl = wait; }
                break;
            }
        }
    }
    static void Crouch(ref Pose p)
    {
        p.hip = new V3(-11, 0, 18); p.chest = new V3(6, 0, 30); p.head = new V3(17, 0, 50); p.hipR = 18; p.chestR = 14; p.headPitch = -0.22f;
        p.fl = new V3(19, 7, 5); p.fr = new V3(19, -7, 5); p.hl = new V3(-1, 11, 5); p.hr = new V3(-1, -11, 5);
    }
    public static bool Happy(this Plaything toy, float t, bool pouches = true) => toy == Plaything.wheel ? t % 10 > 7.8f && t % 10 < 9.6f : toy == Plaything.walnut ? Walnut(t, pouches).pleased : toy == Plaything.mouse ? t % 5.6f > 3.2f && t % 5.6f < 4.6f : toy == Plaything.fish && t % 6.4f > 2.6f && t % 6.4f < 5.3f;

    // ---- drawings. Canvas units, y up.
    public static void Draw(Graphics g, Animator a)
    {
        if (a.toy == Plaything.wheel) { DrawWheel(g, a); return; }
        if (a.toy == Plaything.walnut) { DrawWalnut(g, a); return; }
        var s = a.toy.At(a.toyTime); float h = a.heading, k = a.toyShow;
        PointF On(V3 v) => new PointF(120 + v.x * cos(h) - v.y * sin(h), 58 + (v.x * sin(h) + v.y * cos(h)) * 0.42f + v.z * 0.9075f);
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
    static readonly V3 nutFloor = new V3(37, 0, 7.5f);
    static int Alpha(float x) => (int)(clamp01(x) * 255);
    /// On the floor, then between the paws. It follows the real paws, not the clock, so it never slips out of them.
    static void DrawWalnut(Graphics g, Animator a)
    {
        var n = Walnut(a.toyTime, a.kin?.Pouches ?? true); float h = a.heading + a.spin, k = a.toyShow; if (!(n.u is float u)) return;
        PointF On(V3 q) => new PointF(120 + q.x * cos(h) - q.y * sin(h), 58 + (q.x * sin(h) + q.y * cos(h)) * 0.42f + q.z * 0.9075f);
        V3 paws = (a.pose.fl + a.pose.fr) * 0.5f + new V3(5, 0, 1), v = nutFloor + (paws - nutFloor) * n.held + new V3(-3, 0, 5) * n.stuffed;
        PointF p = On(v), low = On(new V3(v.x, v.y, 0)); float far = max(0, 1 - v.z / 26), size = k * smooth(u / 0.25f) * (1 - n.stuffed) * n.size;
        using (var b = new SolidBrush(Color.FromArgb(Alpha(0.15f * k * far), 0, 0, 0))) g.FillEllipse(b, low.X - 8, low.Y - 4, 20, 6.5f);
        if (n.gnaw) for (int i = 0; i < 4; i++)                          // crumbs
            {
                float q = frac(a.toyTime * 1.9f + i * 0.27f), side = i % 2 == 0 ? 1 : -1, r = 1.5f - 0.6f * q; var d = On(v + new V3(4 + 5 * q, side * (3 + i + 7 * q), 5 + 6 * q - 32 * q * q));
                using (var b = new SolidBrush(Color.FromArgb(Alpha(k * (1 - q * q)), Style.Rgb(i < 2 ? "A8703C" : "E8C48E")))) g.FillEllipse(b, d.X - r, d.Y - r, 2 * r, 2 * r);
            }
        if (size <= 0.02f) return;
        var st = g.Save(); g.TranslateTransform(p.X, p.Y); g.ScaleTransform(size, size); g.RotateTransform((0.35f + n.turn) * 57.29578f); Plaything.walnut.Paint(g, 0); g.Restore(st);
    }
    /// The runner is inside the wheel: all of it is drawn behind, except the near rim, which passes in front (`near`).
    public static void DrawWheel(Graphics g, Animator a, bool near = false)
    {
        float h = a.heading + a.spin, r = WheelSize(a.kin), k = a.toyShow, turn = Wheel(a.toyTime, a.flips).turn, far = cos(h) < 0 ? -13 : 13;
        PointF On(float x, float y, float z) => new PointF(120 + (x * cos(h) - y * sin(h)) * k, 58 + ((x * sin(h) + y * cos(h)) * 0.42f + z * 0.9075f) * k);
        PointF Rim(float y, float q, float d) => On(d * cos(q), y, r + d * sin(q));
        GraphicsPath Ring(float y) { var p = new GraphicsPath(); p.AddPolygon(Enumerable.Range(0, 72).Select(i => Rim(y, i / 36f * PI, r + 2.5f)).ToArray()); return p; }
        GraphicsPath Bars(IEnumerable<(PointF u, PointF v)> l) { var p = new GraphicsPath(); foreach (var (u, v) in l) { p.StartFigure(); p.AddLine(u, v); } return p; }
        void Stroke(GraphicsPath p, string hex, float w) { using (var n = Round(Style.Rgb(hex), w * k)) g.DrawPath(n, p); }
        string white = "FAFAF7", rim = Model.Accent; bool grown = a.toyShow > 0.93f;      // while it pops in or away it is too small to stand around anyone, so the near rim stays behind too
        if (near == grown) using (var front = Ring(-far)) { Stroke(front, white, 9); Stroke(front, rim, 4.6f); }
        if (near) return;
        var low = On(0, 0, -4); float wide = r * 1.7f * k; using (var b = new SolidBrush(Color.FromArgb(Alpha(0.13f * k), 0, 0, 0))) g.FillEllipse(b, low.X - wide / 2 + 4, low.Y - 7 * k, wide, 13 * k);
        PointF axle = On(0, far * 1.25f, r), foot1 = On(-r * 0.62f, far * 1.25f, -5), foot2 = On(r * 0.62f, far * 1.25f, -5);
        using (var stand = Bars(new[] { (axle, foot1), (axle, foot2), (On(-r * 0.74f, far * 1.25f, -5), On(r * 0.74f, far * 1.25f, -5)) })) using (var back = Ring(far))
        using (var rungs = Bars(Enumerable.Range(0, 26).Select(i => { float q = turn + i * 2 * PI / 26; return (Rim(far, q, r + 1.5f), Rim(-far, q, r + 1.5f)); })))
        using (var spokes = Bars(Enumerable.Range(0, 6).Select(i => (Rim(far, 0, 0), Rim(far, turn + i * PI / 3, r)))))
        {
            Stroke(stand, white, 6); Stroke(back, white, 9); Stroke(rungs, white, 6); Stroke(spokes, white, 6);
            Stroke(stand, "8A6A5A", 3); Stroke(spokes, "D9C7AE", 2); Stroke(back, rim, 4.6f); Stroke(rungs, "E9DAC3", 2.8f);
        }
        using (var b = new SolidBrush(Style.Rgb(rim))) g.FillEllipse(b, axle.X - 4.5f * k, axle.Y - 4.5f * k, 9 * k, 9 * k);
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
            case Plaything.wheel:
            {
                var rim = Keep(Oval(0, 1.5f, 12, 12)); var stand = Keep(new GraphicsPath()); stand.AddLines(new[] { P(-8, -14), P(0, 1.5f), P(8, -14) }); stand.StartFigure(); stand.AddLine(-10, -14, 10, -14);
                Edge(stand, rim); Line(stand, "8A6A5A", 2.2f); var spokes = Keep(new GraphicsPath()); for (int i = 0; i < 6; i++) { float q = t + i * PI / 3; spokes.StartFigure(); spokes.AddLine(0, 1.5f, cos(q) * 11, 1.5f + sin(q) * 11); }
                Line(spokes, "D9C7AE", 1.4f); Line(rim, Model.Accent, 3); Fill(Keep(Oval(0, 1.5f, 2.6f, 2.6f)), Model.Accent); break;
            }
            case Plaything.walnut:
            {
                var shell = Keep(Oval(0, 0, 9.2f, 8)); const string dark = "8A5930";
                Edge(shell); Fill(shell, "CB9559"); var st = g.Save(); g.SetClip(shell, CombineMode.Intersect);
                using (var b = new SolidBrush(Color.FromArgb(191, Style.Rgb("E3B77E")))) g.FillPath(b, Keep(Oval(-2.5f, 4, 5.5f, 3)));
                foreach (var q in new[] { Arc(P(-7, 3.5f), P(-4.5f, 1.8f), P(-3.5f, 4.6f)), Arc(P(-1.5f, 6.5f), P(0, 2.4f), P(2.5f, 4.4f)), Arc(P(4.6f, 5), P(4.4f, 2.2f), P(7.4f, 2.4f)), Arc(P(-7, -3.2f), P(-4.6f, -1.8f), P(-3.6f, -4.8f)), Arc(P(-1, -3), P(1.4f, -5), P(2, -6.6f)), Arc(P(4, -2.8f), P(5, -4.6f), P(7, -2.8f)) }) Line(Keep(q), dark, 1, 0.65f);
                g.Restore(st); Line(Keep(Curve(P(-9, 0), P(-3, 1.6f), P(3, -1.6f), P(9, 0))), dark, 1.6f); break;      // the seam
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
            else if (toy == Plaything.wheel) { g.TranslateTransform(16.7f, 20.5f); toy.Paint(g, 0.1f); g.TranslateTransform(11, -10.5f); g.ScaleTransform(0.72f, 0.72f); g.RotateTransform(20); Plaything.walnut.Paint(g, 0); }      // stands for both of a rodent's pastimes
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

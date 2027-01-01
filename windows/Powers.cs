using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;

enum Power { none, lightning, fire, ice, quake, shadow, stars }
enum Glow { bolt, flame, flake, star, ring, smoke, rock, core }

/// One glowing or solid thing: a line between two points with a radius at each end.
[StructLayout(LayoutKind.Sequential)]
struct Spark
{
    public V4 ab;           // x, y, x, y
    public V4 color;
    public V4 shape;        // radius a, radius b, kind, turn
    /// How far the shader draws around the line.
    public double Pad { get { double r = Math.Max(shape.x, shape.y); return shape.z == 0 ? r * 4 + 3 : r * 1.5 + 2; } }
}

/// What a hero leaves behind: lightning, flames, snow, stones, smoke or stars. Works in points, y up.
sealed class Powers
{
    sealed class Bit { public P2 p, v; public double age, life, r, grow, turn, spin, fall, floor; public Glow kind; public V4 color; }
    sealed class Arc { public P2[] pts; public double age, life, w; public V4 color; }
    sealed class Spot { public P2 p; public double t; public bool on; }
    readonly List<Bit> bits = new List<Bit>(); readonly List<Arc> arcs = new List<Arc>(); readonly List<Spot> trail = new List<Spot>();
    readonly double[,] strands = new double[4, 64]; double clock, owed, nextIdle = 1.5, strandAt = -1; Power kind;

    public bool Empty => bits.Count == 0 && arcs.Count == 0 && !trail.Any(x => x.on);
    public void Clear() { bits.Clear(); arcs.Clear(); trail.Clear(); }

    static V4 C(string hex, float a) { var c = Style.Vec(hex); c.w = a; return c; }
    static double R(double a, double b) => M.random(a, b);
    static bool Coin => R(0, 1) < 0.5;

    /// `feet` is where the hero stands, `k` points per rig unit, `drift` moves everything (the preview runs on the spot).
    public void Step(double dt, Power power, Style s, P2 feet, double k, Act act, Act? cue, P2 paw, P2 drift = default, bool quiet = false)
    {
        if (power != kind) { Clear(); kind = power; }
        clock += dt; V4 main = Style.Vec(s.accent), second = Style.Vec(s.accessoryColor); double f = Math.Exp(-2.2 * dt);
        foreach (var b in bits)
        {
            b.age += dt; b.v.y -= b.fall * k * dt; b.p.x += (b.v.x + drift.x) * dt; b.p.y += (b.v.y + drift.y) * dt;
            if (b.fall > 0 && b.p.y < b.floor) { b.p.y = b.floor; b.v.y *= -0.35; b.v.x *= 0.6; }
            b.v.x *= f; if (b.fall == 0) b.v.y *= f;
            b.r += b.grow * k * dt; b.turn += b.spin * dt;
        }
        bits.RemoveAll(b => b.age >= b.life || b.r <= 0);
        foreach (var a in arcs) { a.age += dt; for (int j = 0; j < a.pts.Length; j++) { a.pts[j].x += drift.x * dt; a.pts[j].y += drift.y * dt; } }
        arcs.RemoveAll(a => a.age >= a.life);
        foreach (var x in trail) { x.p.x += drift.x * dt; x.p.y += drift.y * dt; }
        trail.RemoveAll(x => clock - x.t > 0.34);
        if (power == Power.none || quiet) return;

        var last = trail.Count > 0 ? trail[trail.Count - 1].p : feet; double dx = feet.x - last.x, dy = feet.y - last.y, dist = M.hypot(dx, dy), speed = dist / Math.Max(dt, 0.001) / k;
        bool fast = act == Act.run || (act == Act.drag || act == Act.walk) && speed > 170;
        trail.Add(new Spot { p = feet, t = clock, on = fast });
        var body = new P2(feet.x, feet.y + 30 * k);

        if (fast && power != Power.lightning && dist < 600)
        {
            owed += Math.Min(16, dist / k / (power == Power.fire ? 3.2 : power == Power.shadow ? 4.5 : 6) + 0.25);
            for (; owed >= 1; owed--)
            {
                double u = R(0, 1); var at = new P2(last.x + dx * u + R(-9, 9) * k, last.y + dy * u + R(8, 48) * k);
                switch (power)
                {
                    case Power.fire: Flame(at, k, main, second); break;
                    case Power.ice:
                        if (R(0, 1) < 0.55) bits.Add(new Bit { p = at, v = new P2(R(-20, 20) * k, R(-25, 15) * k), life = R(0.6, 1.1), r = R(3, 6.5) * k, grow = -1, turn = R(0, 3), spin = R(-2, 2), kind = Glow.flake, color = main });
                        else bits.Add(new Bit { p = new P2(at.x, feet.y + R(-2, 5) * k), life = 0.9, r = R(4, 8) * k, grow = -4, kind = Glow.smoke, color = C("EAF8FF", 0.55f) });
                        break;
                    case Power.quake:
                        if (R(0, 1) < 0.35) Rock(new P2(at.x, feet.y + 3 * k), k, new P2(R(-60, 60) * k, R(60, 150) * k), feet.y + R(-6, 4) * k);
                        else bits.Add(new Bit { p = new P2(at.x, feet.y + R(0, 6) * k), v = new P2(R(-14, 14) * k, R(5, 24) * k), life = 0.55, r = R(4, 8) * k, grow = 12, kind = Glow.smoke, color = C("CBB79C", 0.5f) });
                        break;
                    case Power.shadow: Smoke(at, k, main, second); break;
                    case Power.stars: bits.Add(new Bit { p = at, v = new P2(R(-18, 18) * k, R(-18, 18) * k), life = R(0.5, 1), r = R(6, 13) * k, grow = -7, turn = R(-0.4, 0.4), spin = R(-1, 1), kind = Glow.star, color = R(0, 1) < 0.65 ? main : second }); break;
                }
            }
        }
        // Lightning: the path just run, redrawn with new kinks many times a second.
        if (clock - strandAt > 0.045) { strandAt = clock; for (int n = 0; n < 4; n++) for (int i = 0; i < 64; i++) strands[n, i] = R(-1, 1); }

        // Tapping lets the power out.
        if (cue == Act.leftPaw || cue == Act.rightPaw || cue == Act.bothPaws) Burst(paw, k, main, second, cue == Act.bothPaws ? 1.5 : 1, feet.y);
        if (cue == Act.meow || cue == Act.fall) Burst(body, k, main, second, 1.3, feet.y);

        // Standing still, a little of it leaks out now and then.
        if ((act == Act.idle || act == Act.sit) && clock > nextIdle)
        {
            nextIdle = clock + R(0.35, 1.1); double side = Coin ? 1 : -1; var at = new P2(body.x + side * R(16, 34) * k, body.y + R(-18, 26) * k);
            switch (power)
            {
                case Power.lightning: Bolt(at, new P2(at.x + side * R(8, 20) * k, at.y + R(-20, 20) * k), k, 0.16, Coin ? main : second, k); break;
                case Power.fire: Flame(at, k * 0.7, main, second); break;
                case Power.ice: bits.Add(new Bit { p = new P2(at.x, at.y + 26 * k), v = new P2(R(-6, 6) * k, -22 * k), life = 1.6, r = 4 * k, grow = -1.5, spin = 1, kind = Glow.flake, color = main }); break;
                case Power.shadow: Smoke(new P2(at.x, feet.y + 6 * k), k * 0.8, main, second); break;
                case Power.stars: bits.Add(new Bit { p = at, v = new P2(0, 9 * k), life = 0.9, r = 9 * k, grow = -5, spin = 0.8, kind = Glow.star, color = main }); break;
            }
        }
    }

    Bit Flame(P2 p, double k, V4 a, V4 b) { var x = new Bit { p = p, v = new P2(R(-14, 14) * k, R(28, 85) * k), life = R(0.3, 0.62), r = R(9, 17) * k, grow = -20, kind = Glow.flame, color = R(0, 1) < 0.6 ? a : b }; bits.Add(x); return x; }
    Bit Smoke(P2 p, double k, V4 a, V4 b) { var c = R(0, 1) < 0.7 ? b : a; c.w = 0.55f; var x = new Bit { p = p, v = new P2(R(-16, 16) * k, R(2, 26) * k), life = R(0.5, 0.95), r = R(9, 16) * k, grow = 12, turn = R(0, 6), spin = R(-2, 2), kind = Glow.smoke, color = c }; bits.Add(x); return x; }
    void Rock(P2 p, double k, P2 v, double floor) => bits.Add(new Bit { p = p, v = v, life = R(0.55, 0.9), r = R(4, 8) * k, grow = -1, turn = R(0, 6), spin = R(-9, 9), kind = Glow.rock, color = C("8B7B6B", 1), fall = 620, floor = floor });
    void Bolt(P2 a, P2 b, double w, double life, V4 c, double k)
    {
        const int n = 7; double dx = b.x - a.x, dy = b.y - a.y, l = Math.Max(M.hypot(dx, dy), 1); var pts = new P2[n + 1];
        for (int i = 0; i <= n; i++) { double u = (double)i / n, j = i == 0 || i == n ? 0 : R(-1, 1) * Math.Min(9 * k, l * 0.2); pts[i] = new P2(a.x + dx * u - dy / l * j, a.y + dy * u + dx / l * j); }
        arcs.Add(new Arc { pts = pts, life = life, w = w, color = c });
    }
    void Burst(P2 p, double k, V4 a, V4 b, double big, double floor)
    {
        void Around(double count, Action<double, int> f) { int n = (int)count; double off = R(0, 6); for (int i = 0; i < n; i++) f(off + (double)i / n * 2 * Math.PI + R(-0.2, 0.2), i); }
        switch (kind)
        {
            case Power.lightning:
                Around(7 * big, (g, i) => { double l = R(26, 52) * k * big; Bolt(p, new P2(p.x + Math.Cos(g) * l, p.y + Math.Sin(g) * l * 0.75), 1.5 * k, R(0.14, 0.3), i % 2 == 0 ? a : b, k); });
                bits.Add(new Bit { p = p, life = 0.22, r = 6 * k, grow = 130 * big, kind = Glow.ring, color = a }); break;
            case Power.fire: Around(16 * big, (g, i) => Flame(p, k, a, b).v = new P2(Math.Cos(g) * R(50, 130) * k * big, Math.Sin(g) * R(30, 80) * k * big + 35 * k)); break;
            case Power.ice:
                Around(8 * big, (g, i) => { double l = R(16, 30) * k * big; arcs.Add(new Arc { pts = new[] { p, new P2(p.x + Math.Cos(g) * l, p.y + Math.Sin(g) * l * 0.7) }, life = 0.4, w = 2.6 * k, color = a }); });
                Around(8 * big, (g, i) => bits.Add(new Bit { p = p, v = new P2(Math.Cos(g) * R(40, 110) * k, Math.Sin(g) * R(30, 80) * k + 20 * k), life = 0.75, r = R(4, 7) * k, grow = -3, spin = R(-4, 4), kind = Glow.flake, color = a })); break;
            case Power.quake:
                for (int i = 0; i < 2; i++) bits.Add(new Bit { p = p, life = 0.42 + i * 0.14, r = (4 - i * 2) * k + 1, grow = (120 - i * 35) * big, kind = Glow.ring, color = i == 0 ? a : b });
                Around(9 * big, (g, i) => Rock(p, k, new P2(Math.Cos(g) * R(50, 130) * k, R(110, 230) * k * big), floor + R(-10, 4) * k)); break;
            case Power.shadow: Around(12 * big, (g, i) => Smoke(p, k, a, b).v = new P2(Math.Cos(g) * R(40, 100) * k * big, Math.Sin(g) * R(25, 60) * k * big)); break;
            case Power.stars: Around(12 * big, (g, i) => bits.Add(new Bit { p = p, v = new P2(Math.Cos(g) * R(60, 150) * k * big, Math.Sin(g) * R(50, 110) * k * big), life = R(0.45, 0.8), r = R(8, 15) * k, grow = -9, turn = R(-0.5, 0.5), spin = R(-2, 2), kind = Glow.star, color = i % 3 == 0 ? b : a })); break;
        }
    }

    /// Everything to draw, furthest back first.
    public List<Spark> Sparks(Style s, double k)
    {
        List<Spark> l = new List<Spark>(), cores = new List<Spark>(); V4 main = Style.Vec(s.accent), second = Style.Vec(s.accessoryColor);
        void Seg(P2 a, P2 b, double ra, double rb, V4 c, Glow g, double turn = 0)
        {
            var q = new Spark { ab = new V4((float)a.x, (float)a.y, (float)b.x, (float)b.y), color = c, shape = new V4((float)ra, (float)rb, (float)g, (float)turn) }; l.Add(q);
            if (g == Glow.bolt) { q.shape.z = (float)Glow.core; cores.Add(q); }        // white middles go on last, so they never break at a kink
        }
        if (kind == Power.lightning && trail.Count > 2)
        {
            // Points along the path at even distances, so the kinks are the same size at every speed.
            var path = new List<(P2 p, double age)>(); double carry = 0, gap = 13 * k;
            for (int i = trail.Count - 1; i > 0; i--)
            {
                P2 a = trail[i].p, b = trail[i - 1].p; double d = M.hypot(b.x - a.x, b.y - a.y); if (!trail[i].on || d <= 0.01 || d >= 900) continue;
                for (; carry <= d && path.Count < 62; carry += gap) { double u = carry / d; path.Add((new P2(a.x + (b.x - a.x) * u, a.y + (b.y - a.y) * u), clock - trail[i].t)); }
                carry -= d;
            }
            for (int n = 0; n < 4 && path.Count > 1; n++)
            {
                double high = new[] { 50.0, 34, 20, 8 }[n];
                P2 At(int i) { double off = Math.Min(1, i / 3.0); return new P2(path[i].p.x + strands[(n + 1) % 4, i] * 6 * k * off, path[i].p.y + (high + strands[n, i] * 11 * off) * k); }
                for (int i = 0; i < path.Count - 1; i++)
                {
                    double f = Math.Max(0, 1 - path[i].age / 0.34), g = Math.Max(0, 1 - path[i + 1].age / 0.34), w = n == 1 ? 3 : 2; if (f <= 0.02) break;
                    var c = n % 2 == 0 ? main : second; c.w = (float)Math.Min(1, f * 1.6); Seg(At(i), At(i + 1), w * k * f, w * k * g, c, Glow.bolt);
                    if (i > 1 && Math.Abs(strands[(n + 2) % 4, i]) > 0.86) { var q = At(i); Seg(q, new P2(q.x + strands[n, i + 1] * 18 * k, q.y + strands[(n + 3) % 4, i] * 20 * k), 1.1 * k * f, 0.3 * k, c, Glow.bolt); }
                }
            }
        }
        foreach (var b in bits) { var c = b.color; c.w *= (float)Math.Min(1, (1 - b.age / b.life) * (b.kind == Glow.smoke ? 1.2 : 2.2)); Seg(b.p, b.p, b.r, b.r, c, b.kind, b.turn); }
        foreach (var a in arcs)
        {
            double f = 1 - a.age / a.life, n = a.pts.Length - 1; var c = a.color; c.w = (float)Math.Min(1, f * 1.8);
            for (int i = 0; i < n; i++) Seg(a.pts[i], a.pts[i + 1], a.w * (1 - i / n * 0.8), a.w * (1 - (i + 1) / n * 0.8), c, Glow.bolt);
        }
        l.AddRange(cores); return l;
    }

    /// A small sign for the settings: the power itself, in the style's colours.
    public static Bitmap Picture(Power p, Style s, int px)
    {
        V4 a = Style.Vec(s.accent), b = Style.Vec(s.accessoryColor); var l = new List<Spark>();
        void Add(Glow g, double x, double y, double r, V4 c, double turn = 0, double x2 = -1, double y2 = -1, double r2 = -1) => l.Add(new Spark { ab = new V4((float)x, (float)y, (float)(x2 < 0 ? x : x2), (float)(y2 < 0 ? y : y2)), color = c, shape = new V4((float)r, (float)(r2 < 0 ? r : r2), (float)g, (float)turn) });
        switch (p)
        {
            case Power.none:
                var i = new Bitmap(px, px, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(i)) using (var pen = new Pen(Color.FromArgb(110, 0, 0, 0), px * 0.07f)) { g.SmoothingMode = SmoothingMode.AntiAlias; float m = px * 0.25f, w = px - 2 * m; g.DrawEllipse(pen, m, m, w, w); g.DrawLine(pen, m + w * 0.15f, m + w * 0.85f, m + w * 0.85f, m + w * 0.15f); }
                return i;
            case Power.lightning:
                foreach (var g in new[] { Glow.bolt, Glow.core }) { Add(g, 29, 43, 2.6, a, 0, 19, 26, 2.6); Add(g, 19, 26, 2.6, a, 0, 30, 25, 2.6); Add(g, 30, 25, 2.6, a, 0, 20, 6, 0.8); } break;
            case Power.fire: Add(Glow.flame, 17, 19, 11, b); Add(Glow.flame, 33, 18, 10, b); Add(Glow.flame, 25, 23, 16, a); break;
            case Power.ice: Add(Glow.flake, 25, 25, 18, a, 0.52); break;
            case Power.quake: Add(Glow.ring, 25, 15, 20, a); var stone = C("8B7B6B", 1); Add(Glow.rock, 14, 27, 7, stone, 0.4); Add(Glow.rock, 36, 29, 6, stone, 1.1); Add(Glow.rock, 25, 36, 8, stone, 0.2); break;
            case Power.shadow: Add(Glow.smoke, 18, 21, 15, b, 0.6); Add(Glow.smoke, 31, 27, 17, a, 2); break;
            case Power.stars: Add(Glow.star, 22, 23, 20, a, 0.1); Add(Glow.star, 38, 37, 10, b, 0.3); break;
        }
        using (var to = new Surface(px, px)) { Renderer.Shared.Draw(null, to, px / 50f, 0, 0, l); return new Bitmap(to.bmp); }
    }
}

/// The see-through window behind the hero that shows the trail. It is only as large as the trail, and only there while something is visible.
sealed class PowerLayer : IDisposable
{
    const int Block = 128;          // sizes go up in blocks, so the window isn't made anew for every frame
    readonly Powers powers = new Powers(); readonly Layer win = new Layer(false); int w, h, loose; double scale;
    public bool Showing { get; private set; }

    public void Step(double dt, Style s, Follower f, double k, double S, double fade, double opacity, Layer hero)
    {
        if (S != scale) { powers.Clear(); scale = S; }          // another screen, other coordinates
        var a = f.anim; double g = a.heading; var paw = new P2(f.pos.x + Math.Cos(g) * 33 * k, f.pos.y + Math.Sin(g) * 33 * 0.42 * k);
        powers.Step(dt, s.animal == Animal.picture ? Power.none : s.hero, s, f.pos, k, a.act, f.cue, paw, quiet: fade < 0.5);
        var l = powers.Empty || fade < 0.01 ? null : powers.Sparks(s, k); if (l == null || l.Count == 0) { Hide(); return; }

        double x0 = double.MaxValue, y0 = x0, x1 = -x0, y1 = -x0;
        foreach (var q in l) { double r = q.Pad; x0 = Math.Min(x0, Math.Min(q.ab.x, q.ab.z) - r); x1 = Math.Max(x1, Math.Max(q.ab.x, q.ab.z) + r); y0 = Math.Min(y0, Math.Min(q.ab.y, q.ab.w) - r); y1 = Math.Max(y1, Math.Max(q.ab.y, q.ab.w) + r); }
        int sx = Native.GetSystemMetrics(76), sy = Native.GetSystemMetrics(77), left = Math.Max(sx, (int)Math.Floor(x0 * S)), top = Math.Max(sy, (int)Math.Floor(-y1 * S));      // never past the edges of all screens together
        int right = Math.Min(sx + Native.GetSystemMetrics(78), (int)Math.Ceiling(x1 * S)), bottom = Math.Min(sy + Native.GetSystemMetrics(79), (int)Math.Ceiling(-y0 * S)); if (right <= left || bottom <= top) { Hide(); return; }
        int nw = (right - left + Block - 1) / Block * Block, nh = (bottom - top + Block - 1) / Block * Block;
        if (nw > w || nh > h) { w = Math.Max(w, nw); h = Math.Max(h, nh); loose = 0; } else if (nw == w && nh == h) loose = 0; else if (++loose > 40) { w = nw; h = nh; loose = 0; }
        var c = win.Canvas(w, h); Renderer.Shared.Draw(null, c, (float)S, (float)(left / S), (float)(-(top + h) / S), l); Native.GdiFlush();
        win.Present(left, top, fade * opacity); if (!Showing) { Showing = true; win.Show(true); win.Under(hero); }
    }
    public void Under(Layer hero) { if (Showing) win.Under(hero); }
    void Hide() { if (Showing) { Showing = false; win.Show(false); } w = h = 0; }
    public void Dispose() => win.Dispose();
}

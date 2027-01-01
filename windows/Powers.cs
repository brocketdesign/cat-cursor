using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

enum Glow { bolt = 0, flame, flake, star, ring, smoke, rock, core }

/// One glowing or solid thing: a line between two points with a radius at each end.
[StructLayout(LayoutKind.Sequential)]
struct Spark
{
    public V4 ab;       // x, y, x, y
    public V4 color;
    public V4 shape;    // radius a, radius b, kind, turn
}

/// What a hero leaves behind: lightning, flames, snow, stones, smoke or stars. Works in points, y up.
sealed class Powers
{
    struct Bit
    {
        public P2 p; public double vx, vy, age, life, r, grow, turn, spin; public Glow kind; public V4 color; public double fall, floor;
    }
    sealed class Arc { public P2[] pts; public double age, life, w; public V4 color; }
    struct Trail { public P2 p; public double t; public bool on; }

    readonly List<Bit> bits = new List<Bit>();
    readonly List<Arc> arcs = new List<Arc>();
    readonly List<Trail> trail = new List<Trail>();
    double clock, owed, nextIdle = 1.5, strandAt;
    double[][] strands;                 // 4 rows of 64 kink offsets, rebuilt 22 times a second
    Power kind = Power.none;
    public bool Empty => bits.Count == 0 && arcs.Count == 0 && !trail.Any(x => x.on);
    public void Clear() { bits.Clear(); arcs.Clear(); trail.Clear(); }

    static V4 C(string h, float a = 1) { var v = Style.Vec(h); v.w = a; return v; }
    static double R(double a, double b) => M.random(a, b);

    /// `feet` is where the hero stands, `k` points per rig unit, `drift` moves everything (the preview runs on the spot).
    public void Step(double dt, Power power, Style s, P2 feet, double k, Act act, Act? cue, P2 paw, double driftX = 0, double driftY = 0, bool quiet = false)
    {
        if (power != kind) { Clear(); kind = power; }
        clock += dt;
        double d = dt; var main = C(s.accent); var second = C(s.accessoryColor);
        for (int i = 0; i < bits.Count; i++)
        {
            var b = bits[i];
            b.age += dt; b.vy -= b.fall * k * d;
            b.p.x += (b.vx + driftX) * d; b.p.y += (b.vy + driftY) * d;
            if (b.fall > 0 && b.p.y < b.floor) { b.p.y = b.floor; b.vy *= -0.35; b.vx *= 0.6; }
            double f = Math.Exp(-2.2 * dt); b.vx *= f; if (b.fall == 0) b.vy *= f;
            b.r += b.grow * k * d; b.turn += b.spin * d;
            bits[i] = b;
        }
        bits.RemoveAll(b => b.age >= b.life || b.r <= 0);
        foreach (var a in arcs) { a.age += dt; for (int j = 0; j < a.pts.Length; j++) { a.pts[j].x += driftX * d; a.pts[j].y += driftY * d; } }
        arcs.RemoveAll(a => a.age >= a.life);
        for (int i = 0; i < trail.Count; i++) { var t = trail[i]; t.p.x += driftX * d; t.p.y += driftY * d; trail[i] = t; }
        trail.RemoveAll(t => clock - t.t > 0.34);
        if (power == Power.none || quiet) return;

        var lastT = trail.Count > 0 ? trail[trail.Count - 1].p : feet;
        double dx = feet.x - lastT.x, dy = feet.y - lastT.y, dist = M.hypot(dx, dy), speed = dist / Math.Max(d, 0.001) / k;
        bool fast = act == Act.run || (act == Act.drag || act == Act.walk) && speed > 170;
        trail.Add(new Trail { p = feet, t = clock, on = fast });
        var body = new P2(feet.x, feet.y + 30 * k);

        if (fast && power != Power.lightning && dist < 600)
        {
            owed += Math.Min(16, dist / k / (power == Power.fire ? 3.2 : power == Power.shadow ? 4.5 : 6) + 0.25);
            while (owed >= 1)
            {
                owed -= 1; double u = R(0, 1); var at = new P2(lastT.x + dx * u + R(-9, 9) * k, lastT.y + dy * u + R(8, 48) * k);
                switch (power)
                {
                    case Power.fire: Flame(at, k, main, second); break;
                    case Power.ice:
                        if (R(0, 1) < 0.55) bits.Add(new Bit { p = at, vx = R(-20, 20) * k, vy = R(-25, 15) * k, life = R(0.6, 1.1), r = R(3, 6.5) * k, grow = -1, turn = R(0, 3), spin = R(-2, 2), kind = Glow.flake, color = main });
                        else bits.Add(new Bit { p = new P2(at.x, feet.y + R(-2, 5) * k), life = 0.9, r = R(4, 8) * k, grow = -4, kind = Glow.smoke, color = C("EAF8FF", 0.55f) });
                        break;
                    case Power.quake:
                        if (R(0, 1) < 0.35) Rock(new P2(at.x, feet.y + 3 * k), k, R(-60, 60) * k, R(60, 150) * k, feet.y + R(-6, 4) * k, second);
                        else bits.Add(new Bit { p = new P2(at.x, feet.y + R(0, 6) * k), vx = R(-14, 14) * k, vy = R(5, 24) * k, life = 0.55, r = R(4, 8) * k, grow = 12, kind = Glow.smoke, color = C("CBB79C", 0.5f) });
                        break;
                    case Power.shadow: Smoke(at, k, main, second); break;
                    case Power.stars: bits.Add(new Bit { p = at, vx = R(-18, 18) * k, vy = R(-18, 18) * k, life = R(0.5, 1), r = R(6, 13) * k, grow = -7, turn = R(-0.4, 0.4), spin = R(-1, 1), kind = Glow.star, color = R(0, 1) < 0.65 ? main : second }); break;
                }
            }
        }
        // Lightning: the path just run, redrawn with new kinks many times a second.
        if (clock - strandAt > 0.045)
        {
            strandAt = clock; strands = new double[4][];
            for (int n = 0; n < 4; n++) { var row = new double[64]; for (int i = 0; i < 64; i++) row[i] = R(-1, 1); strands[n] = row; }
        }

        // Tapping lets the power out.
        if (cue is Act c && (c == Act.leftPaw || c == Act.rightPaw || c == Act.bothPaws)) Burst(paw, k, main, second, c == Act.bothPaws ? 1.5 : 1, feet.y);
        if (cue == Act.meow || cue == Act.fall) Burst(body, k, main, second, 1.3, feet.y);

        // Standing still, a little of it leaks out now and then.
        if ((act == Act.idle || act == Act.sit) && clock > nextIdle)
        {
            nextIdle = clock + R(0.35, 1.1); double side = R(0, 1) < 0.5 ? 1 : -1;
            var at = new P2(body.x + side * R(16, 34) * k, body.y + R(-18, 26) * k);
            switch (power)
            {
                case Power.lightning: Arc2(at, new P2(at.x + side * R(8, 20) * k, at.y + R(-20, 20) * k), 1 * k, 0.16, R(0, 1) < 0.5 ? main : second, k); break;
                case Power.fire: Flame(at, k * 0.7, main, second); break;
                case Power.ice: bits.Add(new Bit { p = new P2(at.x, at.y + 26 * k), vx = R(-6, 6) * k, vy = -22 * k, life = 1.6, r = 4 * k, grow = -1.5, spin = 1, kind = Glow.flake, color = main }); break;
                case Power.shadow: Smoke(new P2(at.x, feet.y + 6 * k), k * 0.8, main, second); break;
                case Power.stars: bits.Add(new Bit { p = at, vx = 0, vy = 9 * k, life = 0.9, r = 9 * k, grow = -5, spin = 0.8, kind = Glow.star, color = main }); break;
            }
        }
    }

    void Flame(P2 p, double k, V4 a, V4 b) => bits.Add(new Bit { p = p, vx = R(-14, 14) * k, vy = R(28, 85) * k, life = R(0.3, 0.62), r = R(9, 17) * k, grow = -20, kind = Glow.flame, color = R(0, 1) < 0.6 ? a : b });
    void Smoke(P2 p, double k, V4 a, V4 b) { var c = R(0, 1) < 0.7 ? b : a; c.w = 0.55f; bits.Add(new Bit { p = p, vx = R(-16, 16) * k, vy = R(2, 26) * k, life = R(0.5, 0.95), r = R(9, 16) * k, grow = 12, turn = R(0, 6), spin = R(-2, 2), kind = Glow.smoke, color = c }); }
    void Rock(P2 p, double k, double vx, double vy, double floor, V4 c) => bits.Add(new Bit { p = p, vx = vx, vy = vy, life = R(0.55, 0.9), r = R(4, 8) * k, grow = -1, turn = R(0, 6), spin = R(-9, 9), kind = Glow.rock, color = C("8B7B6B"), fall = 620, floor = floor });

    void Arc2(P2 a, P2 b, double w, double life, V4 c, double k)
    {
        int n = 7; double dx = b.x - a.x, dy = b.y - a.y, l = Math.Max(M.hypot(dx, dy), 1);
        var pts = new P2[n + 1];
        for (int i = 0; i <= n; i++) { double u = (double)i / n, j = i == 0 || i == n ? 0 : R(-1, 1) * Math.Min(9 * k, l * 0.2); pts[i] = new P2(a.x + dx * u - dy / l * j, a.y + dy * u + dx / l * j); }
        arcs.Add(new Arc { pts = pts, life = life, w = w, color = c });
    }

    void Burst(P2 p, double k, V4 a, V4 b, double big, double floor)
    {
        void Around(int n, Action<double, int> f) { double off = R(0, 6); for (int i = 0; i < n; i++) f(off + (double)i / n * 2 * Math.PI + R(-0.2, 0.2), i); }
        switch (kind)
        {
            case Power.lightning:
                Around((int)(7 * big), (g, i) => { double l = R(26, 52) * k * big; Arc2(p, new P2(p.x + Math.Cos(g) * l, p.y + Math.Sin(g) * l * 0.75), 1.5 * k, R(0.14, 0.3), i % 2 == 0 ? a : b, k); });
                bits.Add(new Bit { p = p, life = 0.22, r = 6 * k, grow = 130 * big, kind = Glow.ring, color = a });
                break;
            case Power.fire:
                Around((int)(16 * big), (g, i) => { Flame(p, k, a, b); var q = bits[bits.Count - 1]; q.vx = Math.Cos(g) * R(50, 130) * k * big; q.vy = Math.Sin(g) * R(30, 80) * k * big + 35 * k; bits[bits.Count - 1] = q; });
                break;
            case Power.ice:
                Around((int)(8 * big), (g, i) => { double l = R(16, 30) * k * big; arcs.Add(new Arc { pts = new[] { p, new P2(p.x + Math.Cos(g) * l, p.y + Math.Sin(g) * l * 0.7) }, life = 0.4, w = 2.6 * k, color = a }); });
                Around((int)(8 * big), (g, i) => bits.Add(new Bit { p = p, vx = Math.Cos(g) * R(40, 110) * k, vy = Math.Sin(g) * R(30, 80) * k + 20 * k, life = 0.75, r = R(4, 7) * k, grow = -3, spin = R(-4, 4), kind = Glow.flake, color = a }));
                break;
            case Power.quake:
                for (int i = 0; i < 2; i++) bits.Add(new Bit { p = p, life = 0.42 + i * 0.14, r = (4 + i * -2) * k + 1, grow = (120 - i * 35) * big, kind = Glow.ring, color = i == 0 ? a : b });
                Around((int)(9 * big), (g, i) => Rock(p, k, Math.Cos(g) * R(50, 130) * k, R(110, 230) * k * big, floor + R(-10, 4) * k, b));
                break;
            case Power.shadow:
                Around((int)(12 * big), (g, i) => { Smoke(p, k, a, b); var q = bits[bits.Count - 1]; q.vx = Math.Cos(g) * R(40, 100) * k * big; q.vy = Math.Sin(g) * R(25, 60) * k * big; bits[bits.Count - 1] = q; });
                break;
            case Power.stars:
                Around((int)(12 * big), (g, i) => bits.Add(new Bit { p = p, vx = Math.Cos(g) * R(60, 150) * k * big, vy = Math.Sin(g) * R(50, 110) * k * big, life = R(0.45, 0.8), r = R(8, 15) * k, grow = -9, turn = R(-0.5, 0.5), spin = R(-2, 2), kind = Glow.star, color = i % 3 == 0 ? b : a }));
                break;
        }
    }

    /// Everything to draw, furthest back first.
    public List<Spark> Sparks(Style s, double k)
    {
        var result = new List<Spark>(); var cores = new List<Spark>();
        var main = C(s.accent); var second = C(s.accessoryColor);
        void Seg(P2 a, P2 b, double ra, double rb, V4 c, Glow glow, double turn = 0)
        {
            result.Add(new Spark { ab = new V4((float)a.x, (float)a.y, (float)b.x, (float)b.y), color = c, shape = new V4((float)ra, (float)rb, (int)glow, (float)turn) });
            if (glow == Glow.bolt) { var q = result[result.Count - 1]; q.shape.z = (int)Glow.core; cores.Add(q); }     // white middles go on last, so they never break at a kink
        }
        if (kind == Power.lightning && trail.Count > 2 && strands != null)
        {
            // Points along the path at even distances, so the kinks are the same size at every speed.
            var path = new List<(P2 p, double age)>(); double carry = 0, gap = 13 * k;
            for (int i = trail.Count - 1; i > 0; i--)
            {
                if (!trail[i].on) continue;
                var a = trail[i].p; var b = trail[i - 1].p; double l = M.hypot(b.x - a.x, b.y - a.y);
                if (!(l > 0.01 && l < 900)) continue;
                while (carry <= l && path.Count < 62) { double u = carry / l; path.Add((new P2(a.x + (b.x - a.x) * u, a.y + (b.y - a.y) * u), clock - trail[i].t)); carry += gap; }
                carry -= l;
            }
            if (path.Count > 1)
            {
                double[] high = { 50, 34, 20, 8 };
                for (int n = 0; n < 4; n++)
                {
                    P2 At(int i) { double j = strands[n][i], o = Math.Min(1, i / 3.0); return new P2(path[i].p.x + strands[(n + 1) % 4][i] * 6 * k * o, path[i].p.y + (high[n] + j * 11 * o) * k); }
                    for (int i = 0; i < path.Count - 1; i++)
                    {
                        double f = Math.Max(0, 1 - path[i].age / 0.34), g = Math.Max(0, 1 - path[i + 1].age / 0.34); if (!(f > 0.02)) break;
                        var c = n % 2 == 0 ? main : second; c.w = (float)Math.Min(1, f * 1.6);
                        double w = n == 1 ? 3 : 2;
                        Seg(At(i), At(i + 1), w * k * f, w * k * g, c, Glow.bolt);
                        if (i > 1 && Math.Abs(strands[(n + 2) % 4][i]) > 0.86) { var q = At(i); Seg(q, new P2(q.x + strands[n][i + 1] * 18 * k, q.y + strands[(n + 3) % 4][i] * 20 * k), 1.1 * k * f, 0.3 * k, c, Glow.bolt); }
                    }
                }
            }
        }
        foreach (var b in bits)
        {
            double u = b.age / b.life; var c = b.color; c.w *= (float)Math.Min(1, (1 - u) * (b.kind == Glow.smoke ? 1.2 : 2.2));
            Seg(b.p, b.p, b.r, b.r, c, b.kind, b.turn);
        }
        foreach (var a in arcs)
        {
            double f = 1 - a.age / a.life; var c = a.color; c.w = (float)Math.Min(1, f * 1.8);
            for (int i = 0; i < a.pts.Length - 1; i++) { double n = a.pts.Length - 1; Seg(a.pts[i], a.pts[i + 1], a.w * (1 - (double)i / n * 0.8), a.w * (1 - (double)(i + 1) / n * 0.8), c, Glow.bolt); }
        }
        result.AddRange(cores); return result;
    }
}

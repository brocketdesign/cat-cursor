using System;
using System.Runtime.InteropServices;
using static M;

enum Act { idle, walk, run, sit, loading, sleep, wake, leftPaw, rightPaw, bothPaws, drag, fall, purr, stretch, meow, roll, play }
enum EyeMode { open = 0, happy = 1, closed = 2, dizzy = 3 }

static class Acts
{
    public static string Label(this Act a) => Lang.L("move." + a);
    /// Length of one play; null = lasts as long as the situation does.
    public static float? Duration(this Act a)
    {
        switch (a)
        {
            case Act.leftPaw: case Act.rightPaw: return 0.42f;
            case Act.bothPaws: return 0.44f;
            case Act.fall: return 3.6f;
            case Act.purr: return 2.6f;
            case Act.stretch: return 2.8f;
            case Act.wake: return 2.8f;
            case Act.meow: return 1.1f;
            default: return null;
        }
    }
}

/// Joint positions in cat space: x forward, y left, z up. Plain floats only, so the springs can walk over the memory.
[StructLayout(LayoutKind.Sequential)]
struct Pose
{
    public V3 hip, chest, head, fl, fr, hl, hr;              // feet: where the heel is
    public V3 tail0, tail1, tail2, tail3;                    // four points along the tail, from the hip: where it starts, a third, two thirds, the tip
    public float flToes, frToes, hlToes, hrToes;             // how far each foot points up
    public float headYaw, headPitch, headRoll, earBack, earOut, earSide, flick;    // ears: laid back, apart, how much more the left one hangs over, and a flick of just one: the left one above 0, the right one below
    public float rollX, rollY, turn, lift, sway;             // sway: to the right, whichever way it faces
    public float splay;                                      // a front paw that is up points outwards, with the leg
    public float hipR, midR, chestR;                         // how thick the body is, against what suits its length
    public float flat, bib;                                  // how flat the body is, over and above what the ground does to it; how far the fur of the chest hangs down to the front paws
    public float eyeOpen, mouth, tuck, squash;

    public const float Floor = 5.2f, EarFold = 0.64f;        // how high a heel is on the ground; how far an ear turns when it is laid back
    public static readonly Pose Rest = new Pose {
        hip = new V3(-18.4f, 0, 31.3f), chest = new V3(15.5f, 0, 33.1f), head = new V3(23.1f, 0, 57.9f), fl = new V3(19.1f, 11.2f, Floor), fr = new V3(19.1f, -11.2f, Floor), hl = new V3(-19.1f, 11.2f, Floor), hr = new V3(-19.1f, -11.2f, Floor),
        tail0 = new V3(-13.7f, 0, 3), tail1 = new V3(-23.2f, -1.6f, 19.3f), tail2 = new V3(-27.9f, -5.5f, 37.6f), tail3 = new V3(-27, -11.6f, 56.3f), headPitch = 0.24f, hipR = 1, midR = 1, chestR = 1, flat = 1, eyeOpen = 1 };
    static V3 All(float x) => new V3(x, x, x);
    /// How fast each joint follows its target, and how much it swings past (1 = not at all). Loose parts swing most.
    static readonly Pose Speed = new Pose {
        hip = All(1), chest = All(1), head = All(0.82f), fl = All(1.5f), fr = All(1.5f), hl = All(1.5f), hr = All(1.5f), tail0 = All(1), tail1 = All(0.85f), tail2 = All(0.7f), tail3 = All(0.6f),
        flToes = 1.5f, frToes = 1.5f, hlToes = 1.5f, hrToes = 1.5f, headYaw = 0.8f, headPitch = 0.8f, headRoll = 0.7f, earBack = 0.95f, earOut = 0.95f, earSide = 0.95f,
        rollX = 1, rollY = 0.8f, turn = 1, lift = 1, sway = 2, hipR = 1, midR = 1, chestR = 1, flat = 1, bib = 1, eyeOpen = 2, mouth = 1.4f, tuck = 1.2f, squash = 0.9f };
    static readonly Pose Calm = new Pose {
        hip = All(0.68f), chest = All(0.68f), head = All(0.55f), fl = All(1), fr = All(1), hl = All(1), hr = All(1), tail0 = All(0.68f), tail1 = All(0.58f), tail2 = All(0.5f), tail3 = All(0.44f),
        flToes = 1, frToes = 1, hlToes = 1, hrToes = 1, headYaw = 0.6f, headPitch = 0.5f, headRoll = 0.5f, earBack = 0.65f, earOut = 0.65f, earSide = 0.65f,
        rollX = 0.68f, rollY = 1, turn = 1, lift = 0.8f, sway = 0.8f, hipR = 0.68f, midR = 0.68f, chestR = 0.68f, flat = 0.8f, bib = 0.8f, eyeOpen = 1, mouth = 0.7f, tuck = 1, squash = 0.34f };

    /// Goes through the numbers of two poses together.
    public static unsafe Pose Zip(Pose a, Pose b, Func<float, float, float> f)
    {
        Pose r; float* x = (float*)&a, y = (float*)&b, z = (float*)&r;
        for (int i = 0; i < sizeof(Pose) / 4; i++) z[i] = f(x[i], y[i]);
        return r;
    }
    public static Pose Mix(Pose a, Pose b, float k) => Zip(a, b, (x, y) => x + (y - x) * k);
    /// The same pose with left and right swapped.
    public Pose Mirror()
    {
        V3 m(V3 v) => new V3(v.x, -v.y, v.z);
        var p = this; p.hip = m(hip); p.chest = m(chest); p.head = m(head); p.fl = m(fr); p.fr = m(fl); p.hl = m(hr); p.hr = m(hl); p.tail0 = m(tail0); p.tail1 = m(tail1); p.tail2 = m(tail2); p.tail3 = m(tail3);
        p.flToes = frToes; p.frToes = flToes; p.hlToes = hrToes; p.hrToes = hlToes; p.headYaw = -headYaw; p.headRoll = -headRoll; p.earSide = -earSide; p.flick = -flick; p.rollX = -rollX; p.turn = -turn; p.sway = -sway;
        return p;
    }
    /// A tail that starts at `from`, leaves at the angle `up` and curls on from there.
    public void Tail(V3 from, float up, float curl, float side = 0, float bend = 0)
    {
        V3 at = from; tail0 = at;
        for (int i = 0; i < 18; i++)
        {
            float share = 7 / 18f * (0.55f + 0.9f * i / 17);
            at += new V3(-cos(up) * cos(side), cos(up) * sin(side), sin(up)) * 3.25f; up += curl * 1.16f * share; side += bend * share;
            if (i == 5) tail1 = at; if (i == 11) tail2 = at; if (i == 17) tail3 = at;
        }
    }
    /// Moves the whole cat to its left.
    public void Shift(float y) { hip.y += y; chest.y += y; head.y += y; fl.y += y; fr.y += y; hl.y += y; hr.y += y; }
    /// Swings the tail to one side, the tip most.
    public void Swing(float a)
    {
        V3 from = tail0; V3 by(V3 v, float k) { V3 d = v - from; float c = cos(a * k), s = sin(a * k); return from + new V3(d.x * c - d.y * s, d.x * s + d.y * c, d.z); }
        tail1 = by(tail1, 0.6f); tail2 = by(tail2, 0.8f); tail3 = by(tail3, 1);
    }

    /// Moves `a` towards `goal` as if every joint hung on a spring.
    public static unsafe void Spring(ref Pose a, ref Pose v, Pose goal, float rate, float dt)
    {
        int steps = Math.Max(1, (int)Math.Ceiling(dt * 240)); float h = dt / steps;
        Pose speed = Speed, calm = Calm;
        fixed (Pose* pa = &a, pv = &v)
        {
            float* x = (float*)pa, u = (float*)pv, g = (float*)&goal, s = (float*)&speed, c = (float*)&calm;
            for (int i = 0; i < sizeof(Pose) / 4; i++)
            {
                float w = rate * s[i];
                for (int n = 0; n < steps; n++) { u[i] = (u[i] + w * w * h * (g[i] - x[i])) / (1 + 2 * c[i] * w * h); x[i] += u[i] * h; }
            }
        }
    }
}

/// Turns "what the cat is doing" into a pose, blending smoothly between moves.
sealed class Animator
{
    public Act act = Act.idle;
    public float t, time;
    public Pose pose = Pose.Rest;
    Pose motion;                    // how fast every joint is moving
    public float turnRate, look, push;      // set by the follower: turning speed, how far the head leads the turn, and speeding up (+) or braking (-)
    public float heading = -2.3f;   // ground angle; 0 = right, -pi/2 = towards the viewer
    public float phase;             // walk cycle
    public float gait = 1.3f;       // cycles per second, set by the follower
    public float stride = 1;        // how long its steps are, for walking slower than its legs like to
    public bool held;               // button still down: keep the paw on the ground
    public float rollAngle, rollSpeed = 5, loudness = 0.7f;
    float blinkAt = 2, twitchAt = 3, twitch = 1;      // when it blinks and flicks an ear next, and which ear
    public Plaything toys = Plaything.yarn, toy = Plaything.yarn;     // what it may play with, and the toy in use
    public float toyTime, toyShow;      // it pops in, and shrinks away when play stops

    public const float Contact = 0.082f;                    // when a tap hits the ground
    public float landed { get; private set; } = -9; public V2? landedAt;      // when the last one did, and where, seen from the feet of the cat
    public bool tapping => act == Act.leftPaw || act == Act.rightPaw || act == Act.bothPaws;
    public bool finished => act.Duration() is float d && t >= d;
    /// It stands, sits or lies there, has finished getting there, and does not flick an ear: nothing moves quickly.
    public bool calm => ((act == Act.idle || act == Act.sit) && t > 1 || act == Act.sleep && t > 1.5f) && pose.flick == 0;

    public void play(Act a, bool restart = false)
    {
        if (a == act && !restart) return;
        // A kick of squash and stretch sells the change of move.
        if (act == Act.run && (a == Act.idle || a == Act.walk) || act == Act.roll) motion.squash -= 2.6f;
        else if (a == Act.run) motion.squash -= 1.6f;
        if (act == Act.fall || act == Act.purr) { pose.turn = 0; motion.turn = 0; }       // whole turns are not taken back
        act = a; t = 0;
        if (a == Act.roll) rollAngle = 0;
        if (a == Act.play) toy = toys.Pick();
    }
    /// The cat as it is now, ready to be drawn.
    public RigFrame Frame(Style s, Pose? p = null, float? spinner = null, float shadow = 1) => Rig.Build(Planted(p ?? pose), s, heading + spin, eyes, act == Act.loading ? spinner ?? frac(time * 1.25f) : -1, time, shadow);
    /// In a tap, and right after it, the body turns over its feet: those on the ground stay where they are.
    Pose Planted(Pose p)
    {
        if (act == Act.fall || act == Act.purr || p.turn == 0) return p;
        float c = cos(p.turn), s = sin(p.turn); V3 stay(V3 v) => V3.Mix(v, new V3(v.x * c + v.y * s, v.y * c - v.x * s, v.z), 1 - smooth((v.z - 8) / 8));
        p.hl = stay(p.hl); p.hr = stay(p.hr); p.fl = stay(p.fl); p.fr = stay(p.fr); return p;
    }
    public void seek(float x) { t = x; toyTime = x; toyShow = act == Act.play ? 1 : 0; time = x; phase = x * gait; rollAngle = x * rollSpeed; landed = tapping && x >= Contact ? Contact : -9; pose = target(); motion = default; }

    public void step(float dt)
    {
        time += dt;
        // While the button is held, freeze the tap at the moment of contact.
        float was = t; t += dt; if (held && tapping) t = Math.Min(t, 0.16f);
        if (tapping && was < Contact && t >= Contact) { landed = time; landedAt = null; }
        if (act.Duration() is float d && t > d) t = d;
        if (act == Act.play) toyTime = t;
        toyShow += ((act == Act.play ? 1 : 0) - toyShow) * (1 - (float)Math.Exp(-(act == Act.play ? 9 : 16) * dt));
        phase = frac(phase + gait * dt);
        if (act == Act.roll) rollAngle += rollSpeed * dt;
        if (time > blinkAt + 0.16f) blinkAt = time + (float)random(1.8, 4.5);
        if (time > twitchAt + 0.51f) { twitchAt = time + (float)random(2.5, 6); twitch = random(-1, 1) > 0 ? 1 : -1; }
        // Whole-body rotations wrap, so unwind them before blending back.
        if (act != Act.roll && abs(pose.rollY) > PI) { pose.rollY = wrapAngle(pose.rollY); motion.rollY = 0; }
        // The springs run a little behind their target, so give them the pose of a moment later.
        float quick = rate; var goal = target(M.max(0, 1.36f / quick - dt / 2 - 0.002f));
        Pose.Spring(ref pose, ref motion, goal, quick, min(dt, 0.05f));
        if (act == Act.roll) { pose.rollY = goal.rollY; motion.rollY = 0; }
        pose.flick = goal.flick; pose.splay = goal.splay;      // too quick for a spring
        pose.squash = clamp(pose.squash, -0.22f, 0.2f); pose.eyeOpen = clamp01(pose.eyeOpen); pose.mouth = max(0, pose.mouth); pose.tuck = clamp01(pose.tuck);
        pose.earBack = clamp(pose.earBack, -0.15f, 2.6f);
    }
    /// How closely the joints follow. A move that is written down is followed to the letter, once the cat has got into it.
    float rate
    {
        get
        {
            switch (act)
            {
                case Act.leftPaw: case Act.rightPaw: case Act.bothPaws: return 130;
                case Act.walk: case Act.run: return 34 + 60 * smooth(t / 0.3f);
                case Act.drag: case Act.roll: return 40;
                case Act.idle: return 19;
                case Act.play: return 24;
                case Act.purr: case Act.fall: return 20 + 300 * smooth(t / 0.25f);
                case Act.stretch when t > 2.45f: return 20;       // back on its feet without a jerk
                default: return 20 + 80 * smooth(t / 0.25f);
            }
        }
    }

    public EyeMode eyes
    {
        get
        {
            switch (act)
            {
                case Act.purr: return t > 0.3f && t < 2.3f ? EyeMode.happy : EyeMode.open;
                case Act.meow: return t > 0.1f && t < 0.95f ? EyeMode.happy : EyeMode.open;
                case Act.fall: return t > 0.56f && t < 3.04f ? EyeMode.dizzy : EyeMode.open;
                case Act.play: return toy.Happy(t) ? EyeMode.happy : EyeMode.open;
                default: return EyeMode.open;
            }
        }
    }
    /// Extra turn on top of the heading (spinning, turning while purring).
    public float spin => act == Act.purr ? Moves.purr.At(t).turn : act == Act.fall ? Moves.fall.At(t).turn : pose.turn;

    /// The pose for `ahead` seconds from now.
    Pose target(float ahead = 0)
    {
        float s = t + ahead, clock = time + ahead, round = phase + gait * ahead; const float deg = PI / 180; Pose p;
        switch (act)
        {
            case Act.walk: p = Pose.Mix(Pose.Rest, Moves.walk.At(round), stride); break;
            case Act.run: p = Moves.run.At(round); break;
            case Act.sit: p = s < 0.66f ? Moves.down.At(s) : Moves.sit.At(s - 0.66f); break;
            case Act.loading:
            {
                // Sitting, and rocking its head with the wheel that turns: it sways slowly, and tilts to one side and then to the other in quick steps.
                p = Moves.sit.At(clock * 1.25f); float c = clock % 3.2f, rock = sin(2 * PI * c / 3.2f);
                p.headYaw -= 1.6f * deg * rock; p.earSide += 4 * deg * rock; p.head.y += 0.8f * rock;
                p.headRoll = (9 + 9.1f * (smooth((c - 0.37f) / 0.3f) - smooth((c - 1.18f) / 0.3f)) - 8.3f * (smooth((c - 1.81f) / 0.36f) - smooth((c - 2.65f) / 0.32f))) * deg; break;
            }
            case Act.sleep: p = s < 1.247f ? Moves.down.At(s + 0.788f) : Moves.sleep.At(s - 1.247f); break;
            case Act.wake: p = Moves.wake.At(s); break;
            case Act.stretch: p = s < 2.55f ? Moves.stretch.At(s + 0.35f) : stand(clock); break;
            case Act.meow:
                p = Moves.meow.At(s); p.mouth = smooth((s - 0.06f) / 0.1f) * (1 - smooth((s - 0.8f) / 0.2f));
                p.headRoll += 1.6f * deg * cos(2 * PI * (s - 0.03f) / 0.114f) * p.mouth; p.head.y += 0.5f * cos(2 * PI * (s - 0.022f) / 0.0905f) * p.mouth; break;     // its voice makes the head tremble
            case Act.leftPaw: p = Tap(s, heading); break;
            case Act.rightPaw: p = Tap(s, PI - heading).Mirror(); break;
            case Act.bothPaws: p = Moves.both.At(s); p.turn *= -cos(heading); p.splay = 1; break;      // its chest turns towards the viewer
            case Act.drag:
                p = Moves.both.At(Contact); var w = Moves.walk.At(round); p.hl = w.hl; p.hr = w.hr; p.hlToes = w.hlToes; p.hrToes = w.hrToes; p.hip.y = w.hip.y; p.hip.z += w.hip.z - 31; p.tail1 = w.tail1; p.tail2 = w.tail2; p.tail3 = w.tail3; break;
            case Act.roll: p = Moves.roll.At((rollAngle + rollSpeed * ahead) / (2 * PI)); p.rollY = rollAngle; p.lift = 2.7f + 0.9f * sin(rollAngle + rollSpeed * ahead); p.tuck = 1; break;
            case Act.purr:
            {
                // With every step it bobs twice and tilts its head once, and a wave runs down the tail, which quivers as well.
                p = Moves.purr.At(s);
                float k = smooth((s - 0.2f) / 0.19f) * (1 - smooth((s - 2.145f) / 0.195f)), step = p.turn / (60 * deg), quiver = cos(2 * PI * (s - 0.04f) / 0.149f) * k;
                float Wave(float late) => cos(2 * PI * (step - late)) * k;
                float Bob(float late) => cos(4 * PI * (step - late)) * k;
                tread(ref p, 60 * deg, 0.56f, k);
                p.hip.z += Bob(0.305f); p.chest.z += 1.1f * Bob(0.275f); p.head.z += 1.1f * Bob(0.325f); p.headRoll += 7 * deg * Wave(0.35f); p.headYaw -= 1.4f * deg * Wave(0.35f);
                p.tail1 += new V3(0, 0.8f * Wave(0.21f) + 0.6f * quiver, 0.2f * quiver); p.tail2 += new V3(0, 1.5f * Wave(0.11f) + 2.2f * quiver, 0.7f * quiver);
                p.tail3 += new V3(0, 1.95f * Wave(-0.01f) + 4.5f * quiver, 0.87f * Wave(0.87f) + 2 * quiver); break;
            }
            case Act.fall:
            {
                // While it spins on its feet it sways round in a small circle, leans over to one side after the other, and the head tilts a little later.
                p = Moves.fall.At(s);
                float k = smooth((s - 0.3f) / 0.15f) * (1 - smooth((s - 1.2f) / 0.15f)), lean = -0.1f * cos(2 * PI * (s - 0.487f) / 0.407f) * k;
                tread(ref p, 151 * deg, 0.5f, k);
                p.Shift(-23 * sin(lean)); p.rollX += lean; p.headRoll += 9 * deg * cos(2 * PI * (s - 0.74f) / 0.407f) * k;
                p.sway = 3.9f * sin(p.turn) * k; p.lift = -1.5f * cos(p.turn) * k; break;
            }
            case Act.play: p = Pose.Rest; toy.Pose(ref p, t); break;
            default: p = stand(clock); break;
        }
        // What is written down is a cat that looks to the left; the other way round is its mirror image.
        if (cos(heading) > 0 && (act == Act.sit || act == Act.loading || act == Act.sleep || act == Act.wake || act == Act.stretch)) p = p.Mirror();
        if (act == Act.idle || act == Act.walk || act == Act.run)
        {
            float lean = push * 6, bend = clamp(turnRate * 0.09f, -1, 1);
            p.chest.x -= lean * 0.4f; p.head.x -= lean; p.head.z -= abs(lean) * 0.3f; p.hip.z -= max(0, -lean) * 0.6f; p.earBack += max(0, push) * 0.5f;
            p.tail2.z -= push * 2; p.tail3.z -= push * 5; p.Swing(bend * 0.8f);
            p.headYaw += look; p.headRoll -= bend * 0.16f; p.head.y += bend * 3; p.hip.y -= bend * 2;
        }
        p.eyeOpen = Moves.open(act, s);
        if (act == Act.idle || act == Act.sit || act == Act.walk || act == Act.loading || act == Act.play)
        {
            if (time > blinkAt) p.eyeOpen = 0;
        }
        if (act == Act.idle || act == Act.sit || act == Act.sleep || act == Act.walk || act == Act.loading || act == Act.play)
        {   // One ear flicks twice, the second time a little less.
            float n = (time - twitchAt) / 0.255f;
            if (n > 0 && n < 2) p.flick = twitch * (n < 1 ? 0.24f : 0.13f) * (float)Math.Pow(sin(PI * frac(n)), 3);
        }
        return p;
    }
    /// The left paw goes up and comes down. A cat turns a little while its paw is up, so that the paw can be seen from every side; which way depends on where it looks.
    static Pose Tap(float s, float way)
    {
        Pose p; if (s >= Contact) p = Moves.paw.At(s);
        else { float a = frac(way / (2 * PI)) * 360, far = a < 11 ? 1 : smooth((a - 225) / 90); p = Pose.Mix(Moves.paw.At(s), Moves.farPaw.At(s), far); }
        p.splay = 1; return p;
    }
    /// Standing still: it breathes, swings its tail, and now and then has a look to the side.
    Pose stand(float clock)
    {
        var p = Moves.idle.At(clock); float k = sin(PI * clamp01((frac(clock / 4) - 0.41f) / 0.41f)); k *= k;
        p.headYaw += 0.082f * k; p.headRoll += 0.084f * k; return p;
    }
    /// Turning on the spot: the feet of one diagonal stay where they are on the ground while the body turns over them, and the other two step ahead.
    /// step: how far it turns in one round of its feet. still: the part of the round a foot stands still.
    void tread(ref Pose p, float step, float still, float k)
    {
        float rounds = p.turn / step;
        void place(ref V3 foot, ref float toes, float late, float point)
        {
            float u = frac(rounds + late), x = (u - still) / (1 - still), a = (x < 0 ? 1 - 2 * u / still : 2 * smooth(x) - 1) * step * still / 2 * k, up = x < 0 ? 0 : sin(PI * x) * min(1, 2 * k);
            foot = new V3(foot.x * cos(a) - foot.y * sin(a), foot.x * sin(a) + foot.y * cos(a), foot.z + 13.7f * up); toes -= point * (float)Math.Pow(up, 2.6);
        }
        place(ref p.fl, ref p.flToes, 0, 1.5f); place(ref p.fr, ref p.frToes, 0.5f, 1.5f); place(ref p.hl, ref p.hlToes, 0.46f, 2); place(ref p.hr, ref p.hrToes, 0.96f, 2);
    }
}

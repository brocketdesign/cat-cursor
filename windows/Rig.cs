using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using static M;

[StructLayout(LayoutKind.Sequential)]
struct Prim             // one rounded bone, already projected to the screen
{
    public V4 a, b;     // x, y, depth, radius
    public V4 low;      // how high both ends are above the ground, and how flat they are
    public V4 up;       // "back of the cat" direction in view space, w = blend softness, below 0 if it blends only with the bone before it
    public V4 info;     // part, t0, t1, limb
}
[StructLayout(LayoutKind.Sequential)]
struct Uniforms
{
    public V4 view, headC, headF, headL, headU, fur, fur2, eye, pupil, outline, line, inner, acc;      // headU.w: whether colours meet in hard edges on it
    public V4 p1;       // pattern, outline width, eye mode, eye open
    public V4 p2;       // mouth, spinner (-1 = none), nose, eye size
    public V4 p3;       // shadow alpha, pupil size, animal, unused
    public V4 eyes, spot;       // the point between them, their size and how far out they are; the angles by which they look to the side and up, and whether it is the cat
    public V4 skull;    // the head as one ball: x, y, depth, radius
}
enum Part { body = 0, neck, head, foreleg, forelow, hindleg, hindlow, paw, ear, tail, acc, white, muzzle }
/// The parts whose bones melt into one shape. Each gets a thin line along its edge where it stands in front of another.
enum Limb { body = 0, head, leftEar, rightEar, leftFore, rightFore, leftHind, rightHind, tail, bib, extra, web }

/// The cat's shape: on the head in head units, everything else in units of the whole cat.
static class Fit
{
    // The body is a tube over three points that gets thicker the shorter it is; the neck gets thinner and ends in the middle of the skull.
    public const float bodyR = 16.18f, bodyLong = 34.3f, bodyLeast = 15.7f, neck = 0.672f, neckTip = 0.15f, bibR = 12.9f;
    // Its throat, from the front of the chest up under the chin. That is never seen on the outline, but it hides the line under the chin.
    public const float throatF = 4, throatR = 15, chinF = 4.6f, chinU = -9.2f, chinR = 9.1f;
    // The head is a ball, made wider by the cheeks. F is forward, L to the side, U up, R the radius.
    public const float skullF = 0.606f, skullU = -2.43f, ballF = 0.542f, ballL = 2.21f, ballU = -2.19f, ballR = 17.28f, cheekF = 0.709f, cheekL = 6.17f, cheekU = -1.55f, cheekR = 15.54f;
    // An ear stands on the head: where and how long; and in equal steps from its root to its tip how thick it is and how far apart its two strands are.
    public const float earF = 2.51f, earL = 12, earU = 8.95f, earLong = 21.7f, earLean = 0.05f, earIn = 0.033f, earSoft = 4.4f;
    public static readonly float[] earR = { 7.06f, 6.55f, 6.03f, 5.5f, 4.92f, 4.26f, 3.56f, 2.85f, 2.08f, 1.2f, 0.25f }, earW = { 2.44f, 2.58f, 2.59f, 2.5f, 2.37f, 2.27f, 2.13f, 1.98f, 1.77f, 1.38f, 0.49f };
    // An eye is a flat ring: how far forward, up and out it is, how large, and by what angles it looks to its side and up.
    public const float eyeF = 16.2f, eyeU = -3.8f, eyeOut = 8.18f, eyeSize = 5.2f, eyeSide = 0.3455f, eyeTilt = 0.1376f;
    // Legs: from the shoulder or hip over the knee and the heel to the toes, and how round the bends at the knee and the heel are.
    public const float foreRoot = 8.049f, foreKnee = 7.321f, foreHeel = 6.439f, foreToe = 5.256f, foreLong = 3.432f, foreSoft = 5.514f;
    public const float hindRoot = 9.696f, hindKnee = 8.347f, hindHeel = 6.364f, hindToe = 5.423f, hindLong = 3.902f, hindSoft = 8.592f;
    public static readonly float[] foreBends = { 0.656f, 0.273f }, hindBends = { 0.709f, 0.185f };
    public const float tailR = 4.98f, tailTip = 2.02f;
    public const float floor = -1.123f, press = 0.414f;                  // where the ground is, and how softly it presses
}

sealed class RigFrame
{
    public List<Prim> prims = new List<Prim>(80);
    public List<V4> lines = new List<V4>();       // the thin lines: points with half the width there, and 1 if the line goes on to the next one
    public Uniforms u;
    public V2 head, earTop, paw;
    public List<V2[]> bones = new List<V2[]>();
}

/// Canvas: 240 x 220 units, ground point of the cat at (120, 58), y up.
sealed class Rig
{
    public const float CanvasW = 240, CanvasH = 220, OriginX = 120, OriginY = 58;
    public const float CamS = 0.3746f, CamC = 0.9272f;      // the camera looks down 22 degrees
    public static V2 ProjectGround(float x, float y) => new V2(x, y * CamS);

    readonly RigFrame o = new RigFrame();
    readonly Pose pose; readonly float ch, sh, cx, sx, cy, sy; readonly bool rolling, cat;
    V3 F, L, U; float hs;

    Rig(Pose p, Style s, float heading)
    {
        cat = s.animal == Animal.cat && s.accessory != Accessory.santa;     // a hat needs the round head
        pose = p; ch = cos(heading); sh = sin(heading); cx = cos(p.rollX); sx = sin(p.rollX); cy = cos(p.rollY); sy = sin(p.rollY);
        rolling = abs(p.rollX) > 0.01f || abs(p.rollY) > 0.01f;
    }
    V3 Rot(V3 v) { if (!rolling) return v; var a = new V3(v.x * cy + v.z * sy, v.y, -v.x * sy + v.z * cy); return new V3(a.x, a.y * cx - a.z * sx, a.y * sx + a.z * cx); }
    V3 World(V3 q)
    {
        const float pivot = 23;
        q.z -= pivot; q = Rot(q); q.z += pivot;
        q.x *= 1 - pose.squash * 0.5f; q.y *= 1 - pose.squash * 0.5f; q.z = q.z * (1 + pose.squash) + pose.lift;
        return new V3(q.x * ch - q.y * sh + pose.sway, q.x * sh + q.y * ch, q.z);
    }
    V3 ViewDir(V3 d) { var q = Rot(d); var w = new V3(q.x * ch - q.y * sh, q.x * sh + q.y * ch, q.z); return new V3(w.x, w.y * CamS + w.z * CamC, -w.y * CamC + w.z * CamS); }
    static V3 Proj(V3 w) => new V3(w.x + OriginX, w.y * CamS + w.z * CamC + OriginY, -w.y * CamC + w.z * CamS);
    /// The body, the legs and the tail are pressed flat where they come close to the ground, down to about half of their height. The head and the ears keep their shape, and so does the tail when it is wrapped around a cat that rolls.
    float Pressed(float z, float r, Limb limb)
    {
        if (limb == Limb.head || limb == Limb.leftEar || limb == Limb.rightEar) return 1;
        float own = limb == Limb.body ? pose.flat : 1, room = (z - Fit.floor) * own / r + (limb == Limb.tail ? 4 * pose.tuck : 0), soft = max(Fit.press - abs(room - 1), 0) / Fit.press;
        return own / max(0.472f, min(room, 1) - soft * soft * Fit.press / 4);
    }
    V2 Flat(V3 p) { var q = Proj(World(p)); return new V2(q.x, q.y); }
    V3 H(float f, float l, float u) => pose.head + (F * f + L * l + U * u) * hs;

    void Add(V3 a, float ra, V3 b, float rb, Part part, float k, V3? up = null, float t0 = 0, float t1 = 1, Limb limb = Limb.body)
    {
        V3 wa = World(a), wb = World(b);
        o.prims.Add(new Prim { a = new V4(Proj(wa), ra), b = new V4(Proj(wb), rb), low = new V4(wa.z - Fit.floor, wb.z - Fit.floor, Pressed(wa.z, ra, limb), Pressed(wb.z, rb, limb)), up = new V4(ViewDir(up ?? new V3(0, 0, 1)), k), info = new V4((float)part, t0, t1, (float)limb) });
    }
    /// A line through these points with its corners rounded off, in this many steps each. A bend takes this part of half the bone on either side of it.
    static List<V4> Bent(V4[] p, float[] bends, int steps)
    {
        var to = new List<V4> { p[0] };
        for (int i = 1; i < p.Length - 1; i++)
        {
            V4 a = p[i] + (p[i - 1] - p[i]) * (bends[i - 1] / 2), b = p[i] + (p[i + 1] - p[i]) * (bends[i - 1] / 2);
            for (int j = 0; j <= steps; j++) { float t = (float)j / steps, u = 1 - t; to.Add(a * (u * u) + p[i] * (2 * u * t) + b * (t * t)); }
        }
        to.Add(p[p.Length - 1]); return to;
    }
    /// Shoulder or hip, knee, heel, toes, as one smooth tube. The bones keep their length, only a leg that has to reach further than that gets longer.
    void Leg(V3 from, V3 off, V3 heel, float toes, Limb limb, float facing)
    {
        bool front = limb == Limb.leftFore || limb == Limb.rightFore; float side = off.y > 0 ? 1 : -1, upper = front ? 12.502f : 13.617f, lower = front ? 11.699f : 12.304f;
        float up = front ? pose.splay * smooth((heel.z - 17) / 20) : 0; off += new V3(1.2f, side * 2.5f, 0.8f) * up;      // a shoulder goes along with a paw that is held up
        V3 root = from + new V3(off.x * cos(facing) - off.y * sin(facing), off.x * sin(facing) + off.y * cos(facing), off.z), way = heel - root;
        float far = max(way.Length, 0.001f), grow = max(1, far / (0.985f * (upper + lower))), a = upper * grow, b = lower * grow; var dir = way * (1 / far);
        // Elbows point back and knees forward, and to the side when it lies down.
        float low = front ? clamp01((30 - pose.chest.z) / 12) : clamp01((22 - pose.hip.z) / 9); var to = front ? new V3(-0.96f + 0.6f * low, side * 0.306f, -0.9f * low) : new V3(0.96f - 0.65f * low, side * 0.216f, 0.95f * low);
        float c = clamp((far * far + a * a - b * b) / (2 * far * a), -1, 1); V3 pole = (to - dir * V3.Dot(to, dir) + new V3(0, 0, 0.001f)).Unit, knee = root + (dir * c + pole * (float)Math.Sqrt(1 - c * c)) * a;
        float aside = up > 0 ? 0.45f * (float)Math.Atan2(way.y, way.x) * up : side * 0.049f;
        V3 foot = new V3(cos(toes) * cos(aside), cos(toes) * sin(aside), sin(toes)), toe = heel + foot * (front ? Fit.foreLong : Fit.hindLong);
        float rootR = front ? Fit.foreRoot : Fit.hindRoot, kneeR = front ? Fit.foreKnee : Fit.hindKnee, heelR = front ? Fit.foreHeel : Fit.hindHeel, toeR = front ? Fit.foreToe : Fit.hindToe;
        var bends = front ? Fit.foreBends : Fit.hindBends; var line = Bent(new[] { new V4(root, rootR), new V4(knee, kneeR), new V4(heel, heelR), new V4(toe, toeR) }, bends, 2);
        var along = Bent(new[] { new V4(0, 0, 0, 0), new V4(0.5f, 0, 0, 0), new V4(1, 0, 0, 0), new V4(1, 0, 0, 0) }, bends, 2);      // the same for how far down the leg that is
        for (int i = 1; i < line.Count; i++)
        {
            var part = i < 3 ? front ? Part.foreleg : Part.hindleg : i < 6 ? front ? Part.forelow : Part.hindlow : Part.paw;
            Add(line[i - 1].xyz, line[i - 1].w, line[i].xyz, line[i].w, part, front ? Fit.foreSoft : Fit.hindSoft, null, along[i - 1].x, along[i].x, limb);
        }
        o.bones.Add(new[] { Flat(root), Flat(knee), Flat(heel), Flat(heel + foot * 9.3f) });
        paws.Add((root, toe, heel.z, rootR, toeR));
    }
    readonly List<(V3 root, V3 toe, float heel, float thick, float thin)> paws = new List<(V3, V3, float, float, float)>();
    /// When its hips are down on the ground, fur fills the gaps between paws that stand side by side. As it gets up that draws back towards the shoulders. On its side or its back there is none, nor between paws that are held up.
    /// It has no line of its own, but it hides those of the paws behind it, less so (k) beside the hind paws.
    void Webs()
    {
        float low = clamp01((24.5f - pose.hip.z) / 5.5f) * clamp01(1 - 5 * abs(pose.rollX)) * (1 - pose.tuck); if (low <= 0) return;
        foreach (var (i, j, less) in new[] { (0, 1, 0f), (2, 0, 3f), (3, 1, 3f) })
        {
            float up = pose.splay * smooth((max(paws[i].heel, paws[j].heel) - 17) / 20), far = low * (1 - up) * clamp01(1.4f - abs(paws[i].heel - paws[j].heel) / 8);
            if (far > 0) Add(V3.Mix(paws[i].root, paws[i].toe, far), mix(paws[i].thick, paws[i].thin, far), V3.Mix(paws[j].root, paws[j].toe, far), mix(paws[j].thick, paws[j].thin, far), Part.paw, less, limb: Limb.web);
        }
    }

    public static RigFrame Build(Pose pose, Style s, float heading, EyeMode eyes, float spinner, float time, float shadow = 1) => new Rig(pose, s, heading).Run(s, eyes, spinner, time, shadow);

    RigFrame Run(Style s, EyeMode eyes, float spinner, float time, float shadow)
    {
        // Body: hips, belly, chest.
        var spine = pose.chest - pose.hip; float len = max(spine.Length, 0.001f); var axis = spine * (1 / len);
        var dorsal = (new V3(-axis.z, 0, axis.x) + new V3(0, 0, 0.001f)).Unit; float upright = smooth(((float)Math.Atan2(axis.z, hypot(axis.x, axis.y)) - 0.035f) / 0.8727f);
        var belly = (pose.hip + pose.chest) * 0.5f + dorsal * (0.121f - 0.198f * (len - 34.4f)); float full = max(Fit.bodyLeast, Fit.bodyR * (float)Math.Pow(Fit.bodyLong / max((belly - pose.hip).Length + (pose.chest - belly).Length, 1), 0.25)) * s.chub;
        float hr = full * pose.hipR, mr = full * pose.midR, cr = full * pose.chestR;
        V4 rear = new V4(pose.hip, hr), front = new V4(pose.chest, cr), middle = new V4(belly, mr) * (4 / 3f) - (rear + front) * (1 / 6f);      // the bend goes through the belly
        var trunk = Bent(new[] { rear, middle, front }, new[] { 1f }, 4);
        for (int i = 1; i < trunk.Count; i++) Add(trunk[i - 1].xyz, trunk[i - 1].w, trunk[i].xyz, trunk[i].w, Part.body, 0, dorsal);

        // Head frame
        float cyaw = cos(pose.headYaw), syaw = sin(pose.headYaw), cp = cos(pose.headPitch), sp = sin(pose.headPitch), cr2 = cos(pose.headRoll), sr = sin(pose.headRoll);
        F = new V3(cyaw * cp, syaw * cp, sp); V3 L0 = new V3(-syaw, cyaw, 0), U0 = V3.Cross(F, L0);
        L = L0 * cr2 + U0 * sr; U = U0 * cr2 - L0 * sr; hs = s.head * 1.1f;
        // Neck: from the chest through a point a little in front of the straight line, up into the head. When it sits, the fur of its chest hangs down to the front paws.
        V3 skull = H(Fit.skullF, 0, Fit.skullU), rise = (skull - pose.chest).Unit, nape = V3.Mix(pose.chest, skull, 0.465f + 0.06f * upright) + (axis - rise * V3.Dot(axis, rise)) * (0.135f * len);
        Add(pose.chest, cr, nape, Fit.neck * cr, Part.neck, 0, dorsal, t1: 0.5f); Add(nape, Fit.neck * cr, skull, Fit.neckTip, Part.neck, 0, dorsal, t0: 0.5f);
        Add(pose.chest + F * Fit.throatF, Fit.throatR * s.chub, H(Fit.chinF, 0, Fit.chinU), Fit.chinR * hs, Part.neck, -1, limb: Limb.web);
        if (pose.bib > 0.01f) Add(pose.chest, cr, V3.Mix(pose.chest, (pose.fl + pose.fr) * 0.5f + new V3(-2.71f, 0, 3.57f), pose.bib), Fit.bibR, Part.neck, 0, dorsal, 0.5f, 0.5f, Limb.bib);
        float R = 19 * hs, round = cat ? Fit.ballR * hs : 17 * hs;
        if (cat)
        {   // Broad from the front, round from the side.
            Add(H(Fit.ballF, -Fit.ballL, Fit.ballU), round, H(Fit.ballF, Fit.ballL, Fit.ballU), round, Part.head, 0, U, limb: Limb.head);
            Add(H(Fit.cheekF, -Fit.cheekL, Fit.cheekU), Fit.cheekR * hs, H(Fit.cheekF, Fit.cheekL, Fit.cheekU), Fit.cheekR * hs, Part.head, 0, U, limb: Limb.head);
        }
        else Add(H(-1.5f, 0, 2), 18 * hs, H(3, 0, -3), 16 * hs, Part.head, 0, U, limb: Limb.head);
        bool fox = s.animal == Animal.fox;
        if (fox || s.animal == Animal.dog) Add(H(8, 0, -6), 10 * hs, H(fox ? 23 : 19, 0, -7), (fox ? 3.2f : 7) * hs, Part.muzzle, 5, U, limb: Limb.head);
        if (s.animal == Animal.bear) Add(H(8, 0, -6), 9 * hs, H(15, 0, -6), 7 * hs, Part.muzzle, 3, U, limb: Limb.head);
        // A collar goes where the head rests on the chest, and at the back it stays on top of the fur.
        float apart = max((skull - pose.chest).Length, 1), seam = clamp((apart * apart + cr * cr - round * round) / (2 * apart * apart), 0.1f, 0.8f), throatR = max(cr * 0.6f, (float)Math.Sqrt(max(cr * cr - seam * seam * apart * apart, 0))); var throat = V3.Mix(pose.chest, skull, seam);
        float raised = clamp01((skull.z - pose.chest.z) / 8 - 1);              // not over a head that lies on the ground
        V3 Collar(V3 way, float r)
        {
            var q = throat + way * (throatR + r);
            for (int i = 0; i < 2; i++)
            {
                V3 back = pose.chest - belly; float t = clamp01(V3.Dot(q - belly, back) / max(V3.Dot(back, back), 1)); V3 off = q - V3.Mix(belly, pose.chest, t); float under = mix(mr, cr, t) + r - off.Length;
                if (under > 0) { V3 rise2 = off.Unit, head = (q - skull).Unit, on = rise2 - head * V3.Dot(rise2, head); q += on * (under * raised / max(V3.Dot(on, rise2), 0.3f)); }
            }
            return q;
        }

        // Ears
        float e = s.ears; var tips = new List<V3>();
        foreach (float side in new[] { 1f, -1f })
        {
            var limb = side > 0 ? Limb.leftEar : Limb.rightEar; float flick = max(0, pose.flick * side), back = min(1, pose.earBack + flick);
            if (s.animal == Animal.bunny)
            {
                float flop = 0.12f + back * 0.7f;
                V3 mid = H(-3 - 18 * flop, side * 9, 12 + 22 * e), tip = H(-4 - 46 * flop, side * (11 + 6 * flop), 10 + 46 * e * (1 - flop * 0.5f));
                Add(H(-1, side * 7, 11), 6, mid, 7.2f, Part.ear, 5, F, 0, 0.5f, limb);
                Add(mid, 7.2f, tip, 3.6f, Part.ear, 3, F, 0.5f, 1, limb);
            }
            else if (s.animal == Animal.bear) Add(H(-2, side * 12, 12), 7 * e, H(-3 - 4 * back, side * 14, 17), 7 * e, Part.ear, 2, F, limb: limb);
            else if (s.animal == Animal.dog)
            {
                Add(H(-2, side * 13, 12), 6, H(-3 - 6 * back, side * 20, 6), 7.5f * e, Part.ear, 3, F, t1: 0.5f, limb: limb);
                Add(H(-3 - 6 * back, side * 20, 6), 7.5f * e, H(-2 - 12 * back, side * 21, 6 - 15 * e), 6 * e, Part.ear, 2, F, t0: 0.5f, limb: limb);
            }
            else if (cat)
            {   // Two strands side by side that meet in the tip, so an ear is wide from the front and thinner from the side. It turns about its root, and the root of one that is laid far back slides over the head.
                int n = Fit.earR.Length - 1; float lean = pose.earSide * side, tilt = pose.earOut + (lean > 0 ? lean : lean / 4) + flick + Fit.earIn, laid = pose.earBack * Pose.EarFold + 0.6f * flick + Fit.earLean - 0.24f, slide = max(0, pose.earBack * Pose.EarFold - 0.54f) * 0.3f;
                var root = new V3(Fit.earF * cos(slide) - Fit.earU * sin(slide), Fit.earL, Fit.earF * sin(slide) + Fit.earU * cos(slide));
                V3 along = new V3(-sin(laid) * cos(tilt), sin(tilt), cos(laid) * cos(tilt)), across = new V3(sin(laid) * sin(tilt), cos(tilt), -cos(laid) * sin(tilt));
                V3 At(int i, float strand) { var q = root + along * (Fit.earLong * e * i / n) + across * (Fit.earW[i] * strand); return H(q.x, side * q.y, q.z); }
                for (int i = 0; i < n; i++) foreach (float strand in new[] { 1f, -1f })
                    Add(At(i, strand), Fit.earR[i] * hs, At(i + 1, strand), Fit.earR[i + 1] * hs, Part.ear, strand > 0 ? 0 : -Fit.earSoft, F, (float)i / n, (float)(i + 1) / n, limb);     // the strands blend with each other, but not along their length
                Add(H(Fit.cheekF, side * Fit.cheekL, Fit.cheekU), Fit.cheekR * hs, At(0, 1), Fit.earR[0] * hs, Part.head, 1000, limb: Limb.web);      // the side of the head goes straight up into the ear. It hides no line
                tips.Add(At(n, 0));
            }
            else
            {   // A leaf shape, low and far enough back to be clear of a hat.
                float tall = (24 - 6 * back) * e * (1 - pose.tuck * 0.55f);
                V3 mid = H(-2.5f - 4 * back, side * (11 + 2 * back), 9 + tall * 0.5f), tip = H(-4 - 11 * back, side * (13 + 6 * back), 9 + tall);
                Add(H(-2, side * 9, 7), 10.5f, mid, 6.9f, Part.ear, 6, F, 0, 0.5f, limb);
                Add(mid, 6.9f, tip, 1.5f + pose.tuck * 3, Part.ear, 5, F, 0.5f, 1, limb);
            }
        }

        // Legs
        float facing = 0.399f * (float)Math.Atan2(axis.y, axis.x);
        V3 shoulder = new V3(0.975f + 8.565f * upright, 7.878f + 0.354f * upright, -5.276f - 2.641f * upright), thigh = new V3(0.169f + 3.179f * upright, 8.429f + 5.876f * upright, -4.463f + 3.503f * upright); V3 Other(V3 v) => new V3(v.x, -v.y, v.z);
        Leg(pose.chest, shoulder, pose.fl, pose.flToes, Limb.leftFore, facing); Leg(pose.chest, Other(shoulder), pose.fr, pose.frToes, Limb.rightFore, facing);
        Leg(pose.hip, thigh, pose.hl, pose.hlToes, Limb.leftHind, facing); Leg(pose.hip, Other(thigh), pose.hr, pose.hrToes, Limb.rightHind, facing);
        Webs();

        // Tail: a smooth line through its four points
        var tail = new List<V2> { Flat(pose.hip) }; var start = pose.hip + pose.tail0;
        if (s.animal == Animal.bunny || s.animal == Animal.bear)
        {
            var n = pose.hip + new V3(-hr * 0.95f, 0, 4); tail.Add(Flat(n));
            Add(n, 7 * s.tail, n + new V3(-1, 0, 1), 7 * s.tail, s.animal == Animal.bunny ? Part.white : Part.tail, 1);
        }
        else
        {
            const int n = 18;
            V3 Along(float t)
            {
                float a = 3 * t, b = a - 1, c = a - 2, d = a - 3, k0 = -b * c * d / 6, k1 = a * c * d / 2, k2 = -a * b * d / 2, k3 = a * b * c / 6;
                var p = start + (pose.tail0 * (k0 - 1) + pose.tail1 * k1 + pose.tail2 * k2 + pose.tail3 * k3) * s.tail; if (!rolling) p.z = max(p.z, 3 - 30 * pose.tuck); return p;
            }
            float Rad(float t) => mix(Fit.tailR, Fit.tailTip, t) + (s.fluff - 1) * 4.2f * sin(PI * min(1, 0.12f + t * 0.86f)) * (1 - pose.tuck * 0.5f);
            var tp = Along(0); tail.Add(Flat(tp));
            for (int i = 0; i < n; i++)
            {
                float t0 = (float)i / n, t1 = (float)(i + 1) / n; var q = Along(t1);
                Add(tp, Rad(t0), q, Rad(t1), Part.tail, 0, new V3(-1, 0, 0), t0, t1, Limb.tail); tp = q; tail.Add(Flat(q));
            }
        }

        // Accessories
        if (s.accessory == Accessory.collar || s.accessory == Accessory.bow)
        {
            V3 f = (pose.head - pose.chest).Unit, fw = (new V3(f.z, 0, -f.x) + new V3(0.001f, 0, 0)).Unit, prev = Collar(fw, 0.6f);
            for (int i = 1; i <= 10; i++) { float a = i / 10f * 2 * PI; var q = Collar(fw * cos(a) + new V3(0, 1, 0) * sin(a), 0.6f); Add(prev, 2.6f, q, 2.6f, Part.acc, 0, limb: Limb.extra); prev = q; }
            var c = throat + fw * (throatR + 3.1f) - f;
            if (s.accessory == Accessory.collar) Add(c - f * 2.5f, 4, c - f * 3, 4, Part.white, 0, limb: Limb.extra);
            else
            {
                foreach (float y in new[] { 1f, -1f }) Add(c + new V3(0, y, 0), 1.6f, c + new V3(0, y * 8.5f, 0) + f * 0.5f, 5, Part.acc, 0, limb: Limb.extra);
                Add(c + fw * 2, 2.6f, c + fw * 2, 2.5f, Part.white, 0, limb: Limb.extra);
            }
        }
        else if (s.accessory == Accessory.santa)
        {
            float tilt = sin(time * 2) * 2; var prev = H(1, 12.5f, 14.5f);
            for (int i = 1; i <= 10; i++) { float a = i / 10f * 2 * PI; var q = H(1 + 10 * -sin(a), 12.5f * cos(a), 14.5f); Add(prev, 3.6f, q, 3.6f, Part.white, 0, limb: Limb.extra); prev = q; }
            Add(H(0, 0, 17), 11.5f, H(-5, 4, 33), 5.5f, Part.acc, 0, limb: Limb.extra);
            Add(H(-5, 4, 33), 5.5f, H(-12, 14 + tilt, 34), 2.6f, Part.acc, 1, limb: Limb.extra);
            Add(H(-13, 18 + tilt, 30), 4.8f, H(-13, 18 + tilt, 30.1f), 4.8f, Part.white, 0, limb: Limb.extra);
        }

        // Face frame, colours and switches for the shader
        var hc = Proj(World(H(1.2f, 0, 0))); var fur = Style.Vec(s.fur); float lum = fur.x * 0.3f + fur.y * 0.59f + fur.z * 0.11f;
        float Line(float x) => lum < 0.25f ? x + (1 - x) * 0.236f : x * 0.72f;
        var ear = Style.Vec(s.inner); bool marked = !cat || s.pattern != Pattern.solid || s.accessory != Accessory.none || Math.Max(Math.Abs(ear.x - fur.x), Math.Max(Math.Abs(ear.y - fur.y), Math.Abs(ear.z - fur.z))) > 0.2f;
        o.u.headC = new V4(hc, R); o.u.headF = new V4(ViewDir(F), cat ? 0.24f : 0); o.u.headL = new V4(ViewDir(L), 0); o.u.headU = new V4(ViewDir(U), marked ? 1 : 0);
        o.u.fur = fur; o.u.fur2 = Style.Vec(s.fur2); o.u.eye = Style.Vec(s.eye); o.u.pupil = Style.Vec(s.pupil);
        o.u.outline = Style.Vec(s.outline); o.u.inner = Style.Vec(s.inner); o.u.acc = Style.Vec(s.accessoryColor);
        o.u.line = new V4(Line(fur.x), Line(fur.y), Line(fur.z), 1);
        o.u.p1 = new V4((int)s.pattern, 3.1f * s.outlineWidth, (int)eyes, pose.eyeOpen);
        o.u.p2 = new V4(pose.mouth, spinner, s.nose ? 1 : 0, s.eyeSize);
        var face = Proj(World(cat ? H(Fit.eyeF, 0, Fit.eyeU) : H(1.2f, 0, 0) + (F * 0.9f + U * 0.03f) * R));
        o.u.eyes = new V4(face.x, face.y, (cat ? Fit.eyeSize * hs : 0.245f * R) * s.eyeSize, cat ? Fit.eyeOut * hs : 0.43f * R);
        o.u.spot = cat ? new V4(Fit.eyeSide, Fit.eyeTilt, 1, 0) : new V4(0.445f, 0.03f, 0, 0);
        o.u.p3 = new V4(0.14f * shadow, s.pupilSize, (int)s.animal, 0);
        o.u.skull = new V4(Proj(World(cat ? skull : H(0.75f, 0, -0.5f))), round);
        Lines(o.prims, s.animal == Animal.dog, pose.tuck, o.lines);
        o.u.view.z = o.prims.Count; o.u.view.w = time;
        o.head = new V2(o.u.skull.x, o.u.skull.y);
        if (tips.Count == 0) { tips.Add(H(-4, 13, 38)); tips.Add(H(-4, -13, 38)); }
        o.earTop = new V2(hc.x, tips.Max(p => Flat(p).y));
        var down = V3.Mix(pose.fl, pose.fr, clamp01((pose.fr.x - pose.fl.x) / 12 + 0.5f)); o.paw = Flat(new V3(down.x + 2.7f, down.y, 0));
        o.bones.Add(tail.ToArray());
        o.bones.Add(new[] { Flat(pose.hip), Flat(belly), Flat(pose.chest), Flat(nape), Flat(skull) });
        for (int i = 0; i < 2; i++) o.bones.Add(new[] { Flat(skull), Flat(H(2, i == 0 ? 12 : -12, 10)), Flat(tips[i]) });
        return o;
    }
    /// A bone and what does not change from one place to the next: its middle, how far it reaches, and its way across the picture.
    sealed class Disc
    {
        public readonly Prim q; public readonly int limb; public readonly float far; public readonly V2 mid; public readonly bool pressed; readonly float dx, dy, along, s, c; readonly bool round;
        public Disc(Prim q)
        {
            this.q = q; limb = (int)q.info.w; dx = q.b.x - q.a.x; dy = q.b.y - q.a.y; along = hypot(dx, dy); mid = new V2((q.a.x + q.b.x) / 2, (q.a.y + q.b.y) / 2); far = along / 2 + max(q.a.w, q.b.w) / min(1, min(q.low.z, q.low.w));
            float thin = q.a.w - q.b.w; round = along * along <= thin * thin + 0.0001f; s = round ? 0 : thin / along; c = (float)Math.Sqrt(1 - s * s); pressed = q.low.z != 1 || q.low.w != 1;
        }
        public bool Beyond(V2 p, float reach) { float x = p.x - mid.x, y = p.y - mid.y, r = far + reach; return x * x + y * y > r * r; }
        /// How far the edge is, and the place along the bone where it is nearest, if it is not pressed flat.
        public float Edge(V2 p, out float t)
        {
            float x = p.x - q.a.x, y = p.y - q.a.y; if (round) { float a = hypot(x, y) - q.a.w, b = hypot(x - dx, y - dy) - q.b.w; t = a < b ? 0 : 1; return min(a, b); }
            float u = abs(dx * y - dy * x) / along, v = (dx * x + dy * y) / along, k = v * c - u * s; t = clamp01((v - u * s / c) / along);
            return k < 0 ? hypot(u, v) - q.a.w : k > c * along ? hypot(u, v - along) - q.b.w : u * c + v * s - q.a.w;
        }
    }
    /// How far the edge of a bone is and the way straight out of it, and the middle of the bone where that is nearest and the way from there: the same as `hit` in the shader.
    static float Hit(Disc d, V2 p, out V2 way, out V4 core, out V2 off)
    {
        var q = d.q; float flat = 1, t, thinner = 0, edge;
        V2 From(float at, float f) => new V2(p.x - mix(q.a.x, q.b.x, at), (p.y - mix(q.a.y, q.b.y, at)) * f);
        float Cone(out float at)
        {
            float dx = q.b.x - q.a.x, dy = (q.b.y - q.a.y) * flat, x = p.x - q.a.x, y = (p.y - q.a.y) * flat, along = hypot(dx, dy), thin = q.a.w - q.b.w;
            if (along * along <= thin * thin + 0.0001f) { float a = hypot(x, y) - q.a.w, b = hypot(x - dx, y - dy) - q.b.w; at = thinner = a < b ? 0 : 1; return min(a, b); }
            float s = thin / along, c = (float)Math.Sqrt(1 - s * s), u = abs(dx * y - dy * x) / along, v = (dx * x + dy * y) / along, k = v * c - u * s, lean = u * s / c; at = clamp01((v - lean) / along); thinner = clamp01((v + lean) / along);
            return k < 0 ? hypot(u, v) - q.a.w : k > c * along ? hypot(u, v - along) - q.b.w : u * c + v * s - q.a.w;
        }
        float Height(float at) => mix(q.a.w, q.b.w, at) / mix(q.a.w / q.low.z, q.b.w / q.low.w, at);
        float Flattened(float at) { float f = Height(at); var o = From(at, f); float wide = hypot(o.x, o.y); return (wide - mix(q.a.w, q.b.w, at)) * wide / max(hypot(o.x, o.y * f), 0.001f); }
        if (!d.pressed) edge = d.Edge(p, out t);
        else if (q.info.x > 2 && q.info.x < 8 && abs(q.low.z - q.low.w) > 0.02f)
        {
            edge = d.Edge(p, out t);
            if (edge < 12)
            {
                float w = 0.5f, a = Flattened(0), b = Flattened(0.5f), c = Flattened(1); t = 0.5f;
                for (int i = 0; i < 4; i++)
                {
                    if (min(a, c) < b) { if (a < c) { t -= w; b = a; } else { t += w; b = c; } }
                    w /= 2; a = Flattened(max(t - w, 0)); c = Flattened(min(t + w, 1));
                }
                t = clamp01(t + w * max(-1.5f, min(1.5f, (a - c) / max(a + c - 2 * b, 0.0001f) / 2))); edge = Flattened(t); flat = Height(t);
            }
        }
        else
        {
            flat = (q.low.z + q.low.w) / 2; edge = Cone(out t); if (q.low.z != q.low.w) { flat = mix(q.low.z, q.low.w, thinner); edge = Cone(out t); }
            var o = From(t, flat); edge *= hypot(o.x, o.y) / max(hypot(o.x, o.y * flat), 0.001f);
        }
        off = From(t, flat); way = Unit(new V2(off.x, off.y * flat)); core = q.a + (q.b - q.a) * t; return edge;
    }
    static V2 Unit(V2 v) => v * (1 / max(hypot(v.x, v.y), 0.001f));
    /// Two outlines grow together, the more so the larger `k` is.
    static float Meld(float a, float b, float k) { if (k < 0.01f) return min(a, b); float h = max(k - abs(a - b), 0) / k; return min(a, b) - h * h * k * 0.25f; }

    /// When a limb gets a thin line along its edge. The edge has to lie this deep inside the outline of everything else, for a cat that is curled up to roll by some more or less, and the limb has to be this much nearer to the viewer than what is behind it: than the body, the head, an ear, a leg, the other leg of its pair, the tail, the fur of the chest, and what fills a gap. The middle of the line runs a little outside the edge.
    sealed class Rim
    {
        public float deep, curled, off; public float[] than;
        public static readonly Rim head = new Rim { deep = 0.35f, curled = 2, off = -0.175f, than = new[] { 3.4f, 0, 0, 2.2f, 2.2f, 1.5f, 5.25f, 0 } }, ear = new Rim { deep = 1.45f, curled = -1, off = 0.45f, than = new[] { 5f, 0, 3, 2, 2, 3, -8, -99 } };
        public static readonly Rim fore = new Rim { deep = 1.85f, off = 0.4f, than = new[] { 2.25f, 2.75f, 2.75f, 2.5f, 2.9f, -1, -7.25f, -0.75f } }, hind = new Rim { deep = 1.05f, curled = 1.9f, off = 0.3f, than = new[] { 2.9f, 1.75f, 1.75f, 1.8f, 0, -1, -8, -0.75f } }, tail = new Rim { deep = 0.85f, off = 0.45f, than = new[] { 1.65f, 2.5f, 2.5f, 1.2f, 1.2f, 0, -8, -99 } };
    }
    /// The thin lines of a dark cat: each limb has one along its edge where that stands clearly in front of something else.
    /// This goes once around every limb and looks which places of its outline are seen. Each stretch of those gets a line that runs on a little at both ends and gets thinner there, but one that is too short would only look like a scratch, so it is left out.
    static void Lines(List<Prim> prims, bool dog, float curled, List<V4> lines)
    {
        const float step = 2, half = 0.454f, least = 5.6f, on = 7; const int head = 1; var all = prims.ConvertAll(q => new Disc(q)); var apart = new float[10];
        for (int limb = 1; limb < 9; limb++)
        {
            var own = all.FindAll(b => b.limb == limb); if (own.Count == 0) continue; bool ear = (limb == 2 || limb == 3) && !dog, pair = own.Count > 1 && own[1].q.up.w < 0; var rim = limb == head ? Rim.head : ear ? Rim.ear : limb < 6 ? Rim.fore : limb < 8 ? Rim.hind : Rim.tail;
            // Everything it can stand in front of, and how much nearer it has to be than that. For the line of the head the ears do not count, nor does the head for those of the ears.
            var skull = ear ? all.FindAll(b => b.limb == head) : null; var rest = new List<(Disc bone, float than)>();
            foreach (var b in all)
            {
                int g = b.limb; float k = b.q.up.w; if (g == limb || g == (int)Limb.extra || ear && g == head || limb == head && (g == 2 || g == 3)) continue;
                rest.Add((b, g == (int)Limb.web && k >= 0 ? rim.than[7] - k : rim.than[g == 11 ? 0 : g < 3 ? g : g == 3 ? 2 : g < 8 ? (g / 2 == limb / 2 ? 4 : 3) : g - 3]));
            }
            // The smooth outline of the limb: how far it is, the way straight out of it, how close to the viewer the bone there is, and above 0 unless there cannot be a line.
            float Skin(V2 p, out V2 way, out float z, out float clear)
            {
                float d = 1000, best = 1000, strand = 1000; way = new V2(0, 0); z = 0; clear = 2; var aside = way;
                for (int j = 0; j < own.Count; j++)
                {
                    var b = own[j]; if (d < 900 && b.Beyond(p, max(d, 0) + 9)) { strand = 1000; continue; }
                    float e = Hit(b, p, out var to, out var core, out _), k = b.q.up.w; if (e < best) { best = e; z = core.z; }
                    if (pair)                                                  // the two strands of an ear blend with each other, but not along their length
                    {
                        if (j % 2 == 0) { strand = e; aside = to; } else { float u = max(-k - abs(e - strand), 0) / -k / 2; to = aside + (to - aside) * (e < strand ? 1 - u : u); e = Meld(e, strand, -k); }
                        k = 0;
                    }
                    else if (limb > 3 && limb < 8) { var u = Unit(way) - to; float bend = hypot(u.x, u.y); k *= min(1, bend * bend / 2); }      // the bones of a leg melt into each other where they meet at an angle
                    if (k < 0.01f) { if (e < d) { d = e; way = to; } } else { float u = max(k - abs(e - d), 0) / k / 2; way += (to - way) * (e < d ? 1 - u : u); d = Meld(d, e, k); }
                }
                if (ear)                                                       // an ear is one shape with the head, which counts a little smaller. The line starts where that stands clear of the head, and runs on along the top of the head in front of the other ear
                {
                    float near = 1000; V2 up = way, over = way; var top = new V4(0, 0, 0, 0); foreach (var b in skull) { float e = Hit(b, p, out var to, out var core, out var off); if (e < near) { near = e; up = to; top = core; over = off; } }
                    z = mix(top.z, z, clamp01(0.75f + (near + 1.77f - d) / 47.5f)); clear = min(hypot(hypot(over.x, over.y), max(z - top.z, 0)) - top.w - 7, 15 - d);
                    if (near + 1.35f < d) { d = near + 1.35f; way = up; }
                }
                way = Unit(way); return d;
            }
            // Above 0 where the edge of the limb is seen.
            float Seen(V2 p, float z, float clear)
            {
                float m = min(2, clear); if (m <= -2) return -2;
                for (int g = 0; g < 10; g++) apart[g] = 1000;
                foreach (var (b, than) in rest)
                {
                    if (b.Beyond(p, 7.3f)) continue;
                    float e = Hit(b, p, out _, out var core, out var off), high = core.w * core.w - off.x * off.x - off.y * off.y; if (b.limb < 10) apart[b.limb] = min(apart[b.limb], e);
                    if (high > 0) { m = min(m, z - core.z - (float)Math.Sqrt(high) - than); if (m <= -2) return -2; }
                }
                float d = min(apart[0], apart[9]); for (int g = 1; g < 9; g++) d = Meld(d, apart[g], g == head ? 5.18f : g < 4 ? 2.5f : g < 6 ? 4.66f : g < 8 ? 3.91f : 5.65f);
                return max(-2, min(m, -d - rim.deep - rim.curled * curled));
            }
            // Around the limb, from its highest place.
            var at = new V2(0, -1000); var round = new List<(V2 p, V2 way, float seen)>(160);
            foreach (var b in own) foreach (var (end, flat) in new[] { (b.q.a, b.q.low.z), (b.q.b, b.q.low.w) }) { float top = end.y + end.w / max(1, flat); if (top > at.y) at = new V2(end.x, top); }
            for (int i = 0; i < 160; i++)
            {
                float d = Skin(at, out var way, out float z, out float clear); at -= way * d; if (i == 0) { d = Skin(at, out way, out z, out clear); at -= way * d; }
                if (i > 2 && hypot(at.x - round[0].p.x, at.y - round[0].p.y) < 1.1f && way.x * round[0].way.x + way.y * round[0].way.y > 0) break;
                round.Add((at, way, Seen(at, z, clear))); at += new V2(-way.y, way.x) * step;
            }
            // The stretches that are seen: how far along the way they start and end, and how much of the line of a short one is left.
            int n = round.Count, hidden = round.FindIndex(q => q.seen <= 0), first = Math.Max(hidden, 0); if (n < 3) continue;
            var along = new float[n + 1]; var stretches = new List<(float from, float to, float left)>(); float from = 0;
            for (int j = 0; j < n; j++)
            {
                var a = round[(first + j) % n]; var b = round[(first + j + 1) % n]; float len = hypot(a.p.x - b.p.x, a.p.y - b.p.y); along[j + 1] = along[j] + len; if (a.seen > 0 == b.seen > 0) continue;
                float to = along[j] + len * a.seen / (a.seen - b.seen); if (b.seen > 0) from = to; else { float left = clamp01(to - from - least + 0.5f); if (left > 0) stretches.Add((from, to, left)); }
            }
            var wide = new float[n + 1];
            for (int j = 0; j <= n; j++)
            {
                float w = hidden < 0 ? 1 : 0; if (hidden >= 0) foreach (var q in stretches) for (int turn = -1; turn < 2; turn++) { float s = along[j] + turn * along[n]; w += q.left * (smooth((s - q.from) / (2 * on) + 0.5f) - smooth((s - q.to) / (2 * on) + 0.5f)); }
                wide[j] = half * w;
            }
            V4 Point(int j, float goes) { var q = round[(first + j) % n]; var p = q.p + q.way * rim.off; return new V4(p.x, p.y, wide[j], goes); }
            int last = -1;
            for (int j = 0; j < n; j++) if (max(wide[j], wide[j + 1]) > 0.02f)
            {
                if (last == j) lines[lines.Count - 1] = Point(j, 1); else lines.Add(Point(j, 1));
                lines.Add(Point(j + 1, 0)); last = j + 1;
            }
        }
    }
}

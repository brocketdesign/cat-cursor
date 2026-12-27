using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static M;

[StructLayout(LayoutKind.Sequential)]
struct Prim             // one rounded bone, already projected to the screen
{
    public V4 a, b;     // x, y, depth, radius
    public V4 sh;       // shadow end points on the ground
    public V4 up;       // "back of the cat" direction in view space, w = blend softness
    public V4 info;     // part, t0, t1, which ear (1 or -1)
}
[StructLayout(LayoutKind.Sequential)]
struct Uniforms
{
    public V4 view, headC, headF, headL, headU, fur, fur2, eye, pupil, outline, line, inner, acc;
    public V4 p1;       // pattern, outline width, eye mode, eye open
    public V4 p2;       // mouth, spinner (-1 = none), nose, eye size
    public V4 p3;       // shadow alpha, pupil size, animal, unused
}
enum Part { body = 0, neck, head, foreleg, forelow, hindleg, hindlow, paw, ear, tail, acc, white, muzzle, quill, quillCoat, figure, panel, trim, energy }

sealed class RigFrame
{
    public List<Prim> prims = new List<Prim>(80);
    public Uniforms u;
    public V2 head, earTop, paw, attackBase, attackDir;
    public List<V2[]> bones = new List<V2[]>();
}

/// Canvas: 240 x 220 units, ground point of the cat at (120, 58), y up.
sealed class Rig
{
    public const float CanvasW = 240, CanvasH = 220, OriginX = 120, OriginY = 58;
    const float camS = 0.42f, camC = 0.9075f;       // camera looks down about 25 degrees
    public static V2 ProjectGround(float x, float y) => new V2(x, y * camS);

    readonly RigFrame o = new RigFrame();
    readonly Pose pose; readonly float ch, sh, cx, sx, cy, sy; readonly bool rolling;
    V3 F, L, U; float hs;

    Rig(Pose p, float heading)
    {
        pose = p; ch = cos(heading); sh = sin(heading); cx = cos(p.rollX); sx = sin(p.rollX); cy = cos(p.rollY); sy = sin(p.rollY);
        rolling = abs(p.rollX) > 0.01f || abs(p.rollY) > 0.01f;
    }
    V3 Rot(V3 v) { if (!rolling) return v; var a = new V3(v.x * cy + v.z * sy, v.y, -v.x * sy + v.z * cy); return new V3(a.x, a.y * cx - a.z * sx, a.y * sx + a.z * cx); }
    V3 World(V3 q)
    {
        const float pivot = 23;
        q.z -= pivot; q = Rot(q); q.z += pivot;
        q.x *= 1 - pose.squash * 0.5f; q.y *= 1 - pose.squash * 0.5f; q.z = q.z * (1 + pose.squash) + pose.lift;
        return new V3(q.x * ch - q.y * sh, q.x * sh + q.y * ch, q.z);
    }
    V3 ViewDir(V3 d) { var q = Rot(d); var w = new V3(q.x * ch - q.y * sh, q.x * sh + q.y * ch, q.z); return new V3(w.x, w.y * camS + w.z * camC, -w.y * camC + w.z * camS); }
    static V3 Proj(V3 w) => new V3(w.x + OriginX, w.y * camS + w.z * camC + OriginY, -w.y * camC + w.z * camS);
    static V2 Ground(V3 w) => new V2(w.x + w.z * 0.24f + OriginX, (w.y - w.z * 0.02f) * camS + OriginY - 1);
    V2 Flat(V3 p) { var q = Proj(World(p)); return new V2(q.x, q.y); }
    V3 H(float f, float l, float u) => pose.head + (F * f + L * l + U * u) * hs;

    void Add(V3 a, float ra, V3 b, float rb, Part part, float k, V3? up = null, float t0 = 0, float t1 = 1, float side = 0)
    {
        V3 wa = World(a), wb = World(b); V2 ga = Ground(wa), gb = Ground(wb);
        o.prims.Add(new Prim { a = new V4(Proj(wa), ra), b = new V4(Proj(wb), rb), sh = new V4(ga.x, ga.y, gb.x, gb.y), up = new V4(ViewDir(up ?? new V3(0, 0, 1)), k), info = new V4((float)part, t0, t1, side) });
    }
    void Leg(V3 root, V3 paw, bool front)
    {
        var knee = V3.Mix(root, paw, 0.52f) + new V3(front ? -2 : 4, 0, 0); var foot = paw + new V3(3.2f, 0, 0);
        Add(root, front ? 8 : 9.4f, knee, 6.7f, front ? Part.foreleg : Part.hindleg, 6, t1: 0.5f);
        Add(knee, 6.7f, paw, 6, front ? Part.forelow : Part.hindlow, 4, t0: 0.5f);
        Add(paw, 6.2f, foot, 6, Part.paw, 2);
        o.bones.Add(new[] { Flat(root), Flat(knee), Flat(paw), Flat(foot) });
    }

    public static RigFrame Build(Pose pose, Style s, float heading, EyeMode eyes, float spinner, float time, float shadow = 1) {
        if (s.animal == Animal.hedgehog) { pose.hip.z *= 0.82f; pose.chest.z *= 0.82f; pose.head.z *= 0.79f; }
        return new Rig(pose, heading).Run(s, eyes, spinner, time, shadow);
    }

    RigFrame Monster(Style s, EyeMode eyes, float spinner, float time, float shadow)
    {
        bool dino = s.animal == Animal.godzilla; float crouch = (pose.hip.z - 33) * 0.65f;
        var waist = new V3(-5, 0, 31 + crouch); var shoulders = new V3(2, 0, 55 + crouch);
        var skull = new V3(7 + (pose.head.x - 23) * 0.22f, pose.head.y * 0.35f, 75 + (pose.head.z - 58) * 0.65f);
        float yaw = pose.headYaw * 0.7f, pitch = pose.headPitch * 0.45f;
        F = new V3(cos(yaw) * cos(pitch), sin(yaw) * cos(pitch), sin(pitch)); L = new V3(-sin(yaw), cos(yaw), 0); U = V3.Cross(F, L); hs = s.head;
        V3 Hm(float f, float l, float u) => skull + (F * f + L * l + U * u) * hs;
        Add(waist, (dino ? 17 : 12) * s.chub, shoulders, (dino ? 13 : 14) * s.chub, Part.figure, 5);
        Add(shoulders, 10, skull - U * 8, 11, Part.figure, 4);
        var hand = shoulders;
        foreach (float side in new[] { 1f, -1f })
        {
            var hind = side > 0 ? pose.hl : pose.hr; var fore = side > 0 ? pose.fl : pose.fr;
            var foot = new V3((hind.x + 20) * 0.65f, side * 9, max(4, hind.z * 0.65f));
            var knee = V3.Mix(waist + new V3(0, side * 8, 0), foot, 0.48f) + new V3(4, 0, 0);
            Add(waist + new V3(0, side * 8, 0), dino ? 9 : 7, knee, 7, Part.figure, 4);
            Add(knee, 6.5f, foot, 5.5f, Part.figure, 3);
            Add(foot, 6.5f, foot + new V3(dino ? 8 : 5, 0, 0), 5, Part.figure, 2);
            var shoulder = shoulders + new V3(0, side * 12, -1);
            var palm = shoulders + new V3(8 + (fore.x - 13) * 0.48f, side * 15, -14 + (fore.z - 5) * 0.65f);
            var elbow = V3.Mix(shoulder, palm, 0.5f) - new V3(4, 0, 1);
            Add(shoulder, 6.5f, elbow, 4.8f, Part.figure, 3); Add(elbow, 4.8f, palm, 5, Part.figure, 3);
            if (dino) { for (int toe = -1; toe <= 1; toe++) Add(palm + new V3(2, toe * 2.8f, 0), 1.2f, palm + new V3(5, toe * 2.8f, -1), 0.6f, Part.white, 0); }
            else if (side < 0) hand = palm;
            o.bones.Add(new[] { Flat(shoulder), Flat(elbow), Flat(palm) }); o.bones.Add(new[] { Flat(waist), Flat(knee), Flat(foot) });
        }
        float R = 17 * hs;
        if (dino)
        {
            Add(waist + new V3(10, 0, -4), 10, shoulders + new V3(10, 0, -4), 8, Part.panel, 2);
            Add(Hm(-3, 0, 1), 16 * hs, Hm(4, 0, -1), 13 * hs, Part.head, 4, U);
            Add(Hm(8, 0, -5), 9 * hs, Hm(22, 0, -6), 6 * hs, Part.muzzle, 4, U);
            Add(Hm(9, 0, -11), 6 * hs, Hm(20, 0, -11), 4 * hs, Part.panel, 1);
            foreach (float side in new[] { -1f, 1f }) for (int i = 0; i < 3; i++) { float x = i * 3.1f + 11; Add(Hm(x, side * 5, -9), 1.2f, Hm(x, side * 5, -12), 0.45f, Part.white, 0); }
            for (int i = 0; i < 6; i++) { float k = i / 5f; var center = V3.Mix(waist, shoulders, k) - new V3(13, 0, 0); Add(center, 5, center + new V3(-9 - 3 * sin(k * PI), 0, 9), 0.8f, Part.energy, 0.4f); }
            var last = waist - new V3(8, 0, 4); var tailPts = new List<V2> { Flat(last) };
            for (int i = 0; i < 12; i++)
            {
                float k = i / 12f; var next = last + new V3(-4.8f * s.tail, sin(k * 4 + time * 2) * k * 2, -1.1f + 0.5f * sin(k * 3));
                Add(last, 10 * (1 - k) + 1, next, 10 * (1 - (i + 1) / 12f) + 1, Part.figure, 2);
                if (i < 7) Add(last + new V3(0, 0, 5), 3.4f * (1 - k), last + new V3(-3, 0, 13 * (1 - k)), 0.5f, Part.energy, 0);
                last = next; tailPts.Add(Flat(last));
            }
            o.bones.Add(tailPts.ToArray()); o.attackBase = Flat(Hm(24, 0, -9)); var dir = ViewDir(F); o.attackDir = new V2(dir.x, dir.y);
        }
        else
        {
            R = 18 * hs;
            Add(Hm(-3, 0, 5), 18 * hs, Hm(-2, 0, -5), 17 * hs, Part.figure, 3);
            Add(Hm(-6, 0, -7), 15 * hs, Hm(-7, 0, -14), 19 * hs, Part.panel, 2);
            Add(Hm(9, 0, 3), 12 * hs, Hm(11, 0, -9), 10 * hs, Part.trim, 2);
            foreach (float side in new[] { -1f, 1f })
            {
                Add(Hm(21, side * 5, 5), 3.6f * hs, Hm(16, side * 12, 6), 3.3f * hs, Part.panel, 0);
                Add(Hm(21, side * 2, -3), 3 * hs, Hm(18, side * 9, -12), 4 * hs, Part.panel, 0);
                Add(Hm(24, side * 2, -6), 1.1f, Hm(22, side * 5, -12), 0.8f, Part.trim, 0);
            }
            Add(Hm(22, 0, -4), 2, Hm(22, 0, -13), 4.2f, Part.panel, 0);
            for (int side = -1; side <= 1; side++) Add(shoulders + new V3(-8, side * 9, 0), 7, waist + new V3(-14, side * 13, -17 + sin(time * 5 + side) * 2), 8, Part.panel, 3);
            var chest = shoulders + new V3(13, 0, -10);
            Add(chest + new V3(0, 0, -4), 5.5f, chest + new V3(0, 0, 4), 5.5f, Part.trim, 0);
            for (int j = -1; j <= 1; j++) Add(chest + new V3(4, j * 3, 1), 1.2f, chest + new V3(4, j * 3, 3), 1.2f, j == 0 ? Part.white : Part.energy, 0);
            Add(hand - new V3(0, 0, 4), 2.4f, hand + new V3(0, 0, 5), 2.4f, Part.trim, 0);
            o.attackBase = Flat(hand + new V3(0, 0, 5)); o.attackDir = new V2(0, 1);
        }
        var hc = Proj(World(skull)); var fur = Style.Vec(s.fur); float lum = fur.x * 0.3f + fur.y * 0.59f + fur.z * 0.11f;
        float Line(float x) => lum < 0.25f ? x + (1 - x) * 0.26f : x * 0.72f;
        o.u.headC = new V4(hc, R); o.u.headF = new V4(ViewDir(F), 0); o.u.headL = new V4(ViewDir(L), 0); o.u.headU = new V4(ViewDir(U), 0);
        o.u.fur = fur; o.u.fur2 = Style.Vec(s.fur2); o.u.eye = Style.Vec(s.eye); o.u.pupil = Style.Vec(s.pupil); o.u.outline = Style.Vec(s.outline); o.u.inner = Style.Vec(s.inner); o.u.acc = Style.Vec(s.accessoryColor);
        o.u.line = new V4(Line(fur.x), Line(fur.y), Line(fur.z), 1);
        o.u.p1 = new V4(0, 2.5f * s.outlineWidth, (int)eyes, pose.eyeOpen); o.u.p2 = new V4(pose.mouth, spinner, 0, s.eyeSize); o.u.p3 = new V4(0.17f * shadow, s.pupilSize, (int)s.animal, 0);
        o.u.view.z = o.prims.Count; o.u.view.w = time; o.head = new V2(hc.x, hc.y); o.earTop = Flat(skull + new V3(0, 0, 24)); o.paw = Flat(hand);
        return o;
    }

    RigFrame Run(Style s, EyeMode eyes, float spinner, float time, float shadow)
    {
        if (s.animal == Animal.godzilla || s.animal == Animal.vader) return Monster(s, eyes, spinner, time, shadow);
        // Torso
        var axis = (pose.chest - pose.hip).Unit;
        var dorsal = (new V3(-axis.z, 0, axis.x) + new V3(0, 0, 0.001f)).Unit;
        float hr = pose.hipR * s.chub, cr = pose.chestR * s.chub;
        Add(pose.hip, hr, pose.chest, cr, Part.body, 0, dorsal);

        // Hedgehog coat and tapered quills, anchored to the animated torso.
        if (s.animal == Animal.hedgehog)
        {
            var side = new V3(0, 1, 0);
            // Lift the front of the coat behind the head, beyond the ear tips.
            var rear = pose.hip - axis * 3 + dorsal * 4;
            var front = pose.head - axis * 18 + dorsal * 6;
            float rearR = hr * 1.1f, frontR = cr * 1.02f;
            Add(rear, rearR, front, frontR, Part.quillCoat, 3);
            for (int row = 0; row < 6; row++)
            {
                float t = row / 5f, r = rearR + (frontR - rearR) * t; var center = V3.Mix(rear, front, t);
                for (int col = -2; col <= 2; col++)
                {
                    float angle = col * 0.62f + (row % 2 == 0 ? 0.10f : -0.10f);
                    var radial = dorsal * cos(angle) + side * sin(angle);
                    var root = center + radial * (r * 0.91f) - axis * (row == 0 ? 5 : 0);
                    var tip = root + radial * (8 + (row + col + 2) % 3 * 1.2f) - axis * 5;
                    Add(root, 4.2f, tip, 0.7f, Part.quill, 0.6f, radial);
                }
            }
            // A small rear fan gives the back edge the same spiky silhouette.
            for (int i = -2; i <= 2; i++)
            {
                float angle = i * 0.48f;
                var radial = axis * -cos(angle) + dorsal * sin(angle);
                var root = rear + radial * (rearR * 0.91f);
                Add(root, 4.2f, root + radial * 8, 0.7f, Part.quill, 0.6f, radial);
            }
        }

        // Head frame
        float cyaw = cos(pose.headYaw), syaw = sin(pose.headYaw), cp = cos(pose.headPitch), sp = sin(pose.headPitch), cr2 = cos(pose.headRoll), sr = sin(pose.headRoll);
        F = new V3(cyaw * cp, syaw * cp, sp); V3 L0 = new V3(-syaw, cyaw, 0), U0 = V3.Cross(F, L0);
        L = L0 * cr2 + U0 * sr; U = U0 * cr2 - L0 * sr; hs = s.head * 1.1f;
        var neckEnd = V3.Mix(pose.chest, pose.head, 0.6f);
        Add(pose.chest, cr * 0.92f, neckEnd, 13 * hs, Part.neck, 9, dorsal);
        float R = 19 * hs;
        Add(H(-1.5f, 0, 2), 18 * hs, H(3, 0, -3), 16 * hs, Part.head, 8, U);
        bool fox = s.animal == Animal.fox;
        if (fox || s.animal == Animal.dog) Add(H(8, 0, -6), 10 * hs, H(fox ? 23 : 19, 0, -7), (fox ? 3.2f : 7) * hs, Part.muzzle, 5, U);
        if (s.animal == Animal.bear) Add(H(8, 0, -6), 9 * hs, H(15, 0, -6), 7 * hs, Part.muzzle, 3, U);

        if (s.animal == Animal.hedgehog) Add(H(8, 0, -5), 9 * hs, H(23, 0, -6), 3.1f * hs, Part.muzzle, 4, U);

        // Ears
        float e = s.ears, back = pose.earBack;
        foreach (float side in new[] { 1f, -1f })
        {
            if (s.animal == Animal.bunny)
            {
                float flop = 0.12f + back * 0.7f;
                V3 mid = H(-3 - 18 * flop, side * 9, 12 + 22 * e), tip = H(-4 - 46 * flop, side * (11 + 6 * flop), 10 + 46 * e * (1 - flop * 0.5f));
                Add(H(-1, side * 7, 11), 6, mid, 7.2f, Part.ear, 5, F, 0, 0.5f, side);
                Add(mid, 7.2f, tip, 3.6f, Part.ear, 3, F, 0.5f, 1, side);
            }
            else if (s.animal == Animal.hedgehog) Add(H(-3, side * 12, 9), 5 * e, H(-5 - 3 * back, side * 14, 15), 4.5f * e, Part.ear, 2, F, side: side);
            else if (s.animal == Animal.bear) Add(H(-2, side * 12, 12), 7 * e, H(-3 - 4 * back, side * 14, 17), 7 * e, Part.ear, 2, F, side: side);
            else if (s.animal == Animal.dog)
            {
                Add(H(-2, side * 13, 12), 6, H(-3 - 6 * back, side * 20, 6), 7.5f * e, Part.ear, 3, F, t1: 0.5f, side: side);
                Add(H(-3 - 6 * back, side * 20, 6), 7.5f * e, H(-2 - 12 * back, side * 21, 6 - 15 * e), 6 * e, Part.ear, 2, F, t0: 0.5f, side: side);
            }
            else
            {   // Two bones, wide in the middle, for a leaf shape instead of a spike.
                float tall = (24 - 6 * back) * e * (1 - pose.tuck * 0.55f);
                V3 mid = H(-2.5f - 4 * back, side * (11 + 2 * back), 9 + tall * 0.5f), tip = H(-4 - 11 * back, side * (13 + 6 * back), 9 + tall);
                Add(H(-2, side * 9, 7), 10.5f, mid, 6.9f, Part.ear, 6, F, 0, 0.5f, side);
                Add(mid, 6.9f, tip, 1.5f + pose.tuck * 3, Part.ear, 5, F, 0.5f, 1, side);
            }
        }

        Leg(pose.chest + new V3(0, 6, -3), pose.fl, true); Leg(pose.chest + new V3(0, -6, -3), pose.fr, true);
        Leg(pose.hip + new V3(-1, 7, -3), pose.hl, false); Leg(pose.hip + new V3(-1, -7, -3), pose.hr, false);

        // Tail
        var tp = pose.hip + pose.tailBase; float el = pose.tailUp, sd = pose.tailSide;
        var tail = new List<V2> { Flat(pose.hip), Flat(tp) };
        if (s.animal == Animal.bunny || s.animal == Animal.bear || s.animal == Animal.hedgehog)
        {
            var n = pose.hip + new V3(-hr * 0.95f, 0, 4);
            float r = s.animal == Animal.hedgehog ? 4 * s.tail : 7 * s.tail;
            Add(n, r, n + new V3(-1, 0, 1), r, s.animal == Animal.bunny ? Part.white : Part.tail, 1);
        }
        else
        {
            const int n = 18; float seg = 60 * s.tail * (1 - pose.tuck * 0.55f) / n;
            float Rad(float t) => 5.2f - 2.2f * t + (s.fluff - 1) * 4.2f * sin(PI * min(1, 0.12f + t * 0.86f)) + (t == 0 ? 0.8f : 0);
            for (int i = 0; i < n; i++)
            {
                var q = tp + new V3(-cos(el) * cos(sd), cos(el) * sin(sd), sin(el)) * seg;
                if (!rolling) q.z = max(q.z, 4.5f);
                float t0 = (float)i / n, t1 = (float)(i + 1) / n;
                Add(tp, Rad(t0), q, Rad(t1), Part.tail, i == 0 ? 7 : 1.5f, new V3(-1, 0, 0), t0, t1);
                tp = q; tail.Add(Flat(q));
                // Curls more towards the tip, with a slow wave running down it.
                float w = (float)i / (n - 1), share = 7f / n * (0.55f + 0.9f * w);
                el += pose.tailCurl * 1.16f * share; sd += (pose.tailSideCurl + pose.tailWave * sin(time * 3.2f - w * 3.4f)) * share;
            }
        }

        // Accessories
        if (s.accessory == Accessory.collar || s.accessory == Accessory.bow)
        {
            V3 n = V3.Mix(pose.chest, pose.head, 0.42f), f = (pose.head - pose.chest).Unit, fw = (new V3(f.z, 0, -f.x) + new V3(0.001f, 0, 0)).Unit;
            float r = 12.6f * max(s.chub, hs); var prev = n + fw * (r * 0.9f);
            for (int i = 1; i <= 10; i++) { float a = i / 10f * 2 * PI; var q = n + (fw * (cos(a) * 0.9f) + new V3(0, 1, 0) * sin(a)) * r; Add(prev, 2.6f, q, 2.6f, Part.acc, 0); prev = q; }
            var c = n + fw * (r + 2.5f) - f;
            if (s.accessory == Accessory.collar) Add(c - f * 2.5f, 4, c - f * 3, 4, Part.white, 0);
            else
            {
                foreach (float y in new[] { 1f, -1f }) Add(c + new V3(0, y, 0), 1.6f, c + new V3(0, y * 8.5f, 0) + f * 0.5f, 5, Part.acc, 0);
                Add(c + fw * 2, 2.6f, c + fw * 2, 2.5f, Part.white, 0);
            }
        }
        else if (s.accessory == Accessory.santa)
        {
            float tilt = sin(time * 2) * 2; var prev = H(1, 12.5f, 14.5f);
            for (int i = 1; i <= 10; i++) { float a = i / 10f * 2 * PI; var q = H(1 + 10 * -sin(a), 12.5f * cos(a), 14.5f); Add(prev, 3.6f, q, 3.6f, Part.white, 0); prev = q; }
            Add(H(0, 0, 17), 11.5f, H(-5, 4, 33), 5.5f, Part.acc, 0);
            Add(H(-5, 4, 33), 5.5f, H(-12, 14 + tilt, 34), 2.6f, Part.acc, 1);
            Add(H(-13, 18 + tilt, 30), 4.8f, H(-13, 18 + tilt, 30.1f), 4.8f, Part.white, 0);
        }

        // Face frame, colours and switches for the shader
        var hc = Proj(World(H(1.2f, 0, 0))); var fur = Style.Vec(s.fur); float lum = fur.x * 0.3f + fur.y * 0.59f + fur.z * 0.11f;
        float Line(float x) => lum < 0.25f ? x + (1 - x) * 0.26f : x * 0.72f;
        o.u.headC = new V4(hc, R); o.u.headF = new V4(ViewDir(F), 0); o.u.headL = new V4(ViewDir(L), 0); o.u.headU = new V4(ViewDir(U), 0);
        o.u.fur = fur; o.u.fur2 = Style.Vec(s.fur2); o.u.eye = Style.Vec(s.eye); o.u.pupil = Style.Vec(s.pupil);
        o.u.outline = Style.Vec(s.outline); o.u.inner = Style.Vec(s.inner); o.u.acc = Style.Vec(s.accessoryColor);
        o.u.line = new V4(Line(fur.x), Line(fur.y), Line(fur.z), 1);
        o.u.p1 = new V4((int)s.pattern, 3.4f * s.outlineWidth, (int)eyes, pose.eyeOpen);
        o.u.p2 = new V4(pose.mouth, spinner, s.nose ? 1 : 0, s.eyeSize);
        o.u.p3 = new V4(0.17f * shadow, s.pupilSize, (int)s.animal, 0);
        o.u.view.z = o.prims.Count; o.u.view.w = time;
        o.head = new V2(hc.x, hc.y); o.earTop = new V2(hc.x, max(Flat(H(-4, 13, 38)).y, Flat(H(-4, -13, 38)).y));
        o.paw = Flat(V3.Mix(pose.fl, pose.fr, clamp01((pose.fr.x - pose.fl.x) / 12 + 0.5f)) + new V3(5, 0, -4));
        o.bones.Add(tail.ToArray());
        o.bones.Add(new[] { Flat(pose.hip), Flat(V3.Mix(pose.hip, pose.chest, 0.5f)), Flat(pose.chest), Flat(neckEnd), Flat(pose.head) });
        o.bones.Add(new[] { Flat(pose.head), Flat(H(-2, 9, 14)), Flat(H(-4, 13, 36)) }); o.bones.Add(new[] { Flat(pose.head), Flat(H(-2, -9, 14)), Flat(H(-4, -13, 36)) });
        return o;
    }
}

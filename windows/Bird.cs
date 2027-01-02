using System;
using static M;

/// The bird. It stands on two legs, has wings and a beak, and so it has its own body and its own version of every move. The same as Bird.swift on the Mac.
sealed partial class Animator
{
    public bool bird;       // set by whoever draws it, from the style

    /// Parrots copy what they hear: every third call is one of the other pets. null = its own voice.
    public Animal? echo; int calls;
    static readonly Animal[] Heard = { Animal.cat, Animal.dog, Animal.fox, Animal.bunny, Animal.bear };
    void Listen() { calls++; echo = bird && calls % 3 == 0 ? Heard[(calls / 3 - 1) % Heard.Length] : (Animal?)null; }

    void perch(ref Pose p) {
        float b = sin(time * 2.1f);
        p.hip = new V3(-7, 0, 18); p.chest = new V3(1, 0, 32 + b * 0.4f); p.head = new V3(6, 0, 55 + b * 0.7f); p.hipR = 16 + b * 0.2f; p.chestR = 15.2f;
        p.fl = new V3(6, 6.5f, 3); p.fr = new V3(6, -6.5f, 3); p.tailBase = new V3(-10, 0, -2); p.tailUp = -0.24f; p.headPitch = 0.26f;
    }
    void ball(ref Pose p) {     // fluffed up, head between the shoulders
        float b = sin(time * 1.6f);
        p.hip = new V3(-6, 0, 16); p.chest = new V3(1, 0, 21 + b * 0.5f); p.head = new V3(8, 0, 38 + b * 0.9f); p.hipR = 17 + b * 0.5f; p.chestR = 17 + b * 0.4f;
        p.fl = new V3(7, 6, 3); p.fr = new V3(7, -6, 3); p.tailBase = new V3(-11, 0, -3); p.tailUp = -0.16f; p.headPitch = -0.12f; p.headRoll = 0.16f; p.earBack = 0;
    }
    void fly(ref Pose p, float beat) {
        p.hip = new V3(-13, 0, 26); p.chest = new V3(6, 0, 32); p.head = new V3(20, 0, 48); p.hipR = 12.5f; p.chestR = 13.5f; p.headPitch = 0.08f;
        p.fl = new V3(-9, 5, 14); p.fr = new V3(-9, -5, 14); p.tailUp = 0.02f - cos(beat) * 0.12f; p.earBack = 0.6f;
        p.wing = 1; p.flap = sin(beat); p.lift = 17 - cos(beat + 0.5f) * 3.5f; p.squash = -cos(beat) * 0.03f;
    }
    void onItsBack(ref Pose p, float kick) {
        p.rollX = PI * 0.92f; p.lift = 2; p.hip = new V3(-13, 0, 31); p.chest = new V3(6, 0, 32); p.head = new V3(26, 0, 36); p.headPitch = -0.7f; p.headYaw = 0.35f * viewSide;
        p.fl = new V3(1 + kick, 7, 3); p.fr = new V3(-3 - kick, -7, 3); p.tailUp = 0.02f; p.wing = 0.75f; p.flap = 0.12f;
    }
    /// Beak down on whatever is at (x, y) on the ground.
    static void peck(ref Pose p, float x, float y = 0, float z = 4) {
        p.chest = new V3(x - 22, y * 0.3f, 27); p.hip = new V3(x - 38, 0, 28); p.head = new V3(x - 13, y * 0.8f, z + 23); p.headPitch = -0.62f; p.tailUp = 0.12f; p.tailBase = new V3(-10, 0, 2);
    }

    void birdMove(ref Pose p) {
        p.hip = new V3(-8, 0, 24); p.chest = new V3(2, 0, 36); p.head = new V3(9, 0, 58); p.hipR = 14.5f; p.chestR = 15; p.headPitch = 0.28f;
        p.fl = new V3(3, 6.5f, 3); p.fr = new V3(3, -6.5f, 3); p.tailBase = new V3(-9, 0, -1); p.tailUp = -0.34f; p.tailCurl = 0; p.tailWave = 0;
        float w = phase * 2 * PI, breathe = sin(time * 2.4f);
        // Every few seconds the head tips to one side, the way parrots look at things.
        float look = smooth(sin(time * 0.83f) * 4 - 2.2f) - smooth(-sin(time * 0.83f + 0.9f) * 4 - 2.4f);
        switch (act) {
        case Act.idle:
            p.head.z += breathe * 0.7f; p.chest.z += breathe * 0.4f; p.headRoll = look * 0.34f; p.head.y = -look * 2; p.tailUp += sin(time * 3.4f) * 0.05f; p.tailSide = sin(time * 1.1f) * 0.1f;
        break; case Act.walk:   // a waddle: the body rocks over the standing foot, the head nods at every step
            p.fl += foot(phase, 9, 7); p.fr += foot(phase + 0.5f, 9, 7);
            p.rollX = -sin(w + 0.6f) * 0.075f; p.hip.z += abs(cos(w)) * 1.8f - 1; p.chest.z += abs(cos(w)) * 1.8f - 1;
            p.head.x += 2 + sin(w * 2 + 0.4f) * 3.2f; p.head.z += cos(w * 2) * 1.4f; p.tailSide = sin(w) * 0.26f; p.tailUp = -0.28f + sin(w * 2) * 0.06f; p.squash = sin(w * 2 + 0.5f) * 0.02f;
        break; case Act.run: fly(ref p, w * 2);
        break; case Act.sit: perch(ref p); p.headRoll = look * 0.4f; p.head.y = -look * 2.5f;
            float u = t % 11;
            if (u > 2.2f && u < 7.8f) {     // a fry, held in one foot and nibbled from the top
                float k = (u - 2.2f) / 5.6f, bite = sin(t * 13);
                p.snack = 1 - 0.72f * k; p.fl = new V3(26, 3, 18 + 15 * k); p.head = new V3(12, 1, 54 + bite * 0.7f); p.chest.x += 3; p.headPitch = -0.16f + bite * 0.07f; p.headRoll = -0.1f; p.mouth = 0.22f + 0.2f * bite; p.hip.y = -1.5f; p.chest.y = -1;
            }
        break; case Act.loading:    // "hm?" one way, "hm?" the other
            perch(ref p); float tip = sin(time * 2.6f); tip = clamp(tip * 1.8f, -1, 1); p.headRoll = tip * 0.46f; p.head.y = -tip * 3.5f; p.head.z += 1.5f - abs(tip) * 1.5f;
        break; case Act.sleep: if (t < 0.45f) perch(ref p); else ball(ref p);
        break; case Act.wake:       // shakes its feathers into place
            if (t < 0.12f) ball(ref p); else if (t < 0.65f) { perch(ref p); p.headRoll = sin(time * 40) * 0.42f; p.hipR = 17.5f; p.chestR = 17; p.wing = 0.24f; p.flap = 0.2f + sin(time * 40) * 0.5f; p.tailSide = sin(time * 40 + 1) * 0.35f; }
        break; case Act.stretch:    // both wings right up, then a bow
            if (t < 1.1f) { p.hip = new V3(-12, 0, 28); p.chest = new V3(6, 0, 31); p.head = new V3(18, 0, 46); p.headPitch = 0.05f; p.tailUp = 0.05f; p.wing = 1; p.flap = 1.05f + sin(time * 9) * 0.05f; }
        break; case Act.drag:       // holds on with its beak and is pulled along
            peck(ref p, 33); p.fl += foot(phase, 8, 6); p.fr += foot(phase + 0.5f, 8, 6); p.fl.x -= 5; p.fr.x -= 5; p.head.y = sin(w) * 1.5f; p.headRoll = sin(w) * 0.12f; p.hip.y = -sin(w) * 1.5f;
            p.wing = 0.5f; p.flap = 0.35f + sin(w * 2) * 0.5f;
        break; case Act.roll:
            p.hip = new V3(-4, 0, 21); p.chest = new V3(5, 0, 23); p.head = new V3(8, 0, 28); p.hipR = 18; p.chestR = 17.5f; p.fl = new V3(10, 5, 10); p.fr = new V3(10, -5, 10);
            p.headPitch = -0.7f; p.tuck = 1; p.tailBase = new V3(-12, 0, -4); p.tailUp = -1.15f; p.rollY = rollAngle;
        break; case Act.fall:
            if (t < 0.8f) { fly(ref p, time * 34); p.lift = 10; } else if (t < 2.15f) onItsBack(ref p, sin(time * 9) * 2.5f); else ball(ref p);
        break; case Act.leftPaw:    // a peck
            if (t < 0.07f) { p.squash = 0.07f; p.head = new V3(3, 0, 62); p.headPitch = 0.3f; p.chest = new V3(0, 0, 38); }
            else if (t < 0.3f) { peck(ref p, 33); p.squash = -0.05f; }
        break; case Act.rightPaw:   // reaches out with one foot, wings out for balance
            p.wing = 0.4f; p.flap = 0.3f;
            if (t < 0.07f) { p.squash = 0.06f; p.fr = new V3(18, -7, 26); p.chest.x -= 2; p.head.x -= 2; }
            else if (t < 0.3f) { p.hip = new V3(1, 0, 22); p.chest = new V3(13, 0, 32); p.head = new V3(22, 0, 52); p.headPitch = -0.15f; p.fl.x = 8; p.fr = new V3(31, -3, 4); p.squash = -0.05f; p.tailUp = -0.1f; }
            else { p.wing = 0; p.flap = 0; }
        break; case Act.bothPaws:   // jumps on it
            if (t < 0.07f) { p.squash = 0.09f; p.lift = 15; p.fl = new V3(16, 6, 12); p.fr = new V3(16, -6, 12); p.wing = 1; p.flap = 1; p.head.z += 3; }
            else if (t < 0.3f) { p.hip = new V3(6, 0, 20); p.chest = new V3(15, 0, 32); p.head = new V3(22, 0, 53); p.fl = new V3(29, 6, 3); p.fr = new V3(29, -6, 3); p.wing = 0.9f; p.flap = -0.45f; p.squash = -0.12f; p.tailUp = 0; }
        break; case Act.meow: {
            float k = smooth(t / 0.12f) * (1 - smooth((t - 0.8f) / 0.25f));
            p.squash = 0.07f * k; p.headPitch = 0.2f + 0.2f * k; p.head += new V3(3 * k, 0, 4 * k); p.mouth = k * (0.82f + 0.18f * sin(time * 26)); p.earBack = -0.15f * k; p.tailUp += 0.2f * k; p.wing = 0.85f * k; p.flap = (0.55f + 0.3f * sin(time * 24)) * k;
        } break; case Act.purr: {   // a little dance
            float b = abs(sin(time * 7)); p.fl += new V3(0, 0, max(0, sin(time * 7)) * 6); p.fr += new V3(0, 0, max(0, -sin(time * 7)) * 6);
            p.head.z += b * 5 - 3; p.chest.z += b * 2; p.rollX = sin(time * 7) * 0.08f; p.headRoll = -sin(time * 7) * 0.2f; p.wing = 0.38f; p.flap = 0.2f + 0.35f * sin(time * 28); p.tailSide = sin(time * 14) * 0.2f;
        } break; case Act.play: birdPlay(ref p); break;
        }
    }

    void birdPlay(ref Pose p) {
        var at = toy.At(t).p; float x = at.x, y = at.y, z = at.z;
        switch (toy) {
        case Plaything.mouse: {
            float u = t % 5.6f;
            if (u < 2.8f) {         // ducks and follows it with its eyes
                float eager = u > 1.7f ? 1 : 0.3f;
                p.hip = new V3(-10, sin(t * 15) * 2 * eager, 25); p.chest = new V3(3, 0, 28); p.head = new V3(14, y * 0.25f, 44); p.headPitch = -0.12f; p.headYaw = y * 0.034f; p.headRoll = y * 0.012f; p.tailSide = sin(t * 15) * 0.25f * eager; p.tailUp = -0.05f;
                p.wing = u > 1.7f ? 0.22f : 0; p.flap = 0.2f + sin(t * 30) * 0.3f;
            }
            else if (u < 3.1f) { float k = (u - 2.8f) / 0.3f; p.lift = 18 * sin(k * PI); p.hip = new V3(4, 0, 24); p.chest = new V3(14, 0, 34); p.head = new V3(23, 0, 54); p.headPitch = -0.2f; p.fl = new V3(30, 5, 12); p.fr = new V3(22, -6, 10); p.wing = 1; p.flap = 1 - 1.6f * k; }
            else if (u < 4.6f) {    // one foot on it, and pecks at it
                float b = sin(t * 12);
                p.hip = new V3(8, 0, 23); p.chest = new V3(18, 0, 31); p.head = new V3(26, 0, 42 + b * 4); p.headPitch = -0.45f + b * 0.14f; p.fl = new V3(42, 4, 8); p.fr = new V3(16, -7, 3); p.tailUp = 0; p.squash = u < 3.25f ? -0.1f : 0; p.wing = 0.35f; p.flap = 0.3f + sin(t * 24) * 0.25f;
            }
            else { p.headRoll = 0.4f; p.head.y = -2; p.headPitch = -0.05f; }        // where did it go?
        } break;
        case Plaything.feather: {
            float c = t / 0.7f, q = frac(c); bool jump = (int)c % 4 == 3;
            p.hip = new V3(-4, 0, 22); p.chest = new V3(5, 0, 35); p.head = new V3(9, y * 0.2f, 57); p.headYaw = y * 0.03f; p.headPitch = 0.12f + (z - 47) * 0.02f; p.headRoll = y * 0.012f;
            if (jump && q < 0.65f) { float k = sin(q / 0.65f * PI); p.lift = 14 * k; p.wing = 1; p.flap = sin(t * 34); p.fl = new V3(6, 6, 6); p.fr = new V3(6, -6, 6); p.head.x += 5 * k; p.mouth = 0.8f * k; }
            else if (q < 0.4f) { float k = sin(q / 0.4f * PI); p.head += new V3(8 * k, y * 0.2f * k, (z - 47) * 0.3f * k); p.mouth = 0.8f * k; }      // snaps at it
        } break;
        case Plaything.fish: {
            float u = t % 6.4f;
            if (u < 2.1f) { float q = frac(u / 0.7f); if (q > 0.86f || q < 0.12f) peck(ref p, 38, 0, 10); else { p.chest.x += 4; p.hip.x += 4; p.head = new V3(16, 0, 50 + (z - 6) * 0.3f); p.headPitch = -0.3f + (z - 6) * 0.025f; p.headRoll = (int)(u / 0.7f) % 2 == 0 ? 0.25f : -0.25f; } p.fl.x += 5; p.fr.x += 5; }
            else if (u < 5.4f) { float k = sin(t * 15) * 4; onItsBack(ref p, k); p.fl = new V3(5 + k, 6, 0); p.fr = new V3(-7 - k, -6, 0); }      // juggles it with its feet
            else { p.head = new V3(14, 0, 52); p.headPitch = -0.25f; }
        } break;
        default: {                  // heads the ball from side to side
            float q = frac(t / 0.75f); bool high = (int)(t / 0.75f) % 5 == 4; p.fl.x += 6; p.fr.x += 6; float side = y * 0.35f;
            if (q > 0.84f || q < 0.1f) { peck(ref p, 36, y, 9); }
            else { p.hip = new V3(-3, 0, 23); p.chest = new V3(8, side * 0.5f, 33); p.head = new V3(17, side, 51); p.headPitch = -0.2f; p.headYaw = y * 0.035f; p.headRoll = -y * 0.014f; if (high) { p.head.z += (z - 8) * 0.15f; p.headPitch += (z - 8) * 0.022f; p.wing = 0.7f; p.flap = 0.4f + 0.5f * sin(t * 30); } }
            p.chest.y = side * 0.5f; p.hip.y = side * 0.3f; p.fl.y += side * 0.4f; p.fr.y += side * 0.4f;
        } break;
        }
    }
}

sealed partial class Rig
{
    V3 beakTip => H(18, 0, -12);

    void BirdHead(float e, float back, bool hat)
    {
        float open = clamp01(pose.mouth);
        // A big hooked upper half, and a small lower one that drops when it calls.
        V3 a = H(12.5f, 0, 1.5f), b = H(19.5f, 0, 0.5f + open * 1.5f), c = H(21.5f, 0, -5.5f + open * 1.5f), d = H(19.5f, 0, -10.5f + open * 2);
        if (open > 0.05f) Add(H(12, 0, -5 - 2 * open), 4.6f * hs, H(18, 0, -5 - 4 * open), 2.4f * hs, Part.tongue, 1, U);
        Add(H(11, 0, -5 - 4.5f * open), (3.2f + 1.4f * open) * hs, H(14.5f + open, 0, -6 - 10 * open), (1.6f + open) * hs, Part.beak, 1, U, 0.75f, 0.85f);
        Add(a, 6.3f * hs, b, 5.2f * hs, Part.beak, 1.5f, U, 0, 0.35f); Add(b, 5.2f * hs, c, 3.4f * hs, Part.beak, 1.5f, U, 0.35f, 0.7f); Add(c, 3.4f * hs, d, 1.2f * hs, Part.beak, 1.5f, U, 0.7f, 1);
        // Three soft feathers at the back of the crown. They lie flat, and stand up when it calls.
        if (hat) return;       // under a hat there is no room for them
        float up = clamp(0.12f - back * 5 + (e - 1) * 0.8f, 0, 1);
        for (int i = -1; i <= 1; i++) Add(H(-4, i * 3, 13), 4.5f, H(-12 - (4 - 2 * up) * e, i * 5.5f, 11 + (3 + 15 * up - Math.Abs(i) * 4 * up) * e), 1.8f, Part.ear, 5, F, 0, 1, i);
    }

    void BirdLeg(V3 root, V3 foot, float side, float slim)
    {
        var ankle = foot + new V3(-1.5f, 0, 3.5f); var knee = V3.Mix(root, ankle, 0.5f) + new V3(1.5f, side * 0.8f, 0);
        Add(root, 7.5f * slim, knee, 5, Part.foreleg, 4, t1: 0.5f); Add(knee, 3.4f, ankle, 2.7f, Part.forelow, 1, t0: 0.5f);
        foreach (float y in new[] { 1f, -1f }) Add(ankle, 2.7f, foot + new V3(6.5f, y * 3.4f, 0), 2.5f, Part.paw, 1);
        Add(ankle, 2.6f, foot + new V3(-5.5f, side * 1.5f, 0), 2.2f, Part.paw, 1);
        o.bones.Add(new[] { Flat(root), Flat(knee), Flat(ankle), Flat(foot + new V3(6.5f, 0, 0)) });
    }

    void BirdBody(Style s, float hr, float cr)
    {
        float slim = min(1, s.chub); var hips = V3.Mix(pose.hip, pose.chest, 0.35f);
        BirdLeg(hips + new V3(1, 6.5f * slim, -5), pose.fl, 1, slim); BirdLeg(hips + new V3(1, -6.5f * slim, -5), pose.fr, -1, slim);
        if (pose.snack > 0.05f) { var hold = pose.fl + new V3(4.5f, -1, 0); Add(hold + new V3(1, 0, -8), 3, hold + new V3(0, 0, -4 + 22 * pose.snack), 3, Part.snack, 0); }

        // Wings: an arm with five feathers. Folded they lie along the side, open they fan out and beat.
        float w = smooth(pose.wing), lag = pose.flap * 1.05f + 0.12f; var axis = (pose.hip - pose.chest).Unit; var back = new V3(axis.z, 0, -axis.x); if (back.z < 0) back = back * -1;
        foreach (float side in new[] { 1f, -1f })
        {
            var shoulder = pose.chest + back * 3 + new V3(0, side * (cr - 4), 0); float ang = pose.flap * 0.85f + 0.15f;
            V3 Out(float r, float a, float x) => new V3(x, side * cos(a) * r, sin(a) * r);
            V3 wristIn = shoulder + axis * 10 + new V3(0, side * 1.8f, 0) - back * 1.5f, wristOut = shoulder + Out(19, ang, 3), wrist = V3.Mix(wristIn, wristOut, w);
            Add(shoulder, 8 - 1.5f * w, wrist, 8 - 3.2f * w, Part.wing, 3, back, 0, 0.3f);
            for (int i = 0; i < 5; i++)
            {
                float k = i / 4f, a = 0.2f + 1.25f * k, reach = 29 - 9 * k;      // 0 is the long one at the wing tip
                var from = V3.Mix(V3.Mix(wrist, shoulder, k * 0.35f), V3.Mix(wrist, shoulder, k * 0.9f), w);
                var folded = shoulder + axis * (33 - 4 * i) + new V3(0, side * (1.5f - (1 - k) * 4.5f), 0) + back * (4.5f - 3.2f * i);
                var open = from + Out(cos(a) * reach, ang * 0.55f + lag * 0.45f, -sin(a) * reach);
                Add(from, 7 - 1.8f * w, V3.Mix(folded, open, w), 2.8f + 0.9f * w, Part.wing, 1.5f, back, 0.3f, 1, 1 + i);
            }
            o.bones.Add(new[] { Flat(shoulder), Flat(wrist), Flat(V3.Mix(shoulder + axis * 32, wrist + Out(28, ang, -5), w)) });
        }
    }

    /// Long narrow feathers that spread a little when the wings open.
    void BirdTail(Style s, System.Collections.Generic.List<V2> bones)
    {
        var b = pose.hip + pose.tailBase; float len = 40 * s.tail * (1 - pose.tuck * 0.6f), fan = 0.07f + 0.13f * smooth(pose.wing) + 0.11f * (s.fluff - 1), full = 1.2f * (s.fluff - 1);
        for (int i = 4; i >= 0; i--)
        {
            int n = (i + 1) / 2; float y = i == 0 ? 0 : i % 2 == 1 ? 1 : -1, sd = pose.tailSide + y * n * fan, el = pose.tailUp - n * 0.03f, r = len * (1 - 0.17f * n);
            var tip = b + new V3(-cos(el) * cos(sd), cos(el) * sin(sd), sin(el)) * r + new V3(0, y * n * 1.5f, 0); if (!rolling) tip.z = max(tip.z, 3.5f);
            var mid = V3.Mix(b, tip, 0.55f);
            Add(b, 6, mid, 4.6f + full, Part.tail, i == 0 ? 6 : 2, new V3(0.3f, 0, 1), 0, 0.55f, 1 + n); Add(mid, 4.6f + full, tip, 2.4f + full * 0.7f, Part.tail, 1.5f, new V3(0.3f, 0, 1), 0.55f, 1, 1 + n);
            if (i == 0) { bones.Add(Flat(mid)); bones.Add(Flat(tip)); }
        }
    }
}

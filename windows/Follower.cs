using System;
using System.Collections.Generic;
using System.Linq;
using static M;

struct P2 { public double x, y; public P2(double x, double y) { this.x = x; this.y = y; } }

/// One frame of mouse state. The live app reads it from Windows; the self-test feeds a script. y points up.
struct MouseSample
{
    public P2 p;
    public bool left, right, other;                     // currently held
    public int leftClicks, rightClicks, otherClicks;    // new presses since last frame
    public double scroll;
    public float? volume;                               // set when the volume just changed
    public bool busy, small, typed;
}

/// Decides what the cat does and where it stands. Position is the cat's feet.
sealed class Follower
{
    public const float Reach = 47;      // how far in front of the cat the pointer is
    const float Stick = 75;             // and how far in front of its hind legs
    public const float Home = -2.53f;   // at rest it looks to the left and half towards the viewer
    public readonly Animator anim = new Animator();
    public P2 pos = new P2(400, 400);
    public double size = 1;             // points per rig unit
    public bool allowSleep = true;
    public Plaything toy = Plaything.none;      // what it plays with when nothing happens
    public double calm; double playFrom = 12, playFor = 15;   // calm: no mouse and no keyboard
    public double shrink = 1, idle, gap;
    public Act? cue;                    // set for the one frame where a move with a sound begins, and for a tap when it hits the ground
    Act? raised; P2 hit;                // a paw that is up and has not come down yet, and where the last one did
    P2 stood; double stoodAt, still;    // where the pointer was a moment ago, and for how long it has not moved at all
    P2? last, downAt; P2 late;          // late: how far the feet still have to go, after turning about or when the pointer leapt
    double velocity, scrollIdle = 9, dirX, runX, runStart, clock, cooldown, nextStretch = 14;
    float wanted = -2.3f; bool dragging, settling, about; double rest, pace, vx, vy, back, stroll, hurry;    // the pointer's speed on the ground, how far it came back, how far it has gone since it last stood still, how fast the feet make up for what they are late
    readonly List<(double at, double speed)> reversals = new List<(double, double)>();

    public void step(double dt, MouseSample m)
    {
        clock += dt; cooldown -= dt; cue = null;
        var from = last ?? m.p; last = m.p;
        double dx = m.p.x - from.x, moved = hypot(dx, m.p.y - from.y), wasIdle = idle;
        // A pointer that creeps along, a pixel now and then, is on the move as well.
        still = moved > 0 ? 0 : still + dt;
        if (clock - stoodAt > 0.4) { stood = from; stoodAt = clock; }
        if (moved > 0.5 || hypot(m.p.x - stood.x, m.p.y - stood.y) > 1.5 || m.leftClicks + m.rightClicks + m.otherClicks > 0 || m.scroll != 0) { idle = 0; stood = m.p; stoodAt = clock; } else idle += dt;
        if (idle < wasIdle) nextStretch = random(12, 17);
        if (idle == 0 || m.typed) { if (calm > 0) { playFrom = random(11, 14); playFor = random(14, 20); } calm = 0; } else calm += dt;
        shrink += ((m.small ? 0.62 : 1) - shrink) * (1 - Math.Exp(-12 * dt));
        double k = size * shrink; var act = anim.act;

        // Shake: several quick left-right reversals. Speed tells petting from shaking.
        if (dx != 0)
        {
            if (dx * dirX < 0)
            {
                if (Math.Abs(runX) > 14 && clock - runStart < 0.6) reversals.Add((clock, Math.Abs(runX) / Math.Max(0.01, clock - runStart)));
                runX = 0; runStart = clock;
            }
            if (runX == 0) runStart = clock - dt;
            runX += dx; dirX = dx;
        }
        reversals.RemoveAll(r => clock - r.at > 1.3);
        Act? shake = null;
        if (reversals.Count >= 5 && cooldown <= 0 && !m.left) { shake = reversals.Average(r => r.speed) > 1100 ? Act.fall : Act.purr; reversals.Clear(); cooldown = shake == Act.fall ? 4.2 : 3.2; }

        // The pointer pulls the cat along like a stick that ends at its hind legs, so a small move turns it only a little. If the pointer comes back
        // towards the cat, it turns about, through the front so that its face stays in view, and then steps after it.
        bool busy = act == Act.fall || act == Act.purr, locked = busy && !anim.finished, press = m.left || m.right || m.other || m.leftClicks + m.rightClicks + m.otherClicks > 0;
        double my = m.p.y - from.y, low = Rig.ProjectGround(0, 1).y, gy = my / low, way = hypot(dx, gy) / k, ex = m.p.x - pos.x, ey = m.p.y - pos.y;     // g and way: on the ground, where depth looks shorter
        double ease = 1 - Math.Exp(-20 * dt); vx += (dx / dt / k - vx) * ease; vy += (gy / dt / k - vy) * ease;
        rest = idle == 0 || locked || anim.tapping && !anim.finished ? 0 : rest + dt; stroll = idle > 0.3 ? 0 : stroll + moved / k;
        bool drowsy = (act == Act.sleep || act == Act.wake) && stroll < 60;       // a nudge wakes it up, but does not turn it round
        if (moved > 0 && settling && !locked) { settling = false; wanted = anim.heading; }
        float off = Round(wanted, (float)Math.Atan2(vy, vx)); bool turning = back > 14;
        if (locked || drowsy || still > 0.1) back = 0;
        else if (turning ? abs(off) > (hypot(vx, vy * low) > 115 ? 0.17f : PI / 2) : abs(off) > 2.04f) back += way;
        else back = 0;
        if (locked || drowsy) { }
        else if (busy && hypot(ex, ey) > Reach * k * 1.4) wanted = (float)Math.Atan2(ey / low, ex);      // the pointer went on without it
        else if (back > 14) wanted = wrapAngle(wanted + clamp(off, -0.1f * (float)way, 0.1f * (float)way));
        else if (moved > 0) wanted = (float)Math.Atan2(sin(wanted) * Stick * k + gy, cos(wanted) * Stick * k + dx);
        else if (rest > 0.6 && !m.left)
        {
            // Whichever way it came, it walks round to the right of the pointer and looks at it from there. If it nearly does already, it stays as it is.
            float side = wrapAngle(wanted - Home);
            if (abs(side) > 0.45f) { wanted = Home + (side > 0 ? 0.175f : -0.175f); settling = true; }
        }
        // A click is answered from where it stands, also with its back turned: it does not walk on round first.
        if (m.leftClicks + m.rightClicks + m.otherClicks > 0) { settling = false; wanted = anim.heading; back = 0; }
        float turn = settling ? wrapAngle(wanted - anim.heading) : Round(anim.heading, wanted), now = 0, look = 0;
        if (!locked || act == Act.fall && anim.t > 0.3f)
        {
            float maxTurn = (float)dt * (settling ? 2.4f : 26);
            now = clamp(turn * (float)(1 - Math.Exp(-30 * dt)), -maxTurn, maxTurn); anim.heading = wrapAngle(anim.heading + now);
        }
        anim.turnRate += (now / (float)dt - anim.turnRate) * (float)ease;
        // Its head leads: it looks to where the pointer is going.
        if (!locked && !drowsy) look = clamp(wrapAngle((float)Math.Atan2(sin(anim.heading) * 750 + vy, cos(anim.heading) * 750 + vx) - anim.heading), -0.66f, 0.66f);
        anim.look += (look - anim.look) * (float)ease;

        // Its paws stay just behind the pointer. What a turn about or a leap of the pointer leaves to make up, the feet walk off in their own time.
        var was = pos; var paw = Paw(anim.heading, k); ex -= paw.x; ey -= paw.y - 1; double err = hypot(ex, ey);
        bool leap = locked || moved > 170 * k; about = !locked && !press && (back > 14 || about && abs(turn) > 0.3f);
        if (leap || about) late = new P2(ex, ey); else if (press) late = new P2(0, 0);
        double left = hypot(late.x, late.y); if (leap || left < 1 || hurry == 0) hurry = Math.Max(250 * k, err * 4);
        double soon = 1 - Math.Exp(-45 * dt), later = Math.Min(1 - Math.Exp(-20 * dt), hurry * dt / Math.Max(left, 1));
        if (locked) later = (1 - Math.Exp(-11 * dt)) * Math.Max(0, 1 - 90 / Math.Max(err, 1));       // busy spinning or purring: it stays put, but glides along if the pointer leaves
        pos.x += (ex - late.x) * soon + late.x * later; pos.y += (ey - late.y) * soon + late.y * later; late.x *= 1 - later; late.y *= 1 - later;
        gap = hypot(m.p.x - pos.x, m.p.y - pos.y);
        if (about && gap > 90 * k) { double f = 1 - 90 * k / gap; pos.x += (m.p.x - pos.x) * f; pos.y += (m.p.y - pos.y) * f; gap = 90 * k; }
        pace += (Math.Max(moved, hypot(pos.x - was.x, pos.y - was.y)) / dt / k - pace) * ease;
        double unit = pace;             // rig units per second
        double push = (unit - velocity) * (1 - Math.Exp(-9 * dt)); velocity += push;
        anim.push = clamp((float)(push / dt) / 2200, -1, 1);

        // Pick the move, most urgent first.
        anim.held = m.left || m.right || m.other;
        if (m.leftClicks > 0) downAt = m.p;
        if (!m.left) { downAt = null; dragging = false; } else if (downAt is P2 d && hypot(m.p.x - d.x, m.p.y - d.y) > 6) dragging = true;
        scrollIdle = m.scroll != 0 ? 0 : scrollIdle + dt;
        bool moving = unit > 26 || err > 9 * k;
        void Hit(Act a) { anim.play(a, true); cue = a; }
        void Tap(Act a) { cue = raised; raised = a; anim.play(a, true); }
        if (shake is Act s)
        {
            wanted = s == Act.fall ? Home + 0.175f : anim.heading; settling = true;      // it comes round while it spins, and always falls with its head to the left
            Hit(s);
        }
        else if (m.leftClicks > 0) Tap(Act.leftPaw);
        else if (m.rightClicks > 0) Tap(Act.rightPaw);
        else if (m.otherClicks > 0) Tap(Act.bothPaws);
        else if (dragging) anim.play(Act.drag);
        else if (m.volume is float v)
        {
            anim.loudness = v; bool again = act == Act.meow; Hit(Act.meow);
            if (again) anim.step(0.13f);        // already talking: skip the pop-in
        }
        else if (act.Duration() != null && !anim.finished && !(moving && (act == Act.stretch || act == Act.wake) && (stroll > 60 || anim.t > 0.9f) || moving && anim.tapping && anim.t > 0.2f)) { }      // a paw on its way back does not hold it up when the pointer moves on
        else if (scrollIdle < 0.32 && (Math.Abs(m.scroll) > 0 || act == Act.roll)) { if (act != Act.roll) cue = Act.roll; anim.play(Act.roll); }
        else if (moving)
        {
            if (act == Act.sleep && anim.t > 3 && stroll < 60) anim.play(Act.wake);
            else anim.play(unit > (act == Act.run ? 190 : 260) ? Act.run : Act.walk);
        }
        else if (m.busy) anim.play(Act.loading);
        else if (act == Act.sleep && idle < 0.1) anim.play(Act.wake);
        else if (idle > (toy == Plaything.none ? 40 : 80) && allowSleep) anim.play(Act.sleep);
        else if (toy != Plaything.none && calm > playFrom)
        {
            anim.toys = toy;
            if (calm < playFrom + playFor) anim.play(Act.play); else { playFrom = calm + random(8, 14); playFor = random(14, 20); anim.play(Act.sit); }
        }
        else if (idle > 6) { if (idle > nextStretch) { nextStretch = idle + random(14, 24); anim.play(Act.stretch, true); } else anim.play(Act.sit); }
        else anim.play(Act.idle);

        anim.gait = anim.act == Act.run ? (float)Math.Min(3.4, Math.Max(2, unit / 120)) : (float)Math.Min(2.6, Math.Max(1.1, unit / 80));
        anim.stride = min(1, max(0.4f, (float)unit / (90 * anim.gait)));
        if (m.scroll != 0) anim.rollSpeed = clamp((float)Math.Abs(m.scroll) * 1.1f + 4, 4, 16) * (m.scroll > 0 ? -1 : 1);
        anim.step((float)dt);
        if (raised is Act r && (anim.act != r || anim.t >= Animator.Contact)) { cue = cue ?? r; raised = null; if (anim.act == r) hit = m.p; }
        anim.landedAt = new V2((float)((hit.x - pos.x) / k), (float)((hit.y - pos.y) / k));
    }
    public void jump(P2 p) { pos = p; last = p; late = new P2(0, 0); }
    /// How far to turn from one heading to another: the short way, but if that shows its back, the way through the front.
    static float Round(float from, float to) { float t = wrapAngle(to - from); return abs(t) > 2 && sin(to) < 0.4f && sin(from + t / 2) > 0.1f ? t - (t > 0 ? 2 : -2) * PI : t; }
    /// From the cat's feet to where its paw lands.
    public static P2 Paw(float heading, double k) { var g = Rig.ProjectGround(cos(heading) * Reach, sin(heading) * Reach); return new P2(g.x * k, g.y * k); }
}

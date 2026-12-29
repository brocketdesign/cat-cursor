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
    public const float Reach = 44f;          // normal follow stand-off, a little farther than the old 33 so the body clears the pointer
    const double WatchGap = 86, LeaveBy = 22; // sideways watching distance; the pointer may fidget this many cat-scaled units before we follow again
    const double SidePad = 112, BottomPad = 30, TopPad = 208; // conservative visible bounds in rig units, including the largest ears/head and the turn-back steps
    const double TurnStep = 14; // sideways turning is a small walking arc, not a pivot in place
    public readonly Animator anim = new Animator();
    public P2 pos = new P2(400, 400);
    public double size = 1;             // points per rig unit
    public bool allowSleep = true;
    public bool makeRoom = true;        // step aside when the resting cat covers the pointer
    public Style style;                 // current look, used to see whether the resting cat covers the pointer
    public double workL = double.NegativeInfinity, workR = double.PositiveInfinity, workB = double.NegativeInfinity, workT = double.PositiveInfinity;
    public Plaything toy = Plaything.none;      // what it plays with when nothing happens
    public double calm; double playFrom = 12, playFor = 15;   // calm: no mouse and no keyboard
    public double shrink = 1, idle, gap;
    public bool Yielding => yielding;
    public Act? cue;                    // set for the one frame where a move with a sound begins
    P2? last, trail, downAt;            // trail: dragged behind the pointer like a leash, so the cat faces where it is going
    bool yielding; P2 yieldFrom, watchAt, routeFrom, routeCtrl; double yieldAge, routeDur; int watchSide;
    double overlapAt = -1, overlapK; P2 overlapPoint; bool overlapHit;
    double velocity, scrollIdle = 9, dirX, runX, runStart, clock, cooldown, nextStretch = 14;
    float wanted = -2.3f; bool dragging;
    readonly List<(double at, double speed)> reversals = new List<(double, double)>();

    // Bow the walk gently away from the pointer, so it reads as a little sidestep rather than a slide.
    static P2 Bend(P2 a, P2 b, P2 pointer, double k)
    {
        double dx = b.x - a.x, dy = b.y - a.y, d = hypot(dx, dy);
        if (d < 4 * k) return new P2((a.x + b.x) / 2, (a.y + b.y) / 2);
        double nx = -dy / d, ny = dx / d, mx = (a.x + b.x) / 2 - pointer.x, my = (a.y + b.y) / 2 - pointer.y;
        if (nx * mx + ny * my < 0) { nx = -nx; ny = -ny; }
        double bow = Math.Min(22 * k, d * 0.28);
        return new P2((a.x + b.x) / 2 + nx * bow, (a.y + b.y) / 2 + ny * bow);
    }

    // While giving way, take the shorter way round. Ordinary chasing still turns through the front.
    public static float TurnTo(float heading, float wanted, bool givingWay)
    {
        float turn = wrapAngle(wanted - heading);
        if (!givingWay && abs(turn) > 2.2f && sin(wanted) < 0.4f && sin(heading + turn / 2) > 0.1f) turn -= turn > 0 ? 2 * PI : -2 * PI;
        return turn;
    }

    // A little to one side, with a glance back at the pointer. Prefer the side the cat is already on.
    bool WatchSpot(P2 p, double k, out P2 spot)
    {
        double gap = WatchGap * k, pad = SidePad * k; int preferred = pos.x >= p.x ? 1 : -1;
        bool Fits(int side) => p.x + side * gap >= workL + pad && p.x + side * gap <= workR - pad;
        int side = preferred;
        if (!Fits(side))
        {
            if (Fits(-side)) side = -side;
            else { spot = new P2(); return false; }
        }
        watchSide = side;
        double y = p.y + 22 * k, lo = workB + BottomPad * k, hi = workT - TopPad * k;
        if (lo <= hi) y = Math.Max(lo, Math.Min(hi, y)); else y = (workB + workT) / 2;
        spot = new P2(p.x + side * gap, y);
        return true;
    }

    // Is the pointer inside the cat's visible silhouette? Test the projected rig capsules (or the sticker rectangle).
    bool CoversPointer(P2 pointer, double k)
    {
        if (overlapAt >= 0 && clock - overlapAt < 0.05 && overlapK == k && overlapPoint.x == pointer.x && overlapPoint.y == pointer.y) return overlapHit;
        var s = style ?? Style.Builtins[0]; double qx = Rig.OriginX + (pointer.x - pos.x) / k, qy = Rig.OriginY + (pointer.y - pos.y) / k;
        overlapAt = clock; overlapK = k; overlapPoint = pointer;
        if (s.animal == Animal.picture) return overlapHit = qx >= 81 && qx <= 159 && qy >= 40 && qy <= 160;
        var rig = Rig.Build(anim.pose, s, anim.heading + anim.spin, anim.eyes, anim.act == Act.loading ? frac(anim.time * 1.1f) : -1, anim.time);
        foreach (var pr in rig.prims)
        {
            double dx = pr.b.x - pr.a.x, dy = pr.b.y - pr.a.y, l = dx * dx + dy * dy;
            double t = l <= 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((qx - pr.a.x) * dx + (qy - pr.a.y) * dy) / l));
            if (hypot(qx - pr.a.x - dx * t, qy - pr.a.y - dy * t) <= pr.a.w * (1 - t) + pr.b.w * t) return overlapHit = true;
        }
        return overlapHit = false;
    }

    public void step(double dt, MouseSample m)
    {
        clock += dt; cooldown -= dt; cue = null;
        var from = last ?? m.p; last = m.p;
        double dx = m.p.x - from.x, moved = hypot(dx, m.p.y - from.y), wasIdle = idle;
        if (moved > 0.5 || m.leftClicks + m.rightClicks + m.otherClicks > 0 || m.scroll != 0) idle = 0; else idle += dt;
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
        if (reversals.Count >= 5 && cooldown <= 0 && !m.left) { shake = reversals.Average(r => r.speed) > 1100 ? Act.fall : Act.purr; reversals.Clear(); cooldown = 3; }

        P2 to = new P2(m.p.x - pos.x, m.p.y - pos.y); double dist = hypot(to.x, to.y);
        bool locked = (act == Act.fall || act == Act.purr) && !anim.finished;
        bool clicked = m.leftClicks + m.rightClicks + m.otherClicks > 0;
        bool held = m.left || m.right || m.other;
        if (yielding)
        {
            if (hypot(m.p.x - yieldFrom.x, m.p.y - yieldFrom.y) > LeaveBy * k) yielding = false;
        }
        if (!makeRoom) yielding = false;
        else if (yielding && locked) yielding = false;
        else if (!yielding && (!held || clicked) && !locked && dist < 110 * k && (clicked || idle > 0.2 && idle < 1.5) && CoversPointer(m.p, k))
        {
            if (WatchSpot(m.p, k, out P2 spot))
            {
                yielding = true; yieldFrom = m.p; watchAt = spot; routeFrom = pos;
                routeCtrl = Bend(routeFrom, watchAt, m.p, k);
                routeDur = Math.Max(0.8, Math.Min(1.5, hypot(watchAt.x - routeFrom.x, watchAt.y - routeFrom.y) / (85 * k)));
                yieldAge = clicked ? -0.46 : -0.14;       // wait and look first; after a click, let the paw tap finish
            }
        }
        if (yielding) yieldAge += dt;
        if (yielding)
        {
            if (!WatchSpot(yieldFrom, k, out P2 again)) yielding = false;
            else if (hypot(again.x - watchAt.x, again.y - watchAt.y) > 1.5 * k)
            {
                watchAt = again; routeFrom = pos; routeCtrl = Bend(routeFrom, watchAt, yieldFrom, k);
                routeDur = Math.Max(0.35, Math.Min(1.5, hypot(watchAt.x - routeFrom.x, watchAt.y - routeFrom.y) / (85 * k)));
                yieldAge = 0;
            }
        }

        double progress = 0, ease = 0;
        if (yielding)
        {
            progress = Math.Max(0, Math.Min(1, yieldAge / routeDur)); ease = progress * progress * (3 - 2 * progress);
            double tx = (1 - ease) * (1 - ease) * (routeCtrl.x - routeFrom.x) + ease * ease * (watchAt.x - routeCtrl.x);
            double ty = (1 - ease) * (1 - ease) * (routeCtrl.y - routeFrom.y) + ease * ease * (watchAt.y - routeCtrl.y);
            if (yieldAge <= 0) wanted = anim.heading;       // wait in place before getting up
            else if (progress < 1 && hypot(tx, ty) > 0.01 * k) wanted = (float)Math.Atan2(ty / 0.62, tx);
            else
            {
                double lx = m.p.x - pos.x, ly = m.p.y - pos.y;
                wanted = hypot(lx, ly) > 0.01 * k ? (float)Math.Atan2(ly / 0.62, lx)
                                                  : watchSide > 0 ? -2.35f : -0.8f;       // turn back and keep an eye on the pointer
            }
        }
        else
        {
            var tail = trail ?? m.p; double px = m.p.x - tail.x, py = m.p.y - tail.y, leash = hypot(px, py), reachLeash = 12 * k;
            trail = tail;
            if (leash > reachLeash)
            {
                trail = new P2(m.p.x - px / leash * reachLeash, m.p.y - py / leash * reachLeash);
                wanted = (float)Math.Atan2(py / 0.62, px);
            }
            // Settle facing the viewer, so the body never hides what the pointer is on for long.
            else if (idle > 0.35 && !m.left && act != Act.fall && act != Act.purr) wanted = cos(wanted) <= 0 ? -2.35f : -0.8f;
        }
        double turnNow = 0;
        double turned = 0;
        if (!locked)
        {
            float turn = TurnTo(anim.heading, wanted, yielding);
            // Giving way should read as a deliberate turn, not a snap; the walk itself keeps its original timing.
            float maxTurn = (float)dt * (yielding ? 6f : 15), follow = (float)(1 - Math.Exp(-(yielding ? 10 : 18) * dt));
            float now = clamp(turn * follow, -maxTurn, maxTurn);
            anim.heading = wrapAngle(anim.heading + now);
            turned = now; turnNow = Math.Abs(now) / dt;
            anim.turnRate += (now / (float)dt - anim.turnRate) * (float)(1 - Math.Exp(-(yielding ? 10 : 20) * dt));
        }
        else anim.turnRate = 0;
        double err = 0, speed = 0; bool onRoute = false;
        if (yielding)
        {
            if (yieldAge > 0)
            {
                double ox = pos.x, oy = pos.y;
                if (progress < 1)
                {
                    pos.x = (1 - ease) * (1 - ease) * routeFrom.x + 2 * ease * (1 - ease) * routeCtrl.x + ease * ease * watchAt.x;
                    pos.y = (1 - ease) * (1 - ease) * routeFrom.y + 2 * ease * (1 - ease) * routeCtrl.y + ease * ease * watchAt.y;
                    onRoute = true;
                }
                else if (turnNow > 0.25)
                {
                    double sx = cos(anim.heading), sy = 0.42 * sin(anim.heading), sl = hypot(sx, sy);
                    double step = TurnStep * k * Math.Abs(turned);
                    pos.x += sx / sl * step; pos.y += sy / sl * step;
                }
                speed = hypot(pos.x - ox, pos.y - oy) / dt;
            }
        }
        else
        {
            var g = Rig.ProjectGround(cos(anim.heading) * Reach, sin(anim.heading) * Reach);
            double ex = m.p.x - g.x * k - pos.x, ey = m.p.y - (g.y * k - 1) - pos.y; err = hypot(ex, ey);
            double pullIn = locked ? Math.Max(0, 1 - 90 / Math.Max(err, 1)) : 1;
            if (pullIn > 0)
            {
                double f = (1 - Math.Exp(-(m.left ? 22.0 : 11.0) * dt)) * pullIn;
                pos.x += ex * f; pos.y += ey * f; speed = err * f / dt;
            }
        }
        gap = dist;
        double unit = speed / k;        // rig units per second
        double push = (unit - velocity) * (1 - Math.Exp(-9 * dt)); velocity += push;
        anim.push = clamp((float)(push / dt) / 2200, -1, 1);

        // Pick the move, most urgent first.
        anim.held = m.left || m.right || m.other;
        if (m.leftClicks > 0) downAt = m.p;
        if (!m.left) { downAt = null; dragging = false; } else if (downAt is P2 d && hypot(m.p.x - d.x, m.p.y - d.y) > 6) dragging = true;
        scrollIdle = m.scroll != 0 ? 0 : scrollIdle + dt;
        bool moving = yielding ? onRoute && unit > 1 : unit > 26 || err > 9 * k;
        bool turning = yielding && turnNow > 0.25, stepping = moving || turning;
        void Hit(Act a) { anim.play(a, true); cue = a; }
        if (shake is Act s)
        {
            if (s == Act.fall) { anim.heading = cos(anim.heading) <= 0 ? -2.75f : -0.4f; wanted = anim.heading; }
            Hit(s);
        }
        else if (m.leftClicks > 0) Hit(Act.leftPaw);
        else if (m.rightClicks > 0) Hit(Act.rightPaw);
        else if (m.otherClicks > 0) Hit(Act.bothPaws);
        else if (dragging) anim.play(Act.drag);
        else if (m.volume is float v)
        {
            anim.loudness = v; bool again = act == Act.meow; Hit(Act.meow);
            if (again) anim.step(0.13f);        // already talking: skip the pop-in
        }
        else if (act.Duration() != null && !anim.finished && !(moving && (act == Act.stretch || act == Act.wake) && dist > 70 * k) && !(yielding && yieldAge > 0 && stepping)) { }
        else if (scrollIdle < 0.32 && (Math.Abs(m.scroll) > 0 || act == Act.roll)) { if (act != Act.roll) cue = Act.roll; anim.play(Act.roll); }
        else if (stepping)
        {
            if (act == Act.sleep && anim.t > 3 && dist < 90 * k) anim.play(Act.wake);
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

        double pace = yielding ? Math.Max(unit, turnNow * 28) : unit;
        anim.gait = anim.act == Act.run ? (float)Math.Min(3.4, Math.Max(2, pace / 120)) : (float)Math.Min(2.6, Math.Max(1.1, pace / 55));
        if (m.scroll != 0) anim.rollSpeed = clamp((float)Math.Abs(m.scroll) * 1.1f + 4, 4, 16) * (m.scroll > 0 ? -1 : 1);
        anim.step((float)dt);
    }
    public void jump(P2 p) { pos = p; last = p; trail = null; yielding = false; yieldAge = 0; }
}

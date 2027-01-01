import AppKit

/// One frame of mouse state. The live app reads it from the system; the self-test feeds a script.
struct MouseSample {
    var p = CGPoint.zero
    var left = false, right = false, other = false        // currently held
    var leftClicks = 0, rightClicks = 0, otherClicks = 0  // new presses since last frame
    var scroll: CGFloat = 0
    var volume: Float? = nil                              // set when the volume just changed
    var busy = false, small = false, typed = false
}

/// Tells new clicks. macOS reports each one within a few milliseconds, but the clicks it counts by itself can be half a second late.
/// So that count only helps out with a click that was not reported, for example in a menu of our own. If the report comes after all, it is the same click.
struct Clicks {
    private var new = [0, 0, 0], known: [UInt32], quiet = 0.0, early = [0, 0, 0], since = 0.0
    init(_ counted: [UInt32]) { known = counted }
    mutating func hear(_ button: Int) { new[max(0, min(2, button))] += 1 }
    mutating func take(_ counted: [UInt32], _ dt: Double) -> [Int] {
        quiet = new == [0, 0, 0] ? quiet + dt : 0; since += dt; if since > 0.25 { early = [0, 0, 0] }
        let all = (0..<3).map { i -> Int in
            let again = min(new[i], early[i]), fresh = new[i] - again; early[i] -= again
            known[i] &+= UInt32(fresh); let missed = max(0, Int(Int32(bitPattern: counted[i] &- known[i])))
            if missed > 0 { early[i] += missed; since = 0 }
            if missed > 0 || quiet > 1 { known[i] = counted[i] }
            return fresh + missed
        }
        new = [0, 0, 0]; return all
    }
}

/// Decides what the cat does and where it stands. Position is the cat's feet, in screen points.
final class Follower {
    static let reach: Float = 47         // how far in front of the cat the pointer is
    static let stick: Float = 75         // and how far in front of its hind legs
    static let home: Float = -2.53       // at rest it looks to the left and half towards the viewer
    let anim = Animator()
    var pos = CGPoint(x: 400, y: 400)
    var size: CGFloat = 1                 // points per rig unit
    var allowSleep = true
    var toy = Plaything.none              // what it plays with when nothing happens
    private(set) var shrink: CGFloat = 1
    private(set) var idle: Double = 0
    private(set) var gap: CGFloat = 0
    private(set) var cue: Act?            // set for the one frame where a move with a sound begins, and for a tap when it hits the ground
    private var raised: Act?, hit = CGPoint.zero      // a paw that is up and has not come down yet, and where the last one did
    private var last: CGPoint?
    private var stood = CGPoint.zero, stoodAt = 0.0, still = 0.0     // where the pointer was a moment ago, and for how long it has not moved at all
    private var velocity = 0.0
    private var wanted: Float = -2.3, settling = false, about = false, rest = 0.0
    private var vx = 0.0, vy = 0.0, pace = 0.0      // how fast the pointer goes on the ground, and how fast the cat walks
    private var back = 0.0, stroll = 0.0            // how far the pointer came back towards the cat, and how far it has gone since it last stood still
    private var late = CGPoint.zero, hurry = 0.0    // how far the feet still have to go after a turn about or a leap of the pointer, and how fast they make up for it
    private var downAt: CGPoint?, dragging = false, scrollIdle: Double = 9
    private var reversals: [(at: Double, speed: Double)] = [], dirX: CGFloat = 0, runX: CGFloat = 0, runStart: Double = 0
    private var clock: Double = 0, cooldown: Double = 0, nextStretch = 14.0
    private(set) var calm: Double = 0
    private var playFrom = 12.0, playFor = 15.0     // calm: no mouse and no keyboard

    func step(_ dt: Double, _ m: MouseSample) {
        clock += dt; cooldown -= dt; cue = nil
        let from = last ?? m.p; last = m.p
        let dx = m.p.x - from.x, moved = hypot(dx, m.p.y - from.y)
        let wasIdle = idle
        // A pointer that creeps along, a fraction of a point per frame, is on the move as well.
        still = moved > 0 ? 0 : still + dt
        if clock - stoodAt > 0.4 { stood = from; stoodAt = clock }
        if moved > 0.5 || hypot(m.p.x - stood.x, m.p.y - stood.y) > 1.5 || m.leftClicks + m.rightClicks + m.otherClicks > 0 || m.scroll != 0 { idle = 0; stood = m.p; stoodAt = clock } else { idle += dt }
        if idle < wasIdle { nextStretch = .random(in: 12...17) }
        if idle == 0 || m.typed { if calm > 0 { playFrom = .random(in: 11...14); playFor = .random(in: 14...20) }; calm = 0 } else { calm += dt }
        shrink += ((m.small ? 0.62 : 1) - shrink) * CGFloat(1 - exp(-12 * dt))
        let k = size * shrink, act = anim.act

        // Shake: several quick left-right reversals. Speed tells petting from shaking.
        if dx != 0 {
            if dx * dirX < 0 {
                if abs(runX) > 14, clock - runStart < 0.6 { reversals.append((clock, Double(abs(runX)) / max(0.01, clock - runStart))) }
                runX = 0; runStart = clock
            }
            if runX == 0 { runStart = clock - dt }
            runX += dx; dirX = dx
        }
        reversals.removeAll { clock - $0.at > 1.3 }
        var shake: Act?
        if reversals.count >= 5, cooldown <= 0, !m.left {
            let v = reversals.map(\.speed).reduce(0, +) / Double(reversals.count)
            shake = v > 1100 ? .fall : .purr
            reversals.removeAll(); cooldown = shake == .fall ? 4.2 : 3.2
        }

        // The pointer pulls the cat along like a stick that ends at its hind legs, so a small move turns it only a little. If the pointer comes back
        // towards the cat, it turns about, through the front so that its face stays in view, and then steps after it.
        let busy = act == .fall || act == .purr, locked = busy && !anim.finished, press = m.left || m.right || m.other || m.leftClicks + m.rightClicks + m.otherClicks > 0, low = CGFloat(projectGround(0, 1).y)
        let gx = Double(dx / k), gy = Double((m.p.y - from.y) / low / k), way = hypot(gx, gy)       // on the ground, where depth looks shorter
        var ex = m.p.x - pos.x, ey = m.p.y - pos.y
        let ease = 1 - exp(-20 * dt); vx += (gx / dt - vx) * ease; vy += (gy / dt - vy) * ease
        rest = idle == 0 || locked || anim.tapping && !anim.finished ? 0 : rest + dt; stroll = idle > 0.3 ? 0 : stroll + Double(moved / k)
        let drowsy = (act == .sleep || act == .wake) && stroll < 60         // a nudge wakes it up, but does not turn it round
        if moved > 0, settling, !locked { settling = false; wanted = anim.heading }
        let off = Self.round(wanted, Float(atan2(vy, vx)))
        if locked || drowsy || still > 0.1 { back = 0 }
        else if abs(off) > (back <= 14 ? 2.04 : hypot(vx, vy * Double(low)) > 115 ? 0.17 : .pi / 2) { back += way }
        else { back = 0 }
        if locked || drowsy { }
        else if busy, hypot(ex, ey) > CGFloat(Self.reach) * k * 1.4 { wanted = atan2(Float(ey / low), Float(ex)) }      // the pointer went on without it
        else if back > 14 { let most = 0.1 * Float(way); wanted = wrapAngle(wanted + max(-most, min(most, off))) }
        else if moved > 0 { wanted = atan2(sin(wanted) * Self.stick + Float(gy), cos(wanted) * Self.stick + Float(gx)) }
        else if rest > 0.6, !m.left {
            // Whichever way it came, it walks round to the right of the pointer and looks at it from there. If it nearly does already, it stays as it is.
            let side = wrapAngle(wanted - Self.home)
            if abs(side) > 0.45 { wanted = Self.home + (side > 0 ? 0.175 : -0.175); settling = true }
        }
        // A click is answered from where it stands, also with its back turned: it does not walk on round first.
        if m.leftClicks + m.rightClicks + m.otherClicks > 0 { settling = false; wanted = anim.heading; back = 0 }
        let turn = settling ? wrapAngle(wanted - anim.heading) : Self.round(anim.heading, wanted)
        var now: Float = 0, look: Float = 0
        if !locked || act == .fall && anim.t > 0.3 {
            let most = Float(dt) * (settling ? 2.4 : 26)
            now = max(-most, min(most, turn * Float(1 - exp(-30 * dt)))); anim.heading = wrapAngle(anim.heading + now)
        }
        anim.turnRate += (now / Float(dt) - anim.turnRate) * Float(ease)
        // Its head leads: it looks to where the pointer is going.
        if !locked, !drowsy { look = max(-0.66, min(0.66, wrapAngle(atan2(sin(anim.heading) * 750 + Float(vy), cos(anim.heading) * 750 + Float(vx)) - anim.heading))) }
        anim.look += (look - anim.look) * Float(ease)

        // Its paws stay just behind the pointer. What a turn about or a leap of the pointer leaves to make up, the feet walk off in their own time.
        let was = pos, q = Self.paw(anim.heading, k), leap = locked || moved > 170 * k
        ex -= q.x; ey -= q.y - 1
        let err = hypot(ex, ey)
        about = !locked && !press && (back > 14 || about && abs(turn) > 0.3)
        if leap || about { late = CGPoint(x: ex, y: ey) } else if press { late = .zero }
        let left = Double(hypot(late.x, late.y))
        if leap || left < 1 || hurry == 0 { hurry = max(250 * Double(k), Double(err) * 4) }
        // Busy spinning or purring: stay put, but glide along if the pointer leaves.
        let soon = CGFloat(1 - exp(-45 * dt)), later = locked ? CGFloat(1 - exp(-11 * dt)) * max(0, 1 - 90 / max(err, 1)) : CGFloat(min(1 - exp(-20 * dt), hurry * dt / max(left, 1)))
        pos.x += (ex - late.x) * soon + late.x * later; pos.y += (ey - late.y) * soon + late.y * later
        late.x *= 1 - later; late.y *= 1 - later
        gap = hypot(m.p.x - pos.x, m.p.y - pos.y)
        if about, gap > 90 * k { let f = 1 - 90 * k / gap; pos.x += (m.p.x - pos.x) * f; pos.y += (m.p.y - pos.y) * f; gap = 90 * k }
        pace += (Double(max(moved, hypot(pos.x - was.x, pos.y - was.y)) / k) / dt - pace) * ease
        let unit = CGFloat(pace)    // rig units per second
        let push = (Double(unit) - velocity) * (1 - exp(-9 * dt)); velocity += push
        anim.push = max(-1, min(1, Float(push / dt) / 2200))

        // Pick the move, most urgent first.
        anim.held = m.left || m.right || m.other
        if m.leftClicks > 0 { downAt = m.p }
        if !m.left { downAt = nil; dragging = false } else if let d = downAt, hypot(m.p.x - d.x, m.p.y - d.y) > 6 { dragging = true }
        scrollIdle = m.scroll != 0 ? 0 : scrollIdle + dt
        let moving = unit > 26 || err > 9 * k
        if let s = shake {
            wanted = s == .fall ? Self.home + 0.175 : anim.heading; settling = true      // it comes round while it spins, and always falls with its head to the left
            anim.play(s, restart: true); cue = s
        }
        else if m.leftClicks > 0 { tap(.leftPaw) }
        else if m.rightClicks > 0 { tap(.rightPaw) }
        else if m.otherClicks > 0 { tap(.bothPaws) }
        else if dragging { anim.play(.drag) }
        else if let v = m.volume {
            anim.loudness = v
            let again = act == .meow
            anim.play(.meow, restart: true); cue = .meow
            if again { anim.step(0.13) }          // already talking: skip the pop-in
        }
        else if act.duration != nil, !anim.finished, !(moving && (act == .stretch || act == .wake) && (stroll > 60 || anim.t > 0.9) || moving && anim.tapping && anim.t > 0.2) { }      // a paw on its way back does not hold it up when the pointer moves on
        else if scrollIdle < 0.32, abs(m.scroll) > 0 || act == .roll { if act != .roll { cue = .roll }; anim.play(.roll) }
        else if moving {
            if act == .sleep, anim.t > 3, stroll < 60 { anim.play(.wake) }
            else { anim.play(unit > (act == .run ? 190 : 260) ? .run : .walk) }
        }
        else if m.busy { anim.play(.loading) }
        else if act == .sleep, idle < 0.1 { anim.play(.wake) }
        else if idle > (toy == .none ? 40 : 80), allowSleep { anim.play(.sleep) }
        else if toy != .none, calm > playFrom {
            anim.toys = toy
            if calm < playFrom + playFor { anim.play(.play) } else { playFrom = calm + .random(in: 8...14); playFor = .random(in: 14...20); anim.play(.sit) }
        }
        else if idle > 6 { if idle > nextStretch { nextStretch = idle + .random(in: 14...24); anim.play(.stretch, restart: true) } else { anim.play(.sit) } }
        else { anim.play(.idle) }

        anim.gait = anim.act == .run ? Float(min(3.4, max(2, unit / 120))) : Float(min(2.6, max(1.1, unit / 80)))
        anim.stride = min(1, max(0.4, Float(unit) / (90 * anim.gait)))
        if m.scroll != 0 { anim.rollSpeed = max(4, min(16, Float(abs(m.scroll)) * 1.1 + 4)) * (m.scroll > 0 ? -1 : 1) }
        anim.step(Float(dt))
        if let r = raised, anim.act != r || anim.t >= Animator.contact { cue = cue ?? r; raised = nil; if anim.act == r { hit = m.p } }
        anim.landedAt = V2(Float((hit.x - pos.x) / k), Float((hit.y - pos.y) / k))
    }
    private func tap(_ a: Act) { cue = raised; raised = a; anim.play(a, restart: true) }
    func jump(to p: CGPoint) { pos = p; last = p; late = .zero }
    /// How far to turn from one heading to another: the short way, but if that shows its back, the way through the front.
    private static func round(_ from: Float, _ to: Float) -> Float {
        let t = wrapAngle(to - from)
        return abs(t) > 2 && sin(to) < 0.4 && sin(from + t / 2) > 0.1 ? t - (t > 0 ? 2 : -2) * .pi : t
    }
    /// From the cat's feet to where its paw lands, in points.
    static func paw(_ heading: Float, _ k: CGFloat) -> CGPoint { let g = projectGround(cos(heading) * reach, sin(heading) * reach); return CGPoint(x: CGFloat(g.x) * k, y: CGFloat(g.y) * k) }
}

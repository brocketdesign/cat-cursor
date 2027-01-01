import Foundation
import simd

typealias V3 = SIMD3<Float>
typealias V2 = SIMD2<Float>

func mix(_ a: Float, _ b: Float, _ t: Float) -> Float { a + (b - a) * t }
func clamp01(_ x: Float) -> Float { min(max(x, 0), 1) }
func smooth(_ x: Float) -> Float { let t = clamp01(x); return t * t * (3 - 2 * t) }
func frac(_ x: Float) -> Float { x - floor(x) }
func wrapAngle(_ a: Float) -> Float { var x = a.truncatingRemainder(dividingBy: 2 * .pi); if x > .pi { x -= 2 * .pi }; if x < -.pi { x += 2 * .pi }; return x }

enum Act: String, CaseIterable, Identifiable {
    case idle, walk, run, sit, loading, sleep, wake, leftPaw, rightPaw, bothPaws, drag, fall, purr, stretch, meow, roll, play
    var id: String { rawValue }
    var label: String {
        L("move.\(rawValue)")
    }
    /// Length of one play; nil = lasts as long as the situation does.
    var duration: Float? {
        switch self {
        case .leftPaw, .rightPaw: return 0.42
        case .bothPaws: return 0.44
        case .fall: return 3.6
        case .purr: return 2.6
        case .stretch: return 2.8
        case .wake: return 2.8
        case .meow: return 1.1
        default: return nil
        }
    }
}

/// Joint positions in cat space: x forward, y left, z up, in units where a standing cat is about 100 tall.
/// Plain floats only, so the springs can walk over the memory.
struct Pose {
    var hip = V3(-18.4, 0, 31.3), chest = V3(15.5, 0, 33.1), head = V3(23.1, 0, 57.9)
    var fl = V3(19.1, 11.2, Pose.floor), fr = V3(19.1, -11.2, Pose.floor), hl = V3(-19.1, 11.2, Pose.floor), hr = V3(-19.1, -11.2, Pose.floor)      // where each heel is
    var tail0 = V3(-13.7, 0, 3), tail1 = V3(-23.2, -1.6, 19.3), tail2 = V3(-27.9, -5.5, 37.6), tail3 = V3(-27, -11.6, 56.3)      // four points along the tail, from the hip: where it starts, a third, two thirds, the tip
    var flToes: Float = 0, frToes: Float = 0, hlToes: Float = 0, hrToes: Float = 0      // how far each foot points up
    var headYaw: Float = 0, headPitch: Float = 0.24, headRoll: Float = 0
    var earBack: Float = 0, earOut: Float = 0, earSide: Float = 0, flick: Float = 0      // ears: laid back, apart, how much more the left one hangs over, and a flick of just one: the left one above 0, the right one below
    var rollX: Float = 0, rollY: Float = 0, turn: Float = 0, lift: Float = 0, sway: Float = 0      // sway: to the right, whichever way it faces
    var splay: Float = 0              // a front paw that is up points outwards, with the leg
    var hipR: Float = 1, midR: Float = 1, chestR: Float = 1              // how thick the body is, against what suits its length
    var flat: Float = 1, bib: Float = 0                                  // how flat the body is, over and above what the ground does to it; how far the fur of the chest hangs down to the front paws
    var eyeOpen: Float = 1, mouth: Float = 0, tuck: Float = 0
    var squash: Float = 0             // > 0 is tall and thin, < 0 is short and wide

    static let floor: Float = 5.2, earFold: Float = 0.64      // how high a heel is on the ground; how far an ear turns when it is laid back

    /// How fast each joint follows its target, and how much it swings past (1 = not at all). Loose parts swing most.
    static let speed: Pose = {
        var p = Pose(); let feet = V3(repeating: 1.5), one = V3(repeating: 1)
        p.hip = one; p.chest = one; p.head = one * 0.82; p.fl = feet; p.fr = feet; p.hl = feet; p.hr = feet; p.tail0 = one; p.tail1 = one * 0.85; p.tail2 = one * 0.7; p.tail3 = one * 0.6
        p.flToes = 1.5; p.frToes = 1.5; p.hlToes = 1.5; p.hrToes = 1.5; p.headYaw = 0.8; p.headPitch = 0.8; p.headRoll = 0.7; p.earBack = 0.95; p.earOut = 0.95; p.earSide = 0.95
        p.rollX = 1; p.rollY = 0.8; p.turn = 1; p.lift = 1; p.sway = 2; p.hipR = 1; p.midR = 1; p.chestR = 1; p.flat = 1; p.bib = 1; p.eyeOpen = 2; p.mouth = 1.4; p.tuck = 1.2; p.squash = 0.9
        return p
    }()
    static let calm: Pose = {
        var p = Pose(); let feet = V3(repeating: 1), body = V3(repeating: 0.68)
        p.hip = body; p.chest = body; p.head = V3(repeating: 0.55); p.fl = feet; p.fr = feet; p.hl = feet; p.hr = feet; p.tail0 = body; p.tail1 = V3(repeating: 0.58); p.tail2 = V3(repeating: 0.5); p.tail3 = V3(repeating: 0.44)
        p.flToes = 1; p.frToes = 1; p.hlToes = 1; p.hrToes = 1; p.headYaw = 0.6; p.headPitch = 0.5; p.headRoll = 0.5; p.earBack = 0.65; p.earOut = 0.65; p.earSide = 0.65
        p.rollX = 0.68; p.rollY = 1; p.turn = 1; p.lift = 0.8; p.sway = 0.8; p.hipR = 0.68; p.midR = 0.68; p.chestR = 0.68; p.flat = 0.8; p.bib = 0.8; p.eyeOpen = 1; p.mouth = 0.7; p.tuck = 1; p.squash = 0.34
        return p
    }()

    /// Goes through the numbers of two poses together.
    static func zip(_ a: Pose, _ b: Pose, _ f: (Float, Float) -> Float) -> Pose {
        var r = a
        withUnsafeMutableBytes(of: &r) { rp in withUnsafeBytes(of: b) { bp in
            let x = rp.bindMemory(to: Float.self), y = bp.bindMemory(to: Float.self)
            for i in 0..<x.count { x[i] = f(x[i], y[i]) }
        } }
        return r
    }
    static func mix(_ a: Pose, _ b: Pose, _ k: Float) -> Pose { zip(a, b) { $0 + ($1 - $0) * k } }
    /// The same pose with left and right swapped.
    func mirrored() -> Pose {
        func m(_ v: V3) -> V3 { V3(v.x, -v.y, v.z) }
        var p = self; p.hip = m(hip); p.chest = m(chest); p.head = m(head); p.fl = m(fr); p.fr = m(fl); p.hl = m(hr); p.hr = m(hl); p.tail0 = m(tail0); p.tail1 = m(tail1); p.tail2 = m(tail2); p.tail3 = m(tail3)
        p.flToes = frToes; p.frToes = flToes; p.hlToes = hrToes; p.hrToes = hlToes; p.headYaw = -headYaw; p.headRoll = -headRoll; p.earSide = -earSide; p.flick = -flick; p.rollX = -rollX; p.turn = -turn; p.sway = -sway
        return p
    }
    /// A tail that starts at `from`, leaves at the angle `up` and curls on from there.
    mutating func tail(_ from: V3, up: Float, curl: Float, side: Float = 0, bend: Float = 0) {
        var at = from, up = up, side = side; tail0 = at
        for i in 0..<18 {
            let share = 7 / 18 * (0.55 + 0.9 * Float(i) / 17)
            at += V3(-cos(up) * cos(side), cos(up) * sin(side), sin(up)) * 3.25; up += curl * 1.16 * share; side += bend * share
            if i == 5 { tail1 = at }; if i == 11 { tail2 = at }; if i == 17 { tail3 = at }
        }
    }
    /// Moves the whole cat to its left.
    mutating func shift(_ y: Float) { hip.y += y; chest.y += y; head.y += y; fl.y += y; fr.y += y; hl.y += y; hr.y += y }
    /// Swings the tail to one side, the tip most.
    mutating func swing(_ a: Float) {
        let from = tail0
        func by(_ v: V3, _ k: Float) -> V3 { let d = v - from, c = cos(a * k), s = sin(a * k); return from + V3(d.x * c - d.y * s, d.x * s + d.y * c, d.z) }
        tail1 = by(tail1, 0.6); tail2 = by(tail2, 0.8); tail3 = by(tail3, 1)
    }

    /// Moves `a` towards `goal` as if every joint hung on a spring.
    static func spring(_ a: inout Pose, _ v: inout Pose, _ goal: Pose, _ rate: Float, _ dt: Float) {
        let steps = max(1, Int((dt * 240).rounded(.up))), h = dt / Float(steps)
        withUnsafeMutableBytes(of: &a) { ap in withUnsafeMutableBytes(of: &v) { vp in withUnsafeBytes(of: goal) { gp in withUnsafeBytes(of: speed) { sp in withUnsafeBytes(of: calm) { cp in
            let x = ap.bindMemory(to: Float.self), u = vp.bindMemory(to: Float.self), g = gp.bindMemory(to: Float.self), s = sp.bindMemory(to: Float.self), c = cp.bindMemory(to: Float.self)
            for i in 0..<x.count {
                let w = rate * s[i]
                for _ in 0..<steps { u[i] = (u[i] + w * w * h * (g[i] - x[i])) / (1 + 2 * c[i] * w * h); x[i] += u[i] * h }
            }
        } } } } }
    }
    static var still: Pose { var p = Pose(); withUnsafeMutableBytes(of: &p) { for i in $0.indices { $0[i] = 0 } }; return p }
}

enum EyeMode: Float { case open = 0, happy = 1, closed = 2, dizzy = 3 }

/// Turns "what the cat is doing" into a pose, blending smoothly between moves.
final class Animator {
    private(set) var act = Act.idle
    private(set) var t: Float = 0
    private(set) var time: Float = 0
    private(set) var pose = Pose()
    private var motion = Pose.still  // how fast every joint is moving
    var turnRate: Float = 0          // set by the follower: turning speed, how far the head leads the turn, and speeding up (+) or braking (-)
    var look: Float = 0, push: Float = 0
    var heading: Float = -2.3        // ground angle; 0 = right, -pi/2 = towards the viewer
    var phase: Float = 0             // walk cycle
    var gait: Float = 1.3            // cycles per second, set by the follower
    var stride: Float = 1            // how long its steps are, for walking slower than its legs like to
    var held = false                 // button still down: keep the paw on the ground
    var rollAngle: Float = 0
    var rollSpeed: Float = 5
    var loudness: Float = 0.7
    private(set) var wind: Float = 0 // lifts a cape: 0 hangs, 1 flies straight back
    private var blinkAt: Float = 2, twitchAt: Float = 3, twitch: Float = 1      // when it blinks and flicks an ear next, and which ear
    var toys = Plaything.yarn        // what it may play with
    private(set) var toy = Plaything.yarn, toyTime: Float = 0, toyShow: Float = 0      // the toy in use; it pops in, and shrinks away when play stops

    static let contact: Float = 0.082                       // when a tap hits the ground
    private(set) var landed: Float = -9                     // when the last one did, and where, seen from the feet of the cat
    var landedAt: V2?
    var tapping: Bool { act == .leftPaw || act == .rightPaw || act == .bothPaws }
    var finished: Bool { act.duration.map { t >= $0 } ?? false }
    /// It stands, sits or lies there, has finished getting there, and does not flick an ear: nothing moves quickly.
    var calm: Bool { ((act == .idle || act == .sit) && t > 1 || act == .sleep && t > 1.5) && pose.flick == 0 }

    func play(_ a: Act, restart: Bool = false) {
        guard a != act || restart else { return }
        // A kick of squash and stretch sells the change of move.
        switch (act, a) {
        case (.run, .idle), (.run, .walk), (.roll, _): motion.squash -= 2.6
        case (_, .run): motion.squash -= 1.6
        default: break
        }
        if act == .fall || act == .purr { pose.turn = 0; motion.turn = 0 }      // whole turns are not taken back
        act = a; t = 0
        if a == .play { toy = toys.pick }
        if a == .roll { rollAngle = 0 }
    }
    /// The cat as it is now, ready to be drawn.
    func rig(_ s: Style, pose p: Pose? = nil, spinner: Float? = nil, shadow: Float = 1) -> RigFrame { buildRig(planted(p ?? pose), style: s, heading: heading + spin, eyes: eyes, spinner: act == .loading ? spinner ?? frac(time * 1.25) : -1, time: time, shadow: shadow, wind: wind) }
    /// In a tap, and right after it, the body turns over its feet: those on the ground stay where they are.
    private func planted(_ p: Pose) -> Pose {
        guard act != .fall, act != .purr, p.turn != 0 else { return p }
        var q = p; let c = cos(p.turn), s = sin(p.turn)
        func stay(_ v: inout V3) { let k = 1 - smooth((v.z - 8) / 8); v = simd_mix(v, V3(v.x * c + v.y * s, v.y * c - v.x * s, v.z), V3(repeating: k)) }
        stay(&q.hl); stay(&q.hr); stay(&q.fl); stay(&q.fr); return q
    }
    func snap() { pose = target(); motion = Pose.still }
    func seek(_ x: Float) { t = x; toyTime = x; toyShow = act == .play ? 1 : 0; time = x; phase = x * gait; rollAngle = x * rollSpeed; landed = tapping && x >= Self.contact ? Self.contact : -9; wind = act == .run ? 1 : act == .walk ? 0.45 : 0; snap() }

    func step(_ dt: Float) {
        time += dt
        wind += ((act == .run ? 1 : act == .walk || act == .drag ? 0.45 : act == .fall ? 0.7 : 0) - wind) * (1 - exp(-7 * dt))
        let d = act.duration
        // While the button is held, freeze the tap at the moment of contact.
        let was = t; t += dt; if held, tapping { t = min(t, 0.16) }
        if tapping, was < Self.contact, t >= Self.contact { landed = time; landedAt = nil }
        if let d, t > d { t = d }
        if act == .play { toyTime = t }
        toyShow += ((act == .play ? 1 : 0) - toyShow) * (1 - exp(-(act == .play ? 9 : 16) * dt))
        phase = frac(phase + gait * dt)
        if act == .roll { rollAngle += rollSpeed * dt }
        if time > blinkAt + 0.16 { blinkAt = time + .random(in: 1.8...4.5) }
        if time > twitchAt + 0.51 { twitchAt = time + .random(in: 2.5...6); twitch = Bool.random() ? 1 : -1 }
        // Whole-body rotations wrap, so unwind them before blending back.
        if act != .roll, abs(pose.rollY) > .pi { pose.rollY = wrapAngle(pose.rollY); motion.rollY = 0 }
        // The springs run a little behind their target, so give them the pose of a moment later.
        let quick = rate, goal = target(max(0, 1.36 / quick - dt / 2 - 0.002))
        let keepRoll = act == .roll
        Pose.spring(&pose, &motion, goal, quick, min(dt, 0.05))
        if keepRoll { pose.rollY = goal.rollY; motion.rollY = 0 }
        pose.flick = goal.flick; pose.splay = goal.splay      // too quick for a spring
        pose.squash = max(-0.22, min(0.2, pose.squash)); pose.eyeOpen = clamp01(pose.eyeOpen); pose.mouth = max(0, pose.mouth); pose.tuck = clamp01(pose.tuck)
        pose.earBack = max(-0.15, min(2.6, pose.earBack))
    }
    /// How closely the joints follow. A move that is written down is followed to the letter, once the cat has got into it.
    private var rate: Float {
        switch act {
        case .leftPaw, .rightPaw, .bothPaws: return 130
        case .walk, .run: return 34 + 60 * smooth(t / 0.3)
        case .drag, .roll: return 40
        case .idle: return 19
        case .play: return 24
        case .purr, .fall: return 20 + 300 * smooth(t / 0.25)
        case .stretch where t > 2.45: return 20       // back on its feet without a jerk
        default: return 20 + 80 * smooth(t / 0.25)
        }
    }

    var eyes: EyeMode {
        switch act {
        case .purr: return t > 0.3 && t < 2.3 ? .happy : .open
        case .meow: return t > 0.1 && t < 0.95 ? .happy : .open
        case .play: return toy.happy(t) ? .happy : .open
        case .fall: return t > 0.56 && t < 3.04 ? .dizzy : .open
        default: return .open
        }
    }
    /// Extra turn on top of the heading (spinning, turning while purring).
    var spin: Float {
        switch act {
        case .purr: return Moves.purr.at(t).turn
        case .fall: return Moves.fall.at(t).turn
        default: return pose.turn
        }
    }

    /// The pose for `ahead` seconds from now.
    private func target(_ ahead: Float = 0) -> Pose {
        let s = t + ahead, clock = time + ahead, round = phase + gait * ahead, deg = Float.pi / 180
        var p: Pose
        switch act {
        case .idle: p = stand(clock)
        case .walk: p = Pose.mix(Pose(), Moves.walk.at(round), stride)
        case .run: p = Moves.run.at(round)
        case .sit: p = s < 0.66 ? Moves.down.at(s) : Moves.sit.at(s - 0.66)
        case .loading:
            // Sitting, and rocking its head with the wheel that turns: it sways slowly, and tilts to one side and then to the other in quick steps.
            p = Moves.sit.at(clock * 1.25); let c = clock.truncatingRemainder(dividingBy: 3.2), rock = sin(2 * .pi * c / 3.2)
            p.headYaw -= 1.6 * deg * rock; p.earSide += 4 * deg * rock; p.head.y += 0.8 * rock
            p.headRoll = (9 + 9.1 * (smooth((c - 0.37) / 0.3) - smooth((c - 1.18) / 0.3)) - 8.3 * (smooth((c - 1.81) / 0.36) - smooth((c - 2.65) / 0.32))) * deg
        case .sleep: p = s < 1.247 ? Moves.down.at(s + 0.788) : Moves.sleep.at(s - 1.247)
        case .wake: p = Moves.wake.at(s)
        case .stretch: p = s < 2.55 ? Moves.stretch.at(s + 0.35) : stand(clock)
        case .meow:
            p = Moves.meow.at(s); p.mouth = smooth((s - 0.06) / 0.1) * (1 - smooth((s - 0.8) / 0.2))
            p.headRoll += 1.6 * deg * cos(2 * .pi * (s - 0.03) / 0.114) * p.mouth; p.head.y += 0.5 * cos(2 * .pi * (s - 0.022) / 0.0905) * p.mouth      // its voice makes the head tremble
        case .leftPaw: p = tap(s, heading)
        case .rightPaw: p = tap(s, .pi - heading).mirrored()
        case .bothPaws: p = Moves.both.at(s); p.turn *= -cos(heading); p.splay = 1      // its chest turns towards the viewer
        case .drag:
            // Both paws on it, while the hind legs walk.
            let w = Moves.walk.at(round); p = Moves.both.at(Self.contact)
            p.hl = w.hl; p.hr = w.hr; p.hlToes = w.hlToes; p.hrToes = w.hrToes; p.hip.y = w.hip.y; p.hip.z += w.hip.z - 31; p.tail1 = w.tail1; p.tail2 = w.tail2; p.tail3 = w.tail3
        case .roll:
            p = Moves.roll.at((rollAngle + rollSpeed * ahead) / (2 * .pi))
            p.rollY = rollAngle; p.lift = 2.7 + 0.9 * sin(rollAngle + rollSpeed * ahead); p.tuck = 1
        case .purr:
            // With every step it bobs twice and tilts its head once, and a wave runs down the tail, which quivers as well.
            p = Moves.purr.at(s)
            let k = smooth((s - 0.2) / 0.19) * (1 - smooth((s - 2.145) / 0.195)), step = p.turn / (60 * deg), quiver = cos(2 * .pi * (s - 0.04) / 0.149) * k
            func wave(_ late: Float) -> Float { cos(2 * .pi * (step - late)) * k }
            func bob(_ late: Float) -> Float { cos(4 * .pi * (step - late)) * k }
            tread(&p, step: 60 * deg, still: 0.56, k)
            p.hip.z += bob(0.305); p.chest.z += 1.1 * bob(0.275); p.head.z += 1.1 * bob(0.325); p.headRoll += 7 * deg * wave(0.35); p.headYaw -= 1.4 * deg * wave(0.35)
            p.tail1 += V3(0, 0.8 * wave(0.21) + 0.6 * quiver, 0.2 * quiver); p.tail2 += V3(0, 1.5 * wave(0.11) + 2.2 * quiver, 0.7 * quiver); p.tail3 += V3(0, 1.95 * wave(-0.01) + 4.5 * quiver, 0.87 * wave(0.87) + 2 * quiver)
        case .fall:
            // While it spins on its feet it sways round in a small circle, leans over to one side after the other, and the head tilts a little later.
            p = Moves.fall.at(s)
            let k = smooth((s - 0.3) / 0.15) * (1 - smooth((s - 1.2) / 0.15)), lean = -0.1 * cos(2 * .pi * (s - 0.487) / 0.407) * k
            tread(&p, step: 151 * deg, still: 0.5, k)
            p.shift(-23 * sin(lean)); p.rollX += lean; p.headRoll += 9 * deg * cos(2 * .pi * (s - 0.74) / 0.407) * k
            p.sway = 3.9 * sin(p.turn) * k; p.lift = -1.5 * cos(p.turn) * k
        case .play: p = Pose(); toy.pose(&p, t)
        }
        // What is written down is a cat that looks to the left; the other way round is its mirror image.
        if cos(heading) > 0, [.sit, .loading, .sleep, .wake, .stretch].contains(act) { p = p.mirrored() }
        if act == .idle || act == .walk || act == .run {
            let lean = push * 6, bend = max(-1, min(1, turnRate * 0.09))
            p.chest.x -= lean * 0.4; p.head.x -= lean; p.head.z -= abs(lean) * 0.3; p.hip.z -= max(0, -lean) * 0.6; p.earBack += max(0, push) * 0.5
            p.tail2.z -= push * 2; p.tail3.z -= push * 5; p.swing(bend * 0.8)
            p.headYaw += look; p.headRoll -= bend * 0.16; p.head.y += bend * 3; p.hip.y -= bend * 2
        }
        p.eyeOpen = Moves.open(act, s)
        if [.idle, .sit, .walk, .loading, .play].contains(act) {
            if time > blinkAt { p.eyeOpen = 0 }
        }
        if [.idle, .sit, .sleep, .walk, .loading, .play].contains(act) {
            // One ear flicks twice, the second time a little less.
            let n = (time - twitchAt) / 0.255
            if n > 0, n < 2 { p.flick = twitch * (n < 1 ? 0.24 : 0.13) * pow(sin(.pi * frac(n)), 3) }
        }
        return p
    }
    /// The left paw goes up and comes down. A cat turns a little while its paw is up, so that the paw can be seen from every side; which way depends on where it looks.
    private func tap(_ s: Float, _ way: Float) -> Pose {
        guard s < Self.contact else { var p = Moves.paw.at(s); p.splay = 1; return p }
        let a = frac(way / (2 * .pi)) * 360, far = a < 11 ? 1 : smooth((a - 225) / 90)
        var p = Pose.mix(Moves.paw.at(s), Moves.farPaw.at(s), far); p.splay = 1; return p
    }
    /// Standing still: it breathes, swings its tail, and now and then has a look to the side.
    private func stand(_ clock: Float) -> Pose {
        var p = Moves.idle.at(clock); let k = sin(.pi * clamp01((frac(clock / 4) - 0.41) / 0.41))
        p.headYaw += 0.082 * k * k; p.headRoll += 0.084 * k * k; return p
    }
    /// Turning on the spot: the feet of one diagonal stay where they are on the ground while the body turns over them, and the other two step ahead.
    /// step: how far it turns in one round of its feet. still: the part of the round a foot stands still.
    private func tread(_ p: inout Pose, step: Float, still: Float, _ k: Float) {
        let rounds = p.turn / step
        func place(_ foot: inout V3, _ toes: inout Float, _ late: Float, _ point: Float) {
            let u = frac(rounds + late), x = (u - still) / (1 - still), a = (x < 0 ? 1 - 2 * u / still : 2 * smooth(x) - 1) * step * still / 2 * k, up = x < 0 ? 0 : sin(.pi * x) * min(1, 2 * k)
            foot = V3(foot.x * cos(a) - foot.y * sin(a), foot.x * sin(a) + foot.y * cos(a), foot.z + 13.7 * up); toes -= point * pow(up, 2.6)
        }
        place(&p.fl, &p.flToes, 0, 1.5); place(&p.fr, &p.frToes, 0.5, 1.5); place(&p.hl, &p.hlToes, 0.46, 2); place(&p.hr, &p.hrToes, 0.96, 2)
    }
}

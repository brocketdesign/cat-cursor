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
        case .bothPaws: return 0.5
        case .fall: return 2.6
        case .purr: return 2.0
        case .stretch: return 1.3
        case .wake: return 0.9
        case .meow: return 1.1
        default: return nil
        }
    }
}

/// Joint positions in cat space: x forward, y left, z up, in units where a standing cat is about 100 tall.
/// Plain floats only, so the springs can walk over the memory.
struct Pose {
    var hip = V3(-17, 0, 33), chest = V3(11, 0, 34), head = V3(23, 0, 58)
    var fl = V3(13, 7, 5), fr = V3(13, -7, 5), hl = V3(-20, 7.5, 5), hr = V3(-20, -7.5, 5)
    var tailBase = V3(-11, 0, 7)
    var headYaw: Float = 0, headPitch: Float = 0.24, headRoll: Float = 0, earBack: Float = 0
    var tailUp: Float = 0.98, tailCurl: Float = 0.135, tailSide: Float = 0, tailSideCurl: Float = 0
    var rollX: Float = 0, rollY: Float = 0, lift: Float = 0, hipR: Float = 14.5
    var chestR: Float = 13.5, eyeOpen: Float = 1, mouth: Float = 0, tuck: Float = 0
    var squash: Float = 0, tailWave: Float = 0.1, slide: Float = 0, tailIn: Float = 0, cheekL: Float = 0, cheekR: Float = 0      // squash > 0 is tall and thin, < 0 is short and wide

    /// How fast each joint follows its target, and how much it swings past (1 = not at all). Loose parts swing most.
    static let speed: Pose = {
        var p = Pose(); let feet = V3(repeating: 1.5), one = V3(repeating: 1)
        p.hip = one; p.chest = one; p.head = one * 0.82; p.fl = feet; p.fr = feet; p.hl = feet; p.hr = feet; p.tailBase = one
        p.headYaw = 0.8; p.headPitch = 0.8; p.headRoll = 0.7; p.earBack = 0.95; p.tailUp = 0.55; p.tailCurl = 0.42; p.tailSide = 0.5; p.tailSideCurl = 0.4
        p.rollX = 0.8; p.rollY = 0.8; p.lift = 1; p.hipR = 1; p.chestR = 1; p.eyeOpen = 2; p.mouth = 1.4; p.tuck = 1.2; p.squash = 0.9; p.tailWave = 0.6; p.slide = 1; p.tailIn = 0.7; p.cheekL = 0.9; p.cheekR = 0.9
        return p
    }()
    static let calm: Pose = {
        var p = Pose(); let feet = V3(repeating: 1), body = V3(repeating: 0.68)
        p.hip = body; p.chest = body; p.head = V3(repeating: 0.55); p.fl = feet; p.fr = feet; p.hl = feet; p.hr = feet; p.tailBase = V3(repeating: 1)
        p.headYaw = 0.6; p.headPitch = 0.5; p.headRoll = 0.5; p.earBack = 0.35; p.tailUp = 0.75; p.tailCurl = 0.7; p.tailSide = 0.5; p.tailSideCurl = 0.55
        p.rollX = 0.8; p.rollY = 1; p.lift = 0.8; p.hipR = 0.6; p.chestR = 0.6; p.eyeOpen = 1; p.mouth = 0.7; p.tuck = 1; p.squash = 0.34; p.tailWave = 1; p.slide = 0.8; p.tailIn = 1; p.cheekL = 0.4; p.cheekR = 0.4
        return p
    }()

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
    var turnRate: Float = 0          // set by the follower: turning speed, and speeding up (+) or braking (-)
    var push: Float = 0
    var heading: Float = -2.3        // ground angle; 0 = right, -pi/2 = towards the viewer
    var phase: Float = 0             // walk cycle
    var gait: Float = 1.3            // cycles per second, set by the follower
    var held = false                 // button still down: keep the paw on the ground
    var rollAngle: Float = 0
    var rollSpeed: Float = 5
    var loudness: Float = 0.7
    private(set) var wind: Float = 0 // lifts a cape: 0 hangs, 1 flies straight back
    private var blinkAt: Float = 2, twitchAt: Float = 3
    var toys = Plaything.yarn        // what it may play with
    var kin: Rodent?                 // set for hamsters, rats and mice, which move in their own way (see "Rodents" below)
    private(set) var toy = Plaything.yarn, toyTime: Float = 0, toyShow: Float = 0      // the toy in use; it pops in, and shrinks away when play stops
    /// The wheel takes a rodent over the top once in ten times: rare enough to stay funny. (Only the tests change it.)
    static var flipEvery = 10
    private(set) var flips = false
    var aloft: Bool { act == .play && toy == .wheel && flips && t > 5.6 && t < 8 }      // not the moment to fall asleep
    /// A rodent makes its bed first. `nap` is how long it has really been asleep, below 0 while it still digs.
    static let digs: Float = 3
    var nap: Float { act != .sleep ? -1 : kin == nil ? t : t - Self.digs }
    private(set) var bedTime: Float = 0, bedShow: Float = 0      // the bedding it has heaped up, which goes when it gets up

    /// A rodent takes its time over a stretch.
    private var duration: Float? { kin != nil && act == .stretch ? 2.6 : act.duration }
    var finished: Bool { duration.map { t >= $0 } ?? false }

    func play(_ a: Act, restart: Bool = false) {
        guard a != act || restart else { return }
        // A kick of squash and stretch sells the change of move.
        switch (act, a) {
        case (.run, .idle), (.run, .walk), (.roll, _): motion.squash -= 2.6
        case (_, .run): motion.squash -= 1.6
        case (_, .sit), (_, .sleep): motion.squash -= 1.4
        case (_, .meow), (_, .purr): motion.squash += 1.8
        case (_, .bothPaws): motion.squash += 2.4
        case (_, .stretch), (_, .wake): motion.squash += 1
        default: break
        }
        act = a; t = 0
        if a == .play { toy = kin == nil ? toys.pick : toy == .wheel ? .walnut : .wheel; flips = toy == .wheel && Int.random(in: 0..<Self.flipEvery) == 0 }      // a rodent's two pastimes take turns
        if a == .roll { rollAngle = 0 }
    }
    func snap() { pose = target(); motion = Pose.still }
    func seek(_ x: Float) { t = x; toyTime = x; toyShow = act == .play ? 1 : 0; bedTime = x; bedShow = act == .sleep && kin != nil ? 1 : 0; time = x; phase = x * gait; rollAngle = x * rollSpeed; wind = act == .run ? 1 : act == .walk ? 0.45 : 0; snap() }

    func step(_ dt: Float) {
        time += dt
        if act == .play, toy.rodents != (kin != nil) { play(.play, restart: true) }      // changed into another animal while playing
        wind += ((act == .run ? 1 : act == .walk || act == .drag ? 0.45 : act == .fall ? 0.7 : 0) - wind) * (1 - exp(-7 * dt))
        let d = duration
        // While the button is held, freeze the tap at the moment of contact.
        if held, act == .leftPaw || act == .rightPaw || act == .bothPaws, t > 0.16 { t = 0.16 } else { t += dt }
        if let d, t > d { t = d }
        if act == .play { toyTime = t }
        toyShow += ((act == .play ? 1 : 0) - toyShow) * (1 - exp(-(act == .play ? 9 : 16) * dt))
        if act == .sleep, kin != nil { bedTime = t; bedShow = 1 } else { bedShow *= exp(-9 * dt) }
        phase = frac(phase + gait * (kin == nil ? 1 : act == .run ? 1.7 : act == .walk ? 1.9 : 1) * dt)      // short legs take more steps
        if act == .roll { rollAngle += rollSpeed * dt }
        if time > blinkAt + 0.16 { blinkAt = time + .random(in: 1.8...4.5) }
        if time > twitchAt + 0.25 { twitchAt = time + .random(in: 2.5...6) }
        let rate: Float
        switch act {
        case .leftPaw, .rightPaw, .bothPaws: rate = 46
        case .walk where kin != nil, .run where kin != nil, .play where toy == .wheel: rate = 52
        case .walk, .run, .drag, .roll: rate = 34
        case .sleep where kin != nil && nap < 0: rate = 40
        case .sleep, .sit, .loading: rate = 11
        case .play: rate = 24
        default: rate = 19
        }
        // Whole-body rotations wrap, so unwind them before blending back.
        let wheeling = act == .play && toy == .wheel      // the wheel may take it right round, without a stop at the top
        if act != .roll, abs(pose.rollY) > .pi { pose.rollY = wrapAngle(pose.rollY); if !wheeling { motion.rollY = 0 } }
        var goal = target(); if wheeling { goal.rollY = pose.rollY + wrapAngle(goal.rollY - pose.rollY) }
        let keepRoll = act == .roll
        Pose.spring(&pose, &motion, goal, rate, min(dt, 0.05))
        if keepRoll { pose.rollY = goal.rollY; motion.rollY = 0 }
        pose.squash = max(-0.22, min(0.2, pose.squash)); pose.eyeOpen = clamp01(pose.eyeOpen); pose.mouth = max(0, pose.mouth); pose.tuck = clamp01(pose.tuck)
        pose.earBack = max(-0.15, min(1, pose.earBack))
        if act != .roll { pose.tailUp = max(-0.35, pose.tailUp); pose.tailCurl = max(-0.12, pose.tailCurl) }
    }

    var eyes: EyeMode {
        switch act {
        case .sleep: return nap > 0.8 ? .closed : .open
        case .purr, .meow: return .happy
        case .sit where kin != nil && washing != nil: return .closed
        case .play where flips && t > 5.6 && t < 9.95: return t > 7.7 && t < 9.4 ? .dizzy : .open
        case .play: return toy.happy(t, pouches: kin?.pouches ?? true) ? .happy : .open
        case .fall: return .dizzy
        case .wake: return t < 0.55 ? .closed : .open
        case .stretch where kin != nil: return t > 1.0 && t < 2.0 ? .closed : .open
        case .stretch: return t > 0.35 && t < 0.95 ? .closed : .open
        default: return .open
        }
    }
    /// Extra turn on top of the heading (spinning, turning while purring).
    var spin: Float { turned + (toy == .wheel ? wrapAngle((cos(heading) <= 0 ? -2.85 : -0.3) - heading) * toyShow : toy == .walnut ? wrapAngle((cos(heading) <= 0 ? -1.68 : -1.46) - heading) * toyShow : 0) }      // a wheel is seen from the side, full cheeks from the front
    private var turned: Float {
        switch act {
        case .stretch where kin != nil: return (cos(heading) <= 0 ? -0.15 : 0.12) * smooth(t / 0.7) * (1 - smooth((t - 2.05) / 0.5))      // side on, so the long body shows
        case .sleep where kin != nil: return max(-0.9, min(0.9, wrapAngle(-.pi / 2 - heading))) * (smooth((t - 1.1) / 0.5) - smooth((t - 2.5) / 0.6))      // digs on two sides
        case .purr: return smooth(t / 2) * 2 * .pi
        case .fall: return smooth(t / 0.8) * 4 * .pi
        default: return 0
        }
    }

    private var viewSide: Float { cos(heading) <= 0 ? 1 : -1 }
    private func foot(_ p: Float, _ amp: Float, _ lift: Float) -> V3 {
        let p = frac(p)
        if p < 0.55 { return V3(amp * (1 - 2 * p / 0.55), 0, 0) }
        let q = (p - 0.55) / 0.45
        return V3(amp * (-1 + 2 * smooth(q)), 0, lift * sin(.pi * q))
    }

    private func target() -> Pose {
        var p = Pose()
        let breathe = sin(time * 2.4)
        switch act {
        case .idle, .purr, .meow, .leftPaw, .rightPaw, .bothPaws:
            if kin != nil { huddle(&p); break }
            p.head.z += breathe * 0.7; p.chest.z += breathe * 0.4
            p.tailUp += sin(time * 1.7) * 0.14; p.tailCurl += sin(time * 1.7 - 0.9) * 0.1; p.tailSide = sin(time * 1.1) * 0.3
        case .walk: walk(&p)
        case .run: run(&p)
        case .sit: sit(&p)
        case .play: if toy == .wheel { wheel(&p) } else if toy == .walnut { munch(&p) } else { toy.pose(&p, t) }
        case .loading:
            sit(&p)
            if kin != nil { nibble(&p); break }
            p.headRoll = sin(time * 2.6) * 0.2; p.head.y = -sin(time * 2.6) * 2.5
        case .sleep:
            if kin != nil { if nap < 0 { dig(&p) } else { curl(&p) } } else if t < 0.45 { sit(&p) } else { loaf(&p) }
        case .wake:
            if t < 0.12 { loaf(&p) } else if t < 0.65 { bow(&p); if kin != nil { yawn(&p, smooth((t - 0.12) / 0.2)) } }
        case .stretch where kin != nil: if t < 2.35 { sprawl(&p) }
        case .stretch: if t < 1.1 { bow(&p); p.tailUp += sin(time * 6) * 0.1 }
        case .drag:
            walk(&p)
            let hl = p.hl, hr = p.hr
            bow(&p)
            p.hl = hl; p.hr = hr
            p.hip = V3(-13, 0, 35); p.chest = V3(15, 0, 24); p.head = V3(25, 0, 41)
            p.fl = V3(32, 5, 7); p.fr = V3(32, -5, 7)
        case .roll:
            p.hip = V3(-6, 0, 21); p.chest = V3(6, 0, 23); p.head = V3(9, 0, 27); p.hipR = 18.5; p.chestR = 18
            p.fl = V3(12, 5, 11); p.fr = V3(12, -5, 11); p.hl = V3(3, 7, 7); p.hr = V3(3, -7, 7)
            p.headPitch = -0.7; p.earBack = 0.8; p.tuck = 1; p.tailBase = V3(-13, 0, -4); p.tailUp = -1.2; p.tailCurl = 0.62; p.tailWave = 0
            p.rollY = rollAngle
        case .fall:
            p.tailUp = 0.5
            if t < 0.8 {
                run(&p); p.head.z += 4
            } else if t < 2.15 {
                let k = sin(time * 9) * 1.5
                p.rollX = .pi * 0.9; p.lift = 2
                p.hip = V3(-16, 0, 33); p.chest = V3(12, 0, 34); p.head = V3(34, 0, 37); p.headPitch = -0.85; p.headYaw = 0.35 * viewSide
                p.fl = V3(14 + k, 8, 1); p.fr = V3(10 - k, -8, 1); p.hl = V3(-20 - k, 8, 1); p.hr = V3(-16 + k, -8, 1)
                p.tailUp = 0; p.tailCurl = 0.02
            } else { loaf(&p); p.head.z += 8 }
        }

        switch act {
        case .leftPaw, .rightPaw, .bothPaws:
            let both = act == .bothPaws, hit: Float = 0.07
            if t < hit {                                   // lift the paw
                let up = kin == nil ? V3(25, 0, 32) : V3(28, 0, 20)
                p.squash = 0.07
                if both { p.lift = 9; p.fl = up + V3(4, 6, -6); p.fr = up + V3(4, -6, -6); p.chest.z += 6; p.head += V3(0, 0, 5) }
                else {
                    p.chest += V3(0, 0, 4); p.head += V3(-2, 0, 4)
                    if act == .leftPaw { p.fl = up + V3(0, 7, 0) } else { p.fr = up + V3(0, -7, 0) }
                }
            } else if t < 0.3 {                            // and slap it down on the pointer
                p.chest = V3(16, 0, 26); p.head = V3(28, 0, 45); p.headPitch = 0.05
                if both || act == .leftPaw { p.fl = V3(32, 4, 5) }
                if both || act == .rightPaw { p.fr = V3(32, -4, 5) }
                p.tailUp = 1.5; p.squash = both ? -0.12 : -0.07
            }
        case .meow:
            let k = smooth(t / 0.12) * (1 - smooth((t - 0.8) / 0.25))
            p.squash = 0.07 * k; p.headPitch = 0.24 + 0.3 * k; p.head.z += 3 * k; p.mouth = k; p.earBack = 0.35 * k
            if kin != nil { p.chest.z += 9 * k; p.head.z += 8 * k }      // up from the huddle to speak
        case .purr:
            p.head.y = sin(time * 40) * 0.5; p.hip.y = -sin(time * 40) * 0.5; p.headPitch = 0.22
            let f = phase * 1
            p.fl += foot(f, 3, 4); p.hr += foot(f, 3, 4); p.fr += foot(f + 0.5, 3, 4); p.hl += foot(f + 0.5, 3, 4)
        default: break
        }

        // At rest, look towards the person at the screen, and keep the resting tail on the visible side.
        let look = wrapAngle(-.pi / 2 - heading)
        switch act {
        case .sit, .loading, .sleep: p.headYaw = max(-0.5, min(0.5, look)); p.tailSide *= viewSide; p.tailSideCurl *= viewSide
        case .idle: p.headYaw = max(-0.25, min(0.25, look))
        default: break
        }
        if kin != nil, act == .idle || act == .sit { p.headYaw += sin(time * 0.9) * 0.22 * (washing == nil ? 1 : 0) }      // always checking for danger
        if act == .idle || act == .walk || act == .run {
            let lean = push * 6, bend = max(-1, min(1, turnRate * 0.09))
            p.chest.x -= lean * 0.4; p.head.x -= lean; p.head.z -= abs(lean) * 0.3; p.hip.z -= max(0, -lean) * 0.6; p.earBack += max(0, push) * 0.5
            p.tailUp -= push * 0.12; p.tailSide -= bend * 0.8; p.tailSideCurl -= bend * 0.05
            p.headYaw += bend * 0.35; p.headRoll -= bend * 0.16; p.head.y += bend * 3; p.hip.y -= bend * 2
        }
        if [.idle, .sit, .walk, .loading, .play].contains(act) {
            if time > blinkAt { p.eyeOpen = 0 }
            if time > twitchAt { p.earBack += 0.3 }
        }
        return p
    }

    private func walk(_ p: inout Pose) {
        if kin != nil { scurry(&p, fast: false); return }
        let a: Float = 11, w = phase * 2 * .pi
        p.fl += foot(phase, a, 8); p.hr += foot(phase + 0.08, a, 7); p.fr += foot(phase + 0.5, a, 8); p.hl += foot(phase + 0.58, a, 7)
        let bob = sin(w * 2) * 1.6
        p.hip.z += bob; p.chest.z -= bob * 0.6; p.head.z -= bob * 0.5; p.head.x += sin(w * 2 + 0.6) * 0.9
        p.hip.y = sin(w) * 1.2; p.chest.y = -sin(w) * 1
        p.tailUp = 0.95 + sin(w * 2) * 0.07; p.tailSide = sin(w) * 0.32; p.tailCurl = 0.15; p.tailWave = 0.14; p.squash = sin(w * 2 + 0.5) * 0.022; p.headRoll = sin(w) * 0.045
    }
    private func run(_ p: inout Pose) {
        if kin != nil { scurry(&p, fast: true); return }
        let w = phase * 2 * .pi, s = sin(w), c = cos(w)
        p.hip = V3(-18 - s * 4, 0, 29 + c * 4); p.chest = V3(12 + s * 4, 0, 30 - c * 3); p.head = V3(27 + s * 3, 0, 50 - c * 2.5)
        p.lift = max(0, s) * 7
        p.fl = V3(14 + s * 20, 6, 5 + max(0, c) * 9); p.fr = V3(14 + sin(w - 0.5) * 20, -6, 5 + max(0, cos(w - 0.5)) * 9)
        p.hl = V3(-17 - s * 19, 6.5, 5 + max(0, -c) * 7); p.hr = V3(-17 - sin(w - 0.4) * 19, -6.5, 5 + max(0, -cos(w - 0.4)) * 7)
        p.squash = s * 0.05; p.tailUp = 0.6 + c * 0.2; p.tailCurl = 0.07 + s * 0.05; p.tailWave = 0.16; p.earBack = 0.35; p.hipR = 13.5; p.chestR = 12.5
    }
    private func sit(_ p: inout Pose) {
        if kin != nil { haunches(&p); return }
        let b = sin(time * 2.1)
        p.hip = V3(-8, 0, 17); p.chest = V3(4, 0, 38 + b * 0.5); p.head = V3(9, 0, 63 + b * 0.8); p.hipR = 18.5 + b * 0.2; p.chestR = 14.5
        p.fl = V3(12, 5, 5); p.fr = V3(12, -5, 5); p.hl = V3(5, 11, 5); p.hr = V3(5, -11, 5)
        p.tailBase = V3(-13, 0, -10); p.tailUp = -0.1; p.tailCurl = 0.07 + max(0, sin(time * 1.3)) * 0.09
        p.tailSide = 0.85 + sin(time * 0.9) * 0.12; p.tailSideCurl = 0.25 + sin(time * 0.9 - 0.8) * 0.07; p.tailWave = 0
    }
    private func loaf(_ p: inout Pose) {
        if kin != nil { curl(&p); return }
        let b = sin(time * 1.6)
        p.hip = V3(-12, 0, 15 + b * 0.5); p.chest = V3(6, 0, 14); p.head = V3(17, 3, 20 + b * 0.5); p.hipR = 16 + b * 0.5; p.chestR = 14
        p.fl = V3(14, 7, 5); p.fr = V3(14, -7, 5); p.hl = V3(-6, 11, 5); p.hr = V3(-6, -11, 5)
        p.headPitch = 0.1; p.headRoll = 0.13; p.tailBase = V3(-13, 0, -9); p.tailUp = 0; p.tailCurl = 0; p.tailSide = 1; p.tailSideCurl = 0.42; p.tailWave = 0
    }
    private func bow(_ p: inout Pose) {
        if kin != nil { reach(&p); return }
        p.hip = V3(-14, 0, 37); p.chest = V3(15, 0, 19); p.head = V3(24, 0, 34); p.headPitch = 0.2
        p.fl = V3(35, 6, 5); p.fr = V3(35, -6, 5); p.tailUp = 1.2; p.tailCurl = 0.1
    }

    // ---- Rodents
    // A cat stands tall, gallops and loafs. A rodent keeps low and never holds still: it huddles with its nose going, scurries on
    // quick little steps with a level back, sits up on its haunches to wash and to eat, and sleeps rolled up. The numbers are in
    // cat space like all the others; `rodent` in Rig.swift makes them low and round.

    /// Bursts of sniffing: how hard the nose is working now, and the quiver it gives the head.
    private var sniff: (on: Float, shake: Float) { let on = smooth(sin(time * 1.5) * 1.6 + 0.3); return (on, on * sin(time * 27)) }
    /// Washing its face: how far one stroke is, from the ears down to the nose. nil between washes.
    private var washing: Float? { let u = fmod(t, 7.5); return u > 1.3 && u < 4.1 ? frac((u - 1.3) / 0.4) : nil }

    private func huddle(_ p: inout Pose) {
        let n = sniff
        p.hip = V3(-13, 0, 31 + sin(time * 3.4) * 0.5); p.hipR = 16.2; p.chest = V3(8, 0, 26); p.head = V3(21, 0, 41 + n.on * 5 + n.shake * 1.8)
        p.fl = V3(16, 5, 5); p.fr = V3(16, -5, 5); p.hl = V3(-11, 9.5, 5); p.hr = V3(-11, -9.5, 5)
        p.headPitch = 0.02 + n.on * 0.16 + n.shake * 0.07; p.tailUp = 0.5; p.tailSide = 0.35 + sin(time * 0.8) * 0.15; p.tailSideCurl = 0.12; p.tailCurl = 0.05; p.tailWave = 0.03
    }
    private func scurry(_ p: inout Pose, fast: Bool, at step: Float? = nil) {
        let phase = step ?? self.phase
        let w = phase * 2 * .pi, a: Float = fast ? 15 : 6.5, up: Float = fast ? 9 : 4, s = sin(w)
        // Opposite legs together, like a wind-up toy. The back stays level and only the hips swing.
        p.fl = V3(15, 6, 5) + foot(phase, a, up); p.hr = V3(-14, -8.5, 5) + foot(phase + 0.04, a, up)
        p.fr = V3(15, -6, 5) + foot(phase + 0.5, a, up); p.hl = V3(-14, 8.5, 5) + foot(phase + 0.54, a, up)
        let bob = abs(s) * (fast ? 2.4 : 0.8) + (fast ? 3 : 0)
        p.hip = V3(fast ? -18 : -15, s * 2.2, 29 + bob); p.chest = V3(fast ? 13 : 10, -s * 1.2, 25 + bob); p.head = V3(fast ? 30 : 25, -s * 0.8, (fast ? 35 : 38) + bob)
        p.hipR = fast ? 14 : 15.4; p.chestR = fast ? 12.8 : 13.5
        p.headPitch = fast ? 0 : 0.03; p.headRoll = s * 0.03; p.earBack = fast ? 0.5 : 0.1
        p.tailUp = fast ? 1.4 : 0.8; p.tailCurl = 0.02; p.tailSide = -s * 0.22; p.tailSideCurl = s * 0.05; p.tailWave = 0.12
    }
    /// In the running wheel: runs flat out, stops dead, and hangs on while the wheel swings it up and back.
    private func wheel(_ p: inout Pose) {
        let w = Plaything.wheel(t, flip: flips), over = flips && t < 10 && w.clock > 5.6, r = Plaything.wheelSize(kin), g = w.swing + 0.1 * w.speed, mid = 6 + 5 * (kin?.length ?? 0) + 4 * (kin?.snout ?? 0)
        if w.speed > 0 { scurry(&p, fast: true, at: frac(w.run * r / 54)) }
        else if w.clock < 8 {
            p.hip = V3(-15, 0, 25); p.chest = V3(11, 0, 23); p.head = V3(26, 0, 36); p.earBack = 0.7; p.headPitch = 0.1; p.tailUp = 1.2; p.tailCurl = 0.03
            p.fl = V3(22, 9, 5); p.fr = V3(22, -9, 5); p.hl = V3(-19, 10, 5); p.hr = V3(-19, -10, 5)
            if over {      // eek
                let k = smooth((t - 5.7) / 0.3) * (1 - smooth((t - 7.1) / 0.4)); p.mouth = 0.9 * k; p.headPitch += 0.15 * k
                if t > 7.7 { huddle(&p); reel(&p) }
            }
        } else { huddle(&p); if over { reel(&p) } }
        for f in [\Pose.fl, \.fr, \.hl, \.hr] as [WritableKeyPath<Pose, V3>] { let x = p[keyPath: f].x - mid; p[keyPath: f].z += r - sqrt(max(0, r * r - x * x)) }      // the floor is round
        p.tailIn = 1; p.tailSide *= 0.4; p.tailSideCurl = 0; p.tailWave = 0.03      // a long tail goes up inside the wheel, not out through the rungs
        // The nose reaches further than the tail end, so it stands back a little to be in the middle.
        // Carried along the rim, turning about the axle. The body turns about its own middle, 23 up, so the rest is a shift.
        p.rollY = -g; p.slide = (r - 23) * sin(g) - mid * cos(g); p.lift = (r - 23) * (1 - cos(g)) - mid * sin(g)
    }
    /// Dizzy: the head goes round and the back end goes the other way, less and less. Then it shakes it off.
    private func reel(_ p: inout Pose) {
        let k = smooth((t - 7.7) / 0.3) * (1 - 0.6 * smooth((t - 8) / 1.4)) * (1 - smooth((t - 9.3) / 0.2)), g = (t - 7.7) * 7, off = smooth((t - 9.4) / 0.1) * (1 - smooth((t - 9.8) / 0.15))
        p.head += V3(3 * cos(g), 7 * sin(g), 2 * cos(g)) * k; p.chest.y += 3 * sin(g) * k; p.hip.y -= 3 * sin(g) * k; p.headRoll += 0.35 * sin(g + 0.6) * k; p.headPitch -= 0.1 * k; p.earBack = max(p.earBack, 0.7 * k)
        p.headRoll += sin(t * 48) * 0.3 * off; p.headYaw += cos(t * 48) * 0.2 * off
    }
    /// Making the bed: nose down, bottom up, both hands raking the bedding under the belly in turns. Then a little round, and again.
    private func dig(_ p: inout Pose) {
        let on = smooth((t - 0.2) / 0.15) * (1 - smooth((t - 1.1) / 0.15)) + smooth((t - 1.55) / 0.15) * (1 - smooth((t - 2.45) / 0.15)), w = t * 5.5, b = sin(w * 4 * .pi)
        huddle(&p); let step = foot(t * 3, 4, 3) * (1 - on), other = foot(t * 3 + 0.5, 4, 3) * (1 - on)
        p.hip += V3(-1, sin(w * 2 * .pi) * 1.6, 5) * on; p.chest += V3(3, 0, -5 + b * 0.8) * on; p.head += V3(4, 0, -15 + b * 1.6) * on; p.head.z -= 6 * (1 - on); p.headPitch = -0.12 - 0.2 * on; p.earBack = 0.3 * on
        p.fl += step + (V3(9, 0, 0) + foot(w, 10, 11)) * on; p.fr += other + (V3(9, 0, 0) + foot(w + 0.5, 10, 11)) * on; p.hl += other + V3(-3, 1, 0) * on; p.hr += step + V3(-3, -1, 0) * on
        p.tailUp = 0.5; p.tailWave = 0.06
    }
    /// Up on its haunches, hands in front of the chest: looks around, washes, looks around again.
    private func haunches(_ p: inout Pose) {
        let n = sniff, tall = washing == nil ? smooth(sin(time * 0.7) * 2) * 6 : 0
        p.hip = V3(-6, 0, 16); p.hipR = 18.6; p.chest = V3(1, 0, 38 + tall); p.chestR = 13.6; p.head = V3(8, 0, 62 + tall * 1.6 + n.shake * 1.6)
        p.headPitch = 0.16 + n.shake * 0.06; p.hl = V3(9, 9, 5); p.hr = V3(9, -9, 5); p.fl = V3(21, 4.5, 24 + tall * 0.7); p.fr = V3(21, -4.5, 24 + tall * 0.7)
        p.tailUp = 0.3; p.tailSide = 0.7 + sin(time * 0.7) * 0.12; p.tailSideCurl = 0.2; p.tailCurl = 0.02; p.tailWave = 0
        if let c = washing {
            let k = smooth(c), out = 8.5 - 5 * k, high = 47 - 16 * k
            p.fl = V3(24 + 3 * k, out, high); p.fr = V3(24 + 3 * k, -out, high)
            p.head.z -= 3; p.headPitch = -0.02 - 0.22 * sin(k * .pi); p.headRoll = sin(t * 2.2) * 0.12; p.earBack = 0.5
        }
    }
    /// Holds something small and gnaws at it.
    private func nibble(_ p: inout Pose) {
        let b = sin(time * 24)
        p.fl = V3(25, 3.4, 30 + b * 0.8); p.fr = V3(25, -3.4, 30 + b * 0.8); p.chest.z = 37; p.head = V3(8, 0, 59 + b * 1.6); p.headPitch = 0 + b * 0.05; p.headRoll = sin(time * 1.3) * 0.08
    }
    /// The walnut: sniffs at it, sits up with it, gnaws, stuffs it into a cheek and pats the bulge. A rat eats it up instead.
    private func munch(_ p: inout Pose) {
        let pouches = kin?.pouches ?? true, n = Plaything.walnut(t, pouches: pouches), u = n.u ?? 9, out = 7 * (kin?.snout ?? 0), b = sin(time * 24)
        p.cheekL = n.left; p.cheekR = n.right
        if u < 1.4 {                                        // nose to the nut, then both paws on it
            let k = smooth((u - 0.75) / 0.3); huddle(&p)
            p.head += V3(3, 0, -4) * k; p.headPitch -= 0.2; if k > 0 { p.fl = V3(16 + 17 * k, 5 + 2 * k, 5 + 3 * k); p.fr = V3(16 + 17 * k, -5 - 2 * k, 5 + 3 * k) }
            return
        }
        p.hip = V3(-6, 0, 16); p.hipR = 18.6; p.chest = V3(1, 0, 37); p.chestR = 13.6; p.head = V3(8, 0, 60); p.headPitch = 0.1; p.hl = V3(9, 9, 5); p.hr = V3(9, -9, 5)
        let grip = 9 - 6 * (1 - n.size); p.fl = V3(23 + out, grip, 23); p.fr = V3(23 + out, -grip, 23); p.tailUp = 0.3; p.tailSide = 0.7 + sin(time * 0.7) * 0.12; p.tailSideCurl = 0.2; p.tailCurl = 0.02; p.tailWave = 0
        if n.gnaw { p.head.z += b * 1.6 - 1.5; p.headPitch = -0.04 + b * 0.05; p.fl.z += 2 + b * 0.8; p.fr.z += 2 + b * 0.8 }
        else if pouches, u > 4.65, u < 5.3 {                         // in it goes
            let k = n.stuffed; p.mouth = 1.6 * smooth((u - 4.6) / 0.15) * (1 - smooth((u - 5.05) / 0.2)); p.head.z += 2; p.headPitch = 0.2; p.fl += V3(1, -4.5 * k, 6 * k); p.fr += V3(1, 4.5 * k, 6 * k)
        } else if !pouches, u > 9.4, n.u != nil {              // the last bit
            let k = n.stuffed; p.mouth = 0.7 * sin(k * .pi); p.headPitch = 0.12; p.fl += V3(1, -4 * k, 5 * k); p.fr += V3(1, 4 * k, 5 * k)
        } else if n.u == nil {
            p.fl = V3(20 + out, 5, 22); p.fr = V3(20 + out, -5, 22); p.headRoll = sin(time * 3) * 0.1; p.headPitch = 0.16
            if n.chew { p.head.z += sin(time * 15) * 1.1; p.headRoll *= 0.4 }
        }
    }
    private func curl(_ p: inout Pose) {
        let b = sin(time * 1.9)
        p.hip = V3(-8, 0, 16 + b * 0.6); p.hipR = 17 + b * 0.5; p.chest = V3(5, 1, 15); p.chestR = 14.5; p.head = V3(15, 5, 15 + b * 0.4)
        p.fl = V3(13, 6, 5); p.fr = V3(13, -4, 5); p.hl = V3(0, 10, 5); p.hr = V3(0, -10, 5)
        p.headPitch = -0.22; p.headRoll = 0.22; p.earBack = 0.7; p.tailUp = 0; p.tailCurl = 0; p.tailSide = 1.1; p.tailSideCurl = 0.42; p.tailWave = 0
    }
    /// Head thrown back, mouth as wide as it goes, front teeth out.
    private func yawn(_ p: inout Pose, _ k: Float) {
        p.mouth = 2.1 * k; p.headPitch += 0.42 * k; p.head += V3(-3, 0, 13) * k; p.chest.z += 5 * k; p.earBack = 0.8 * k; p.headRoll += sin(time * 22) * 0.02 * k
    }
    /// The real stretch: belly on the floor, body drawn out long, back feet trailing, and one arm reaching out in front. It yawns halfway.
    /// The arm is no longer than the one it stands on: the reach comes from the body leaning out behind it.
    private func sprawl(_ p: inout Pose) {
        let k = smooth(t / 0.7), arm = smooth((t - 0.25) / 0.5) * (1 - smooth((t - 2.1) / 0.25)), wide = smooth((t - 0.9) / 0.3) * (1 - smooth((t - 1.75) / 0.3)), shiver = sin(time * 30) * 0.5 * arm
        p.hip = V3(-20 - 20 * k, 0, 17); p.hipR = 14 - 3 * k; p.chest = V3(12, 0, 21); p.chestR = 11.8; p.head = V3(25 - 7 * k, -2 * arm, 47 + 6 * k); p.headYaw = (cos(heading) <= 0 ? 0.22 : -0.15) * arm; p.headRoll = -0.1 * arm; p.headPitch = 0.16
        p.fr = V3(20, -8, 5); p.fl = V3(20, 7, 5) + V3(18, 13, 15 + shiver) * arm; p.hl = V3(-31 - 23 * k, 8, 5); p.hr = V3(-31 - 23 * k, -8, 5)
        p.tailUp = 0.3; p.tailCurl = 0.02; p.tailWave = 0.02; p.tailSide = 0.9 * k; p.tailSideCurl = 0.16 * k; p.earBack = 0.3 * k      // the tail curves round, or a long one would leave the picture
        p.mouth = 2.1 * wide; p.headPitch += 0.34 * wide; p.head += V3(-2, 0, 7) * wide; p.earBack += 0.4 * wide
    }
    /// Low and long, for waking up and for being dragged.
    private func reach(_ p: inout Pose) {
        p.hip = V3(-17, 0, 26); p.hipR = 13.6; p.chest = V3(14, 0, 22); p.chestR = 12.6; p.head = V3(29, 0, 38); p.headPitch = 0.3
        p.fl = V3(33, 6, 5); p.fr = V3(33, -6, 5); p.hl = V3(-27, 8, 5); p.hr = V3(-27, -8, 5); p.tailUp = 1.6; p.tailCurl = 0.04
    }
}

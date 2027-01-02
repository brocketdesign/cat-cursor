import Foundation
import simd

/// The bird. It stands on two legs, has wings and a beak, and so it has its own body and its own version of every move. The same as Bird.cs on Windows.
extension Animator {
    private func perch(_ p: inout Pose) {
        let b = sin(time * 2.1)
        p.hip = V3(-7, 0, 18); p.chest = V3(1, 0, 32 + b * 0.4); p.head = V3(6, 0, 55 + b * 0.7); p.hipR = 16 + b * 0.2; p.chestR = 15.2
        p.fl = V3(6, 6.5, 3); p.fr = V3(6, -6.5, 3); p.tailBase = V3(-10, 0, -2); p.tailUp = -0.24; p.headPitch = 0.26
    }
    private func ball(_ p: inout Pose) {    // fluffed up, head between the shoulders
        let b = sin(time * 1.6)
        p.hip = V3(-6, 0, 16); p.chest = V3(1, 0, 21 + b * 0.5); p.head = V3(8, 0, 38 + b * 0.9); p.hipR = 17 + b * 0.5; p.chestR = 17 + b * 0.4
        p.fl = V3(7, 6, 3); p.fr = V3(7, -6, 3); p.tailBase = V3(-11, 0, -3); p.tailUp = -0.16; p.headPitch = -0.12; p.headRoll = 0.16; p.earBack = 0
    }
    private func fly(_ p: inout Pose, _ beat: Float) {
        p.hip = V3(-13, 0, 26); p.chest = V3(6, 0, 32); p.head = V3(20, 0, 48); p.hipR = 12.5; p.chestR = 13.5; p.headPitch = 0.08
        p.fl = V3(-9, 5, 14); p.fr = V3(-9, -5, 14); p.tailUp = 0.02 - cos(beat) * 0.12; p.earBack = 0.6
        p.wing = 1; p.flap = sin(beat); p.lift = 17 - cos(beat + 0.5) * 3.5; p.squash = -cos(beat) * 0.03
    }
    private func onItsBack(_ p: inout Pose, _ kick: Float) {
        p.rollX = .pi * 0.92; p.lift = 2; p.hip = V3(-13, 0, 31); p.chest = V3(6, 0, 32); p.head = V3(26, 0, 36); p.headPitch = -0.7; p.headYaw = 0.35 * viewSide
        p.fl = V3(1 + kick, 7, 3); p.fr = V3(-3 - kick, -7, 3); p.tailUp = 0.02; p.wing = 0.75; p.flap = 0.12
    }
    /// Beak down on whatever is at (x, y) on the ground.
    private func peck(_ p: inout Pose, _ x: Float, _ y: Float = 0, _ z: Float = 4) {
        p.chest = V3(x - 22, y * 0.3, 27); p.hip = V3(x - 38, 0, 28); p.head = V3(x - 13, y * 0.8, z + 23); p.headPitch = -0.62; p.tailUp = 0.12; p.tailBase = V3(-10, 0, 2)
    }

    func birdMove(_ p: inout Pose) {
        p.hip = V3(-8, 0, 24); p.chest = V3(2, 0, 36); p.head = V3(9, 0, 58); p.hipR = 14.5; p.chestR = 15; p.headPitch = 0.28
        p.fl = V3(3, 6.5, 3); p.fr = V3(3, -6.5, 3); p.tailBase = V3(-9, 0, -1); p.tailUp = -0.34; p.tailCurl = 0; p.tailWave = 0
        let w: Float = phase * 2 * .pi, breathe: Float = sin(time * 2.4)
        // Every few seconds the head tips to one side, the way parrots look at things.
        let one: Float = smooth(sin(time * 0.83) * 4 - 2.2), other: Float = smooth(-sin(time * 0.83 + 0.9) * 4 - 2.4), look = one - other
        switch act {
        case .idle:
            p.head.z += breathe * 0.7; p.chest.z += breathe * 0.4; p.headRoll = look * 0.34; p.head.y = -look * 2; p.tailUp += sin(time * 3.4) * 0.05; p.tailSide = sin(time * 1.1) * 0.1
        case .walk:         // a waddle: the body rocks over the standing foot, the head nods at every step
            p.fl += foot(phase, 9, 7); p.fr += foot(phase + 0.5, 9, 7)
            let up: Float = abs(cos(w)) * 1.8 - 1
            p.rollX = -sin(w + 0.6) * 0.075; p.hip.z += up; p.chest.z += up
            p.head.x += 2 + sin(w * 2 + 0.4) * 3.2; p.head.z += cos(w * 2) * 1.4; p.tailSide = sin(w) * 0.26; p.tailUp = -0.28 + sin(w * 2) * 0.06; p.squash = sin(w * 2 + 0.5) * 0.02
        case .run: fly(&p, w * 2)
        case .sit: perch(&p); p.headRoll = look * 0.4; p.head.y = -look * 2.5
            let u = fmod(t, 11)
            if u > 2.2, u < 7.8 {           // a fry, held in one foot and nibbled from the top
                let k = (u - 2.2) / 5.6, bite = sin(t * 13)
                p.snack = 1 - 0.72 * k; p.fl = V3(26, 3, 18 + 15 * k); p.head = V3(12, 1, 54 + bite * 0.7); p.chest.x += 3; p.headPitch = -0.16 + bite * 0.07; p.headRoll = -0.1; p.mouth = 0.22 + 0.2 * bite; p.hip.y = -1.5; p.chest.y = -1
            }
        case .loading:      // "hm?" one way, "hm?" the other
            perch(&p); let tip: Float = max(-1, min(1, sin(time * 2.6) * 1.8)); p.headRoll = tip * 0.46; p.head.y = -tip * 3.5; p.head.z += 1.5 - abs(tip) * 1.5
        case .sleep: if t < 0.45 { perch(&p) } else { ball(&p) }
        case .wake:         // shakes its feathers into place
            if t < 0.12 { ball(&p) } else if t < 0.65 { perch(&p); p.headRoll = sin(time * 40) * 0.42; p.hipR = 17.5; p.chestR = 17; p.wing = 0.24; p.flap = 0.2 + sin(time * 40) * 0.5; p.tailSide = sin(time * 40 + 1) * 0.35 }
        case .stretch:      // both wings right up, then a bow
            if t < 1.1 { p.hip = V3(-12, 0, 28); p.chest = V3(6, 0, 31); p.head = V3(18, 0, 46); p.headPitch = 0.05; p.tailUp = 0.05; p.wing = 1; p.flap = 1.05 + sin(time * 9) * 0.05 }
        case .drag:         // holds on with its beak and is pulled along
            peck(&p, 33); p.fl += foot(phase, 8, 6); p.fr += foot(phase + 0.5, 8, 6); p.fl.x -= 5; p.fr.x -= 5; p.head.y = sin(w) * 1.5; p.headRoll = sin(w) * 0.12; p.hip.y = -sin(w) * 1.5
            p.wing = 0.5; p.flap = 0.35 + sin(w * 2) * 0.5
        case .roll:
            p.hip = V3(-4, 0, 21); p.chest = V3(5, 0, 23); p.head = V3(8, 0, 28); p.hipR = 18; p.chestR = 17.5; p.fl = V3(10, 5, 10); p.fr = V3(10, -5, 10)
            p.headPitch = -0.7; p.tuck = 1; p.tailBase = V3(-12, 0, -4); p.tailUp = -1.15; p.rollY = rollAngle
        case .fall:
            if t < 0.8 { fly(&p, time * 34); p.lift = 10 } else if t < 2.15 { onItsBack(&p, sin(time * 9) * 2.5) } else { ball(&p) }
        case .leftPaw:      // a peck
            if t < 0.07 { p.squash = 0.07; p.head = V3(3, 0, 62); p.headPitch = 0.3; p.chest = V3(0, 0, 38) }
            else if t < 0.3 { peck(&p, 33); p.squash = -0.05 }
        case .rightPaw:     // reaches out with one foot, wings out for balance
            p.wing = 0.4; p.flap = 0.3
            if t < 0.07 { p.squash = 0.06; p.fr = V3(18, -7, 26); p.chest.x -= 2; p.head.x -= 2 }
            else if t < 0.3 { p.hip = V3(1, 0, 22); p.chest = V3(13, 0, 32); p.head = V3(22, 0, 52); p.headPitch = -0.15; p.fl.x = 8; p.fr = V3(31, -3, 4); p.squash = -0.05; p.tailUp = -0.1 }
            else { p.wing = 0; p.flap = 0 }
        case .bothPaws:     // jumps on it
            if t < 0.07 { p.squash = 0.09; p.lift = 15; p.fl = V3(16, 6, 12); p.fr = V3(16, -6, 12); p.wing = 1; p.flap = 1; p.head.z += 3 }
            else if t < 0.3 { p.hip = V3(6, 0, 20); p.chest = V3(15, 0, 32); p.head = V3(22, 0, 53); p.fl = V3(29, 6, 3); p.fr = V3(29, -6, 3); p.wing = 0.9; p.flap = -0.45; p.squash = -0.12; p.tailUp = 0 }
        case .meow:
            let k: Float = smooth(t / 0.12) * (1 - smooth((t - 0.8) / 0.25))
            p.squash = 0.07 * k; p.headPitch = 0.2 + 0.2 * k; p.head += V3(3 * k, 0, 4 * k); p.mouth = k * (0.82 + 0.18 * sin(time * 26)); p.earBack = -0.15 * k; p.tailUp += 0.2 * k; p.wing = 0.85 * k; p.flap = (0.55 + 0.3 * sin(time * 24)) * k
        case .purr:         // a little dance
            let s: Float = sin(time * 7), b = abs(s); p.fl += V3(0, 0, max(0, s) * 6); p.fr += V3(0, 0, max(0, -s) * 6)
            p.head.z += b * 5 - 3; p.chest.z += b * 2; p.rollX = s * 0.08; p.headRoll = -s * 0.2; p.wing = 0.38; p.flap = 0.2 + 0.35 * sin(time * 28); p.tailSide = sin(time * 14) * 0.2
        case .play: birdPlay(&p)
        }
    }

    private func birdPlay(_ p: inout Pose) {
        let at = toy.spot(t).p, y = at.y, z = at.z
        switch toy {
        case .mouse:
            let u = fmod(t, 5.6)
            if u < 2.8 {            // ducks and follows it with its eyes
                let eager: Float = u > 1.7 ? 1 : 0.3
                p.hip = V3(-10, sin(t * 15) * 2 * eager, 25); p.chest = V3(3, 0, 28); p.head = V3(14, y * 0.25, 44); p.headPitch = -0.12; p.headYaw = y * 0.034; p.headRoll = y * 0.012; p.tailSide = sin(t * 15) * 0.25 * eager; p.tailUp = -0.05
                p.wing = u > 1.7 ? 0.22 : 0; p.flap = 0.2 + sin(t * 30) * 0.3
            } else if u < 3.1 {
                let k = (u - 2.8) / 0.3
                p.lift = 18 * sin(k * .pi); p.hip = V3(4, 0, 24); p.chest = V3(14, 0, 34); p.head = V3(23, 0, 54); p.headPitch = -0.2; p.fl = V3(30, 5, 12); p.fr = V3(22, -6, 10); p.wing = 1; p.flap = 1 - 1.6 * k
            } else if u < 4.6 {     // one foot on it, and pecks at it
                let b = sin(t * 12)
                p.hip = V3(8, 0, 23); p.chest = V3(18, 0, 31); p.head = V3(26, 0, 42 + b * 4); p.headPitch = -0.45 + b * 0.14; p.fl = V3(42, 4, 8); p.fr = V3(16, -7, 3); p.tailUp = 0; p.squash = u < 3.25 ? -0.1 : 0; p.wing = 0.35; p.flap = 0.3 + sin(t * 24) * 0.25
            } else { p.headRoll = 0.4; p.head.y = -2; p.headPitch = -0.05 }     // where did it go?
        case .feather:
            let c = t / 0.7, q = frac(c), jump = Int(c) % 4 == 3
            p.hip = V3(-4, 0, 22); p.chest = V3(5, 0, 35); p.head = V3(9, y * 0.2, 57); p.headYaw = y * 0.03; p.headPitch = 0.12 + (z - 47) * 0.02; p.headRoll = y * 0.012
            if jump && q < 0.65 { let k = sin(q / 0.65 * .pi); p.lift = 14 * k; p.wing = 1; p.flap = sin(t * 34); p.fl = V3(6, 6, 6); p.fr = V3(6, -6, 6); p.head.x += 5 * k; p.mouth = 0.8 * k }
            else if q < 0.4 { let k = sin(q / 0.4 * .pi); p.head += V3(8 * k, y * 0.2 * k, (z - 47) * 0.3 * k); p.mouth = 0.8 * k }       // snaps at it
        case .fish:
            let u = fmod(t, 6.4)
            if u < 2.1 {
                let q = frac(u / 0.7)
                if q > 0.86 || q < 0.12 { peck(&p, 38, 0, 10) }
                else { p.chest.x += 4; p.hip.x += 4; p.head = V3(16, 0, 50 + (z - 6) * 0.3); p.headPitch = -0.3 + (z - 6) * 0.025; p.headRoll = Int(u / 0.7) % 2 == 0 ? 0.25 : -0.25 }
                p.fl.x += 5; p.fr.x += 5
            } else if u < 5.4 { let k = sin(t * 15) * 4; onItsBack(&p, k); p.fl = V3(5 + k, 6, 0); p.fr = V3(-7 - k, -6, 0) }       // juggles it with its feet
            else { p.head = V3(14, 0, 52); p.headPitch = -0.25 }
        default:                    // heads the ball from side to side
            let q = frac(t / 0.75), high = Int(t / 0.75) % 5 == 4, side: Float = y * 0.35; p.fl.x += 6; p.fr.x += 6
            if q > 0.84 || q < 0.1 { peck(&p, 36, y, 9) }
            else {
                p.hip = V3(-3, 0, 23); p.chest = V3(8, side * 0.5, 33); p.head = V3(17, side, 51); p.headPitch = -0.2; p.headYaw = y * 0.035; p.headRoll = -y * 0.014
                if high { p.head.z += (z - 8) * 0.15; p.headPitch += (z - 8) * 0.022; p.wing = 0.7; p.flap = 0.4 + 0.5 * sin(t * 30) }
            }
            p.chest.y = side * 0.5; p.hip.y = side * 0.3; p.fl.y += side * 0.4; p.fr.y += side * 0.4
        }
    }
}

/// Adds the bird's bones to a frame. `add` and `flat` are the rig's own; F, L, U is the head's direction, hs its size.
struct BirdRig {
    typealias Add = (_ a: V3, _ ra: Float, _ b: V3, _ rb: Float, _ part: Part, _ k: Float, _ up: V3, _ t0: Float, _ t1: Float, _ side: Float) -> Void
    let pose: Pose, s: Style, F: V3, L: V3, U: V3, hs: Float, rolling: Bool, add: Add, flat: (V3) -> V2
    func H(_ f: Float, _ l: Float, _ u: Float) -> V3 { pose.head + (F * f + L * l + U * u) * hs }
    var beakTip: V3 { H(18, 0, -12) }

    func head() {
        let open = clamp01(pose.mouth), e = s.ears
        // A big hooked upper half, and a small lower one that drops when it calls.
        let a = H(12.5, 0, 1.5), b = H(19.5, 0, 0.5 + open * 1.5), c = H(21.5, 0, -5.5 + open * 1.5), d = H(19.5, 0, -10.5 + open * 2)
        if open > 0.05 { add(H(12, 0, -5 - 2 * open), 4.6 * hs, H(18, 0, -5 - 4 * open), 2.4 * hs, .tongue, 1, U, 0, 1, 0) }
        add(H(11, 0, -5 - 4.5 * open), (3.2 + 1.4 * open) * hs, H(14.5 + open, 0, -6 - 10 * open), (1.6 + open) * hs, .beak, 1, U, 0.75, 0.85, 0)
        add(a, 6.3 * hs, b, 5.2 * hs, .beak, 1.5, U, 0, 0.35, 0); add(b, 5.2 * hs, c, 3.4 * hs, .beak, 1.5, U, 0.35, 0.7, 0); add(c, 3.4 * hs, d, 1.2 * hs, .beak, 1.5, U, 0.7, 1, 0)
        // Three soft feathers at the back of the crown. They lie flat, and stand up when it calls.
        if s.accessory == .santa { return }     // under a hat there is no room for them
        let up = clamp01(0.12 - pose.earBack * 5 + (e - 1) * 0.8)
        for i in [Float(-1), 0, 1] {
            let back: Float = -12 - (4 - 2 * up) * e, high: Float = 11 + (3 + 15 * up - abs(i) * 4 * up) * e
            add(H(-4, i * 3, 13), 4.5, H(back, i * 5.5, high), 1.8, .ear, 5, F, 0, 1, i)
        }
    }

    private func leg(_ root: V3, _ foot: V3, _ side: Float, _ slim: Float) -> [V2] {
        let z = V3(0, 0, 1), ankle = foot + V3(-1.5, 0, 3.5), knee = simd_mix(root, ankle, V3(repeating: 0.5)) + V3(1.5, side * 0.8, 0)
        add(root, 7.5 * slim, knee, 5, .foreleg, 4, z, 0, 0.5, 0); add(knee, 3.4, ankle, 2.7, .forelow, 1, z, 0.5, 1, 0)
        for y in [Float(1), -1] { add(ankle, 2.7, foot + V3(6.5, y * 3.4, 0), 2.5, .paw, 1, z, 0, 1, 0) }
        add(ankle, 2.6, foot + V3(-5.5, side * 1.5, 0), 2.2, .paw, 1, z, 0, 1, 0)
        return [flat(root), flat(knee), flat(ankle), flat(foot + V3(6.5, 0, 0))]
    }

    func body(_ hr: Float, _ cr: Float) -> [[V2]] {
        let hips = simd_mix(pose.hip, pose.chest, V3(repeating: 0.35)), slim = min(1, s.chub)
        var bones = [leg(hips + V3(1, 6.5 * slim, -5), pose.fl, 1, slim), leg(hips + V3(1, -6.5 * slim, -5), pose.fr, -1, slim)]
        if pose.snack > 0.05 { let hold = pose.fl + V3(4.5, -1, 0); add(hold + V3(1, 0, -8), 3, hold + V3(0, 0, -4 + 22 * pose.snack), 3, .snack, 0, V3(0, 0, 1), 0, 1, 0) }

        // Wings: an arm with five feathers. Folded they lie along the side, open they fan out and beat.
        let w = smooth(pose.wing), ang = pose.flap * 0.85 + 0.15, lag = pose.flap * 1.05 + 0.12, bend = ang * 0.55 + lag * 0.45
        let axis = simd_normalize(pose.hip - pose.chest); var back = V3(axis.z, 0, -axis.x); if back.z < 0 { back = back * -1 }
        func m(_ a: V3, _ b: V3, _ t: Float) -> V3 { a + (b - a) * t }
        for side in [Float(1), -1] {
            func out(_ r: Float, _ a: Float, _ x: Float) -> V3 { V3(x, side * cos(a) * r, sin(a) * r) }
            let shoulder = pose.chest + back * 3 + V3(0, side * (cr - 4), 0)
            let wristIn = shoulder + axis * 10 + V3(0, side * 1.8, 0) - back * 1.5, wristOut = shoulder + out(19, ang, 3), wrist = m(wristIn, wristOut, w)
            add(shoulder, 8 - 1.5 * w, wrist, 8 - 3.2 * w, .wing, 3, back, 0, 0.3, 0)
            for i in 0..<5 {
                let n = Float(i), k = n / 4, a: Float = 0.2 + 1.25 * k, reach: Float = 29 - 9 * k      // 0 is the long one at the wing tip
                let from = m(m(wrist, shoulder, k * 0.35), m(wrist, shoulder, k * 0.9), w)
                let sideways: Float = side * (1.5 - (1 - k) * 4.5)
                let folded = shoulder + axis * (33 - 4 * n) + V3(0, sideways, 0) + back * (4.5 - 3.2 * n)
                let open = from + out(cos(a) * reach, bend, -sin(a) * reach)
                add(from, 7 - 1.8 * w, m(folded, open, w), 2.8 + 0.9 * w, .wing, 1.5, back, 0.3, 1, 1 + n)
            }
            bones.append([flat(shoulder), flat(wrist), flat(m(shoulder + axis * 32, wrist + out(28, ang, -5), w))])
        }
        return bones
    }

    /// Long narrow feathers that spread a little when the wings open.
    func tail() -> [V2] {
        let b = pose.hip + pose.tailBase, len: Float = 40 * s.tail * (1 - pose.tuck * 0.6), up = V3(0.3, 0, 1); var bones: [V2] = []
        let fan: Float = 0.07 + 0.13 * smooth(pose.wing) + 0.11 * (s.fluff - 1), full: Float = 1.2 * (s.fluff - 1)
        for i in [4, 3, 2, 1, 0] {
            let n = Float((i + 1) / 2), y: Float = i == 0 ? 0 : i % 2 == 1 ? 1 : -1, sd = pose.tailSide + y * n * fan, el = pose.tailUp - n * 0.03, r = len * (1 - 0.17 * n)
            var tip = b + V3(-cos(el) * cos(sd), cos(el) * sin(sd), sin(el)) * r + V3(0, y * n * 1.5, 0); if !rolling { tip.z = max(tip.z, 3.5) }
            let mid = b + (tip - b) * 0.55
            add(b, 6, mid, 4.6 + full, .tail, i == 0 ? 6 : 2, up, 0, 0.55, 1 + n); add(mid, 4.6 + full, tip, 2.4 + full * 0.7, .tail, 1.5, up, 0.55, 1, 1 + n)
            if i == 0 { bones = [flat(mid), flat(tip)] }
        }
        return bones
    }
}

import Foundation
import simd

/// Canvas: 240 x 220 units, ground point of the cat at (120, 58), y up.
let canvasW: Float = 240, canvasH: Float = 220
let originU = V2(120, 58)
let camS: Float = 0.3746, camC: Float = 0.9272      // the camera looks down 22 degrees

struct Prim {               // one rounded bone, already projected to the screen
    var a: SIMD4<Float>     // x, y, depth, radius
    var b: SIMD4<Float>
    var low: SIMD4<Float>   // how high both ends are above the ground, and how flat they are
    var up: SIMD4<Float>    // "back of the cat" direction in view space, w = blend softness, below 0 if it blends only with the bone before it
    var info: SIMD4<Float>  // part, t0, t1, limb
}
struct Uniforms {
    var view = SIMD4<Float>()       // px per unit, height px, prim count, time
    var headC = SIMD4<Float>(), headF = SIMD4<Float>(), headL = SIMD4<Float>(), headU = SIMD4<Float>()      // headU.w: whether colours meet in hard edges on it
    var fur = SIMD4<Float>(), fur2 = SIMD4<Float>(), eye = SIMD4<Float>(), pupil = SIMD4<Float>(), outline = SIMD4<Float>()
    var line = SIMD4<Float>(), inner = SIMD4<Float>(), acc = SIMD4<Float>()
    var p1 = SIMD4<Float>()         // pattern, outline width, eye mode, eye open
    var p2 = SIMD4<Float>()         // mouth, spinner (-1 = none), nose, eye size
    var p3 = SIMD4<Float>()         // shadow alpha, pupil size, animal, unused
    var eyes = SIMD4<Float>(), spot = SIMD4<Float>()       // the point between them, their size and how far out they are; the angles by which they look to the side and up, and whether it is the cat
    var skull = SIMD4<Float>()      // the head as one ball: x, y, depth, radius
}
enum Part: Float { case body = 0, neck, head, foreleg, forelow, hindleg, hindlow, paw, ear, tail, acc, white, muzzle }

/// The parts whose bones melt into one shape. Each gets a thin line along its edge where it stands in front of another.
enum Limb: Float { case body = 0, head, leftEar, rightEar, leftFore, rightFore, leftHind, rightHind, tail, bib, extra, web }

/// The cat's shape: on the head in head units, everything else in units of the whole cat.
enum Fit {
    // The body is a tube over three points that gets thicker the shorter it is; the neck gets thinner and ends in the middle of the skull.
    static let bodyR: Float = 16.18, bodyLong: Float = 34.3, bodyLeast: Float = 15.7, neck: Float = 0.672, neckTip: Float = 0.15, bibR: Float = 12.9
    // Its throat, from the front of the chest up under the chin. That is never seen on the outline, but it hides the line under the chin.
    static let throatF: Float = 4, throatR: Float = 15, chinF: Float = 4.6, chinU: Float = -9.2, chinR: Float = 9.1
    // The head is a ball, made wider by the cheeks. F is forward, L to the side, U up, R the radius.
    static let skullF: Float = 0.606, skullU: Float = -2.43, ballF: Float = 0.542, ballL: Float = 2.21, ballU: Float = -2.19, ballR: Float = 17.28, cheekF: Float = 0.709, cheekL: Float = 6.17, cheekU: Float = -1.55, cheekR: Float = 15.54
    // An ear stands on the head: where and how long; and in equal steps from its root to its tip how thick it is and how far apart its two strands are.
    static let earF: Float = 2.51, earL: Float = 12, earU: Float = 8.95, earLong: Float = 21.7, earLean: Float = 0.05, earIn: Float = 0.033, earSoft: Float = 4.4
    static let earR: [Float] = [7.06, 6.55, 6.03, 5.5, 4.92, 4.26, 3.56, 2.85, 2.08, 1.2, 0.25], earW: [Float] = [2.44, 2.58, 2.59, 2.5, 2.37, 2.27, 2.13, 1.98, 1.77, 1.38, 0.49]
    // An eye is a flat ring: how far forward, up and out it is, how large, and by what angles it looks to its side and up.
    static let eyeF: Float = 16.2, eyeU: Float = -3.8, eyeOut: Float = 8.18, eyeSize: Float = 5.2, eyeSide: Float = 0.3455, eyeTilt: Float = 0.1376
    // Legs: from the shoulder or hip over the knee and the heel to the toes, and how round the bends at the knee and the heel are.
    static let foreRoot: Float = 8.049, foreKnee: Float = 7.321, foreHeel: Float = 6.439, foreToe: Float = 5.256, foreLong: Float = 3.432, foreSoft: Float = 5.514, foreBends: [Float] = [0.656, 0.273]
    static let hindRoot: Float = 9.696, hindKnee: Float = 8.347, hindHeel: Float = 6.364, hindToe: Float = 5.423, hindLong: Float = 3.902, hindSoft: Float = 8.592, hindBends: [Float] = [0.709, 0.185]
    static let tailR: Float = 4.98, tailTip: Float = 2.02
    static let floor: Float = -1.123, press: Float = 0.414                  // where the ground is, and how softly it presses
}

struct RigFrame {
    var prims: [Prim] = []
    var lines: [SIMD4<Float>] = []      // the thin lines: points with half the width there, and 1 if the line goes on to the next one
    var u = Uniforms()
    var head = V2(), earTop = V2(), paw = V2()
    var bones: [[V2]] = []
}

func projectGround(_ x: Float, _ y: Float) -> V2 { V2(x, y * camS) }

private extension SIMD4 where Scalar == Float { var xyz: V3 { V3(x, y, z) } }
/// A line through these points with its corners rounded off, in this many steps each. A bend takes this part of half the bone on either side of it.
private func bent(_ p: [SIMD4<Float>], _ bends: [Float], steps: Int) -> [SIMD4<Float>] {
    var out = [p[0]]
    for i in 1..<p.count - 1 {
        let a: SIMD4<Float> = p[i] + (p[i - 1] - p[i]) * (bends[i - 1] / 2), b: SIMD4<Float> = p[i] + (p[i + 1] - p[i]) * (bends[i - 1] / 2)
        for j in 0...steps { let t = Float(j) / Float(steps), s = 1 - t; out.append(a * (s * s) + p[i] * (2 * s * t) + b * (t * t)) }
    }
    return out + [p[p.count - 1]]
}

func buildRig(_ pose: Pose, style s: Style, heading: Float, eyes: EyeMode, spinner: Float, time: Float, shadow: Float = 1, wind: Float = 0) -> RigFrame {
    var out = RigFrame()
    let cat = s.animal == .cat && s.accessory != .santa         // a hat needs the round head
    let ch = cos(heading), sh = sin(heading)
    let cx = cos(pose.rollX), sx = sin(pose.rollX), cy = cos(pose.rollY), sy = sin(pose.rollY)
    let pivot: Float = 23
    let rolling = abs(pose.rollX) > 0.01 || abs(pose.rollY) > 0.01

    func rot(_ v: V3) -> V3 {
        guard rolling else { return v }
        let a = V3(v.x * cy + v.z * sy, v.y, -v.x * sy + v.z * cy)
        return V3(a.x, a.y * cx - a.z * sx, a.y * sx + a.z * cx)
    }
    func world(_ p: V3) -> V3 {
        var q = p; q.z -= pivot; q = rot(q); q.z += pivot
        q.x *= 1 - pose.squash * 0.5; q.y *= 1 - pose.squash * 0.5; q.z = q.z * (1 + pose.squash) + pose.lift
        return V3(q.x * ch - q.y * sh + pose.sway, q.x * sh + q.y * ch, q.z)
    }
    func viewDir(_ d: V3) -> V3 {
        let q = rot(d), w = V3(q.x * ch - q.y * sh, q.x * sh + q.y * ch, q.z)
        return V3(w.x, w.y * camS + w.z * camC, -w.y * camC + w.z * camS)
    }
    func proj(_ w: V3) -> V3 { V3(w.x + originU.x, w.y * camS + w.z * camC + originU.y, -w.y * camC + w.z * camS) }
    /// The body, the legs and the tail are pressed flat where they come close to the ground, down to about half of their height. The head and the ears keep their shape, and so does the tail when it is wrapped around a cat that rolls.
    func pressed(_ z: Float, _ r: Float, _ limb: Limb) -> Float {
        if limb == .head || limb == .leftEar || limb == .rightEar { return 1 }
        let own = limb == .body ? pose.flat : 1, room = (z - Fit.floor) * own / r + (limb == .tail ? 4 * pose.tuck : 0), soft = max(Fit.press - abs(room - 1), 0) / Fit.press
        return own / max(0.472, min(room, 1) - soft * soft * Fit.press / 4)
    }
    func flat(_ p: V3) -> V2 { let q = proj(world(p)); return V2(q.x, q.y) }

    func add(_ a: V3, _ ra: Float, _ b: V3, _ rb: Float, _ part: Part, k: Float, up: V3 = V3(0, 0, 1), t0: Float = 0, t1: Float = 1, _ limb: Limb = .body) {
        let wa = world(a), wb = world(b), pa = proj(wa), pb = proj(wb), u = viewDir(up)
        out.prims.append(Prim(a: SIMD4(pa, ra), b: SIMD4(pb, rb), low: SIMD4(wa.z - Fit.floor, wb.z - Fit.floor, pressed(wa.z, ra, limb), pressed(wb.z, rb, limb)), up: SIMD4(u, k), info: SIMD4(part.rawValue, t0, t1, limb.rawValue)))
    }

    // Body: hips, belly, chest.
    let spine = pose.chest - pose.hip, long = max(simd_length(spine), 0.001), axis = spine / long
    let dorsal = simd_normalize(V3(-axis.z, 0, axis.x) + V3(0, 0, 0.001)), upright = smooth((atan2(axis.z, simd_length(V2(axis.x, axis.y))) - 0.035) / 0.8727)
    let belly = (pose.hip + pose.chest) / 2 + dorsal * (0.121 - 0.198 * (long - 34.4)), full = max(Fit.bodyLeast, Fit.bodyR * pow(Fit.bodyLong / max(simd_length(belly - pose.hip) + simd_length(pose.chest - belly), 1), 0.25)) * s.chub
    let hr = full * pose.hipR, mr = full * pose.midR, cr = full * pose.chestR
    let rear: SIMD4<Float> = SIMD4(pose.hip, hr), front: SIMD4<Float> = SIMD4(pose.chest, cr), ends: SIMD4<Float> = rear + front, middle: SIMD4<Float> = SIMD4(belly, mr) * (4 / 3) - ends / 6         // the bend goes through the belly
    let trunk = bent([rear, middle, front], [1], steps: 4)
    for i in 1..<trunk.count { add(trunk[i - 1].xyz, trunk[i - 1].w, trunk[i].xyz, trunk[i].w, .body, k: 0, up: dorsal) }

    // Head frame
    let cyaw = cos(pose.headYaw), syaw = sin(pose.headYaw), cp = cos(pose.headPitch), sp = sin(pose.headPitch), cr2 = cos(pose.headRoll), sr = sin(pose.headRoll)
    let F = V3(cyaw * cp, syaw * cp, sp), L0 = V3(-syaw, cyaw, 0), U0 = simd_cross(F, L0)
    let L = L0 * cr2 + U0 * sr, U = U0 * cr2 - L0 * sr
    let hs = s.head * 1.1
    func H(_ f: Float, _ l: Float, _ u: Float) -> V3 { pose.head + (F * f + L * l + U * u) * hs }
    // Neck: from the chest through a point a little in front of the straight line, up into the head. When it sits, the fur of its chest hangs down to the front paws.
    let skull = H(Fit.skullF, 0, Fit.skullU), rise = simd_normalize(skull - pose.chest), bow: V3 = axis - rise * simd_dot(axis, rise), nape: V3 = simd_mix(pose.chest, skull, V3(repeating: 0.465 + 0.06 * upright)) + bow * (0.135 * long)
    add(pose.chest, cr, nape, Fit.neck * cr, .neck, k: 0, up: dorsal, t1: 0.5); add(nape, Fit.neck * cr, skull, Fit.neckTip, .neck, k: 0, up: dorsal, t0: 0.5)
    add(pose.chest + F * Fit.throatF, Fit.throatR * s.chub, H(Fit.chinF, 0, Fit.chinU), Fit.chinR * hs, .neck, k: -1, .web)
    if pose.bib > 0.01 { add(pose.chest, cr, simd_mix(pose.chest, (pose.fl + pose.fr) / 2 + V3(-2.71, 0, 3.57), V3(repeating: pose.bib)), Fit.bibR, .neck, k: 0, up: dorsal, t0: 0.5, t1: 0.5, .bib) }
    let R = 19 * hs, round = cat ? Fit.ballR * hs : 17 * hs
    if cat {                                                    // broad from the front, round from the side
        add(H(Fit.ballF, -Fit.ballL, Fit.ballU), round, H(Fit.ballF, Fit.ballL, Fit.ballU), round, .head, k: 0, up: U, .head)
        add(H(Fit.cheekF, -Fit.cheekL, Fit.cheekU), Fit.cheekR * hs, H(Fit.cheekF, Fit.cheekL, Fit.cheekU), Fit.cheekR * hs, .head, k: 0, up: U, .head)
    } else { add(H(-1.5, 0, 2), 18 * hs, H(3, 0, -3), 16 * hs, .head, k: 0, up: U, .head) }
    if s.animal == .fox || s.animal == .dog { add(H(8, 0, -6), 10 * hs, H(s.animal == .fox ? 23 : 19, 0, -7), (s.animal == .fox ? 3.2 : 7) * hs, .muzzle, k: 5, up: U, .head) }
    if s.animal == .bear { add(H(8, 0, -6), 9 * hs, H(15, 0, -6), 7 * hs, .muzzle, k: 3, up: U, .head) }
    // A collar goes where the head rests on the chest, and at the back it stays on top of the fur.
    let apart = max(simd_length(skull - pose.chest), 1), seam = max(0.1, min(0.8, (apart * apart + cr * cr - round * round) / (2 * apart * apart))), throat = simd_mix(pose.chest, skull, V3(repeating: seam)), throatR = max(cr * 0.6, sqrt(max(cr * cr - seam * seam * apart * apart, 0)))
    let raised = clamp01((skull.z - pose.chest.z) / 8 - 1)                     // not over a head that lies on the ground
    func collar(_ out: V3, _ r: Float) -> V3 {
        var q: V3 = throat + out * (throatR + r)
        for _ in 0..<2 {
            let back: V3 = pose.chest - belly, t = max(0, min(1, simd_dot(q - belly, back) / max(simd_dot(back, back), 1))), off: V3 = q - simd_mix(belly, pose.chest, V3(repeating: t)), under = mix(mr, cr, t) + r - simd_length(off)
            if under > 0 { let up: V3 = simd_normalize(off), head: V3 = simd_normalize(q - skull), way: V3 = up - head * simd_dot(up, head); q += way * (under * raised / max(simd_dot(way, up), 0.3)) }
        }
        return q
    }

    // Ears
    let e = s.ears
    var tips: [V3] = []
    for side in [Float(1), -1] {
        let limb: Limb = side > 0 ? .leftEar : .rightEar, flick = max(0, pose.flick * side), back = min(1, pose.earBack + flick)
        switch s.animal {
        case .bunny:
            let flop = 0.12 + back * 0.7
            let mid = H(-3 - 18 * flop, side * 9, 12 + 22 * e), tip = H(-4 - 46 * flop, side * (11 + 6 * flop), 10 + 46 * e * (1 - flop * 0.5))
            add(H(-1, side * 7, 11), 6, mid, 7.2, .ear, k: 5, up: F, t0: 0, t1: 0.5, limb)
            add(mid, 7.2, tip, 3.6, .ear, k: 3, up: F, t0: 0.5, t1: 1, limb)
        case .bear:
            add(H(-2, side * 12, 12), 7 * e, H(-3 - 4 * back, side * 14, 17), 7 * e, .ear, k: 2, up: F, limb)
        case .dog:
            add(H(-2, side * 13, 12), 6, H(-3 - 6 * back, side * 20, 6), 7.5 * e, .ear, k: 3, up: F, t1: 0.5, limb)
            add(H(-3 - 6 * back, side * 20, 6), 7.5 * e, H(-2 - 12 * back, side * 21, 6 - 15 * e), 6 * e, .ear, k: 2, up: F, t0: 0.5, limb)
        case .cat where cat:
            // Two strands side by side that meet in the tip, so an ear is wide from the front and thinner from the side. It turns about its root, and the root of one that is laid far back slides over the head.
            let lean = pose.earSide * side, tilt = pose.earOut + (lean > 0 ? lean : lean / 4) + flick + Fit.earIn, laid = pose.earBack * Pose.earFold + 0.6 * flick + Fit.earLean - 0.24, slide = max(0, pose.earBack * Pose.earFold - 0.54) * 0.3, n = Fit.earR.count - 1
            let along = V3(-sin(laid) * cos(tilt), sin(tilt), cos(laid) * cos(tilt)), across = V3(sin(laid) * sin(tilt), cos(tilt), -cos(laid) * sin(tilt))
            let root = V3(Fit.earF * cos(slide) - Fit.earU * sin(slide), Fit.earL, Fit.earF * sin(slide) + Fit.earU * cos(slide))
            func at(_ i: Int, _ out: Float) -> V3 { let q = root + along * (Fit.earLong * e * Float(i) / Float(n)) + across * (Fit.earW[i] * out); return H(q.x, side * q.y, q.z) }
            for i in 0..<n { for out in [Float(1), -1] {
                add(at(i, out), Fit.earR[i] * hs, at(i + 1, out), Fit.earR[i + 1] * hs, .ear, k: out > 0 ? 0 : -Fit.earSoft, up: F, t0: Float(i) / Float(n), t1: Float(i + 1) / Float(n), limb)     // the strands blend with each other, but not along their length
            } }
            add(H(Fit.cheekF, side * Fit.cheekL, Fit.cheekU), Fit.cheekR * hs, at(0, 1), Fit.earR[0] * hs, .head, k: 1000, .web)      // the side of the head goes straight up into the ear. It hides no line
            tips.append(at(n, 0))
        default:
            // A leaf shape, low and far enough back to be clear of a hat.
            let tall = (24 - 6 * back) * e * (1 - pose.tuck * 0.55)
            let mid = H(-2.5 - 4 * back, side * (11 + 2 * back), 9 + tall * 0.5), tip = H(-4 - 11 * back, side * (13 + 6 * back), 9 + tall)
            add(H(-2, side * 9, 7), 10.5, mid, 6.9, .ear, k: 6, up: F, t0: 0, t1: 0.5, limb)
            add(mid, 6.9, tip, 1.5 + pose.tuck * 3, .ear, k: 5, up: F, t0: 0.5, t1: 1, limb)
        }
    }

    // Legs: shoulder or hip, knee, heel, toes, as one smooth tube. The bones keep their length, only a leg that has to reach further than that gets longer.
    let facing = 0.399 * atan2(axis.y, axis.x)
    var paws: [(root: V3, toe: V3, heel: Float, thick: Float, thin: Float)] = []
    func leg(_ from: V3, _ off: V3, _ heel: V3, _ toes: Float, _ limb: Limb) {
        let front = limb == .leftFore || limb == .rightFore, side: Float = off.y > 0 ? 1 : -1, upper: Float = front ? 12.502 : 13.617, lower: Float = front ? 11.699 : 12.304
        let up = front ? pose.splay * smooth((heel.z - 17) / 20) : 0, off = off + V3(1.2, side * 2.5, 0.8) * up      // a shoulder goes along with a paw that is held up
        let root = from + V3(off.x * cos(facing) - off.y * sin(facing), off.x * sin(facing) + off.y * cos(facing), off.z)
        let way = heel - root, far = max(simd_length(way), 0.001), dir = way / far, grow = max(1, far / (0.985 * (upper + lower))), a = upper * grow, b = lower * grow
        // Elbows point back and knees forward, and to the side when it lies down.
        let low = front ? clamp01((30 - pose.chest.z) / 12) : clamp01((22 - pose.hip.z) / 9), to = front ? V3(-0.96 + 0.6 * low, side * 0.306, -0.9 * low) : V3(0.96 - 0.65 * low, side * 0.216, 0.95 * low)
        let c = max(-1, min(1, (far * far + a * a - b * b) / (2 * far * a))), pole = simd_normalize(to - dir * simd_dot(to, dir) + V3(0, 0, 0.001)), knee = root + (dir * c + pole * sqrt(1 - c * c)) * a
        let aside = up > 0 ? 0.45 * atan2(way.y, way.x) * up : side * 0.049
        let foot = V3(cos(toes) * cos(aside), cos(toes) * sin(aside), sin(toes)), toe = heel + foot * (front ? Fit.foreLong : Fit.hindLong)
        let rootR = front ? Fit.foreRoot : Fit.hindRoot, kneeR = front ? Fit.foreKnee : Fit.hindKnee, heelR = front ? Fit.foreHeel : Fit.hindHeel, toeR = front ? Fit.foreToe : Fit.hindToe
        let bends = front ? Fit.foreBends : Fit.hindBends, line = bent([SIMD4(root, rootR), SIMD4(knee, kneeR), SIMD4(heel, heelR), SIMD4(toe, toeR)], bends, steps: 2)
        let along = bent([SIMD4(0, 0, 0, 0), SIMD4(0.5, 0, 0, 0), SIMD4(1, 0, 0, 0), SIMD4(1, 0, 0, 0)], bends, steps: 2)      // the same for how far down the leg that is
        for i in 1..<line.count {
            let part: Part = i < 3 ? front ? .foreleg : .hindleg : i < 6 ? front ? .forelow : .hindlow : .paw
            add(line[i - 1].xyz, line[i - 1].w, line[i].xyz, line[i].w, part, k: front ? Fit.foreSoft : Fit.hindSoft, t0: along[i - 1].x, t1: along[i].x, limb)
        }
        out.bones.append([flat(root), flat(knee), flat(heel), flat(heel + foot * 9.3)])
        paws.append((root, toe, heel.z, rootR, toeR))
    }
    let shoulder = V3(0.975 + 8.565 * upright, 7.878 + 0.354 * upright, -5.276 - 2.641 * upright), thigh = V3(0.169 + 3.179 * upright, 8.429 + 5.876 * upright, -4.463 + 3.503 * upright), other = V3(1, -1, 1)
    leg(pose.chest, shoulder, pose.fl, pose.flToes, .leftFore); leg(pose.chest, shoulder * other, pose.fr, pose.frToes, .rightFore)
    leg(pose.hip, thigh, pose.hl, pose.hlToes, .leftHind); leg(pose.hip, thigh * other, pose.hr, pose.hrToes, .rightHind)
    // When its hips are down on the ground, fur fills the gaps between paws that stand side by side. As it gets up that draws back towards the shoulders. On its side or its back there is none, nor between paws that are held up.
    // It has no line of its own, but it hides those of the paws behind it, less so (k) beside the hind paws.
    let low = clamp01((24.5 - pose.hip.z) / 5.5) * clamp01(1 - 5 * abs(pose.rollX)) * (1 - pose.tuck)
    if low > 0 {
        for (i, j, less) in [(0, 1, 0), (2, 0, 3), (3, 1, 3)] as [(Int, Int, Float)] {
            let up = pose.splay * smooth((max(paws[i].heel, paws[j].heel) - 17) / 20), far = low * (1 - up) * clamp01(1.4 - abs(paws[i].heel - paws[j].heel) / 8), a = simd_mix(paws[i].root, paws[i].toe, V3(repeating: far)), b = simd_mix(paws[j].root, paws[j].toe, V3(repeating: far))
            if far > 0 { add(a, mix(paws[i].thick, paws[i].thin, far), b, mix(paws[j].thick, paws[j].thin, far), .paw, k: less, .web) }
        }
    }

    // Tail: a smooth line through its four points
    var tailBones = [flat(pose.hip)]
    let start = pose.hip + pose.tail0
    if s.animal == .bunny || s.animal == .bear {
        let n = pose.hip + V3(-hr * 0.95, 0, 4); tailBones.append(flat(n))
        add(n, 7 * s.tail, n + V3(-1, 0, 1), 7 * s.tail, s.animal == .bunny ? .white : .tail, k: 1)
    } else {
        func along(_ t: Float) -> V3 {
            let a = 3 * t, b = a - 1, c = a - 2, d = a - 3, k0 = -b * c * d / 6, k1 = a * c * d / 2, k2 = -a * b * d / 2, k3 = a * b * c / 6
            let q = pose.tail0 * (k0 - 1) + pose.tail1 * k1 + pose.tail2 * k2 + pose.tail3 * k3
            var p = start + q * s.tail; if !rolling { p.z = max(p.z, 3 - 30 * pose.tuck) }
            return p
        }
        func rad(_ t: Float) -> Float { mix(Fit.tailR, Fit.tailTip, t) + (s.fluff - 1) * 4.2 * sin(.pi * min(1, 0.12 + t * 0.86)) * (1 - pose.tuck * 0.5) }
        let n = 18; var tp = along(0); tailBones.append(flat(tp))
        for i in 0..<n {
            let t0 = Float(i) / Float(n), t1 = Float(i + 1) / Float(n), q = along(t1)
            add(tp, rad(t0), q, rad(t1), .tail, k: 0, up: V3(-1, 0, 0), t0: t0, t1: t1, .tail); tp = q; tailBones.append(flat(q))
        }
    }

    // Accessories
    switch s.accessory {
    case .none: break
    case .collar, .bow:
        let f = simd_normalize(pose.head - pose.chest), fw = simd_normalize(V3(f.z, 0, -f.x) + V3(0.001, 0, 0))
        var prev = collar(fw, 0.6)
        for i in 1...10 {
            let a = Float(i) / 10 * 2 * .pi, q = collar(fw * cos(a) + V3(0, 1, 0) * sin(a), 0.6)
            add(prev, 2.6, q, 2.6, .acc, k: 0, .extra); prev = q
        }
        let c = throat + fw * (throatR + 3.1) - f * 1
        if s.accessory == .collar { add(c - f * 2.5, 4, c - f * 3, 4, .white, k: 0, .extra) }
        else {
            for y in [Float(1), -1] { add(c + V3(0, y * 1, 0), 1.6, c + V3(0, y * 8.5, 0) + f * 0.5, 5, .acc, k: 0, .extra) }
            add(c + fw * 2, 2.6, c + fw * 2, 2.5, .white, k: 0, .extra)
        }
    case .cape:
        // Three soft strands from the shoulders, close enough to read as one cloth.
        let back = simd_normalize(pose.hip - pose.chest), n = simd_mix(pose.chest, pose.head, V3(repeating: 0.3))
        for y in [Float(0), -1, 1] {
            let flap = sin(time * (4 + 13 * wind) + y * 1.3) * (0.6 + 4.4 * wind)
            let a = n + V3(-3, y * 7, 3), b = simd_mix(pose.chest, pose.hip, V3(repeating: 0.55)) + dorsal * (hr + 1.5 + 5 * wind) + V3(0, y * 9, flap * 0.4)
            var c = pose.hip + dorsal * (hr + 0.5 + 9 * wind) + back * (6 + 10 * wind) + V3(0, y * 12, flap)
            var d = c + simd_mix(V3(-5, y * 2, -14), V3(-19, y * 3, 3) + V3(0, 0, -flap * 1.7), V3(repeating: wind))
            if !rolling { c.z = max(c.z, 7); d.z = max(d.z, 5) }
            add(a, 5, b, 5.5, .acc, k: 3, .extra); add(b, 5.5, c, 6, .acc, k: 3, .extra); add(c, 6, d, 5, .acc, k: 3, .extra)
        }
        let f = simd_normalize(pose.head - pose.chest), fw = simd_normalize(V3(f.z, 0, -f.x) + V3(0.001, 0, 0))
        var prev = collar(fw, 0.4)
        for i in 1...10 { let g = Float(i) / 10 * 2 * .pi, q = collar(fw * cos(g) + V3(0, 1, 0) * sin(g), 0.4); add(prev, 2.8, q, 2.8, .acc, k: 0, .extra); prev = q }
    case .santa:
        let tilt = sin(time * 2) * 2
        var prev = H(1, 12.5, 14.5)
        for i in 1...10 { let a = Float(i) / 10 * 2 * .pi, q = H(1 + 10 * -sin(a), 12.5 * cos(a), 14.5); add(prev, 3.6, q, 3.6, .white, k: 0, .extra); prev = q }
        add(H(0, 0, 17), 11.5, H(-5, 4, 33), 5.5, .acc, k: 0, .extra)
        add(H(-5, 4, 33), 5.5, H(-12, 14 + tilt, 34), 2.6, .acc, k: 1, .extra)
        add(H(-13, 18 + tilt, 30), 4.8, H(-13, 18 + tilt, 30.1), 4.8, .white, k: 0, .extra)
    }

    // Face frame, colours and switches for the shader
    let hc = proj(world(H(1.2, 0, 0)))
    let furC = NSColorCache.rgba(s.fur), lum = simd_dot(V3(furC.x, furC.y, furC.z), V3(0.3, 0.59, 0.11))
    out.u.headC = SIMD4(hc, R)
    let ear = NSColorCache.rgba(s.inner) - furC, marked = !cat || s.pattern != .solid || s.accessory != .none || max(abs(ear.x), abs(ear.y), abs(ear.z)) > 0.2
    out.u.headF = SIMD4(viewDir(F), cat ? 0.24 : 0); out.u.headL = SIMD4(viewDir(L), 0); out.u.headU = SIMD4(viewDir(U), marked ? 1 : 0)
    out.u.fur = furC; out.u.fur2 = NSColorCache.rgba(s.fur2); out.u.eye = NSColorCache.rgba(s.eye); out.u.pupil = NSColorCache.rgba(s.pupil)
    out.u.outline = NSColorCache.rgba(s.outline); out.u.inner = NSColorCache.rgba(s.inner); out.u.acc = NSColorCache.rgba(s.accessoryColor)
    let l3 = V3(furC.x, furC.y, furC.z)
    out.u.line = SIMD4(lum < 0.25 ? l3 + (V3(repeating: 1) - l3) * 0.236 : l3 * 0.72, 1)
    out.u.p1 = SIMD4(Float(s.pattern.rawValue), 3.1 * s.outlineWidth, eyes.rawValue, pose.eyeOpen)
    out.u.p2 = SIMD4(pose.mouth, spinner, s.nose ? 1 : 0, s.eyeSize)
    let face = proj(world(cat ? H(Fit.eyeF, 0, Fit.eyeU) : H(1.2, 0, 0) + (F * 0.9 + U * 0.03) * R))
    out.u.eyes = SIMD4(face.x, face.y, (cat ? Fit.eyeSize * hs : 0.245 * R) * s.eyeSize, cat ? Fit.eyeOut * hs : 0.43 * R)
    out.u.spot = cat ? SIMD4(Fit.eyeSide, Fit.eyeTilt, 1, 0) : SIMD4(0.445, 0.03, 0, 0)
    out.u.p3 = SIMD4(0.14 * shadow, s.pupilSize, Float(Animal.allCases.firstIndex(of: s.animal)!), 0)
    out.u.skull = SIMD4(proj(world(cat ? skull : H(0.75, 0, -0.5))), round)
    out.lines = lines(out.prims, dog: s.animal == .dog, curled: pose.tuck)
    out.u.view.z = Float(out.prims.count); out.u.view.w = time
    out.head = V2(out.u.skull.x, out.u.skull.y)
    if tips.isEmpty { tips = [H(-4, 13, 38), H(-4, -13, 38)] }
    out.earTop = V2(hc.x, tips.map { flat($0).y }.max()!)
    let lead = clamp01((pose.fr.x - pose.fl.x) / 12 + 0.5), down = simd_mix(pose.fl, pose.fr, V3(repeating: lead))
    out.paw = flat(V3(down.x + 2.7, down.y, 0))
    out.bones.append(tailBones)
    out.bones.append([flat(pose.hip), flat(belly), flat(pose.chest), flat(nape), flat(skull)])
    for (i, side) in [Float(1), -1].enumerated() { out.bones.append([flat(skull), flat(H(2, side * 12, 10)), flat(tips[i])]) }
    return out
}

/// A bone with what is always the same about it, and the circle around it: what is further away need not look closer.
private struct Disc {
    let q: Prim, limb: Int, mid: V2, far: Float, way: V2, long: Float, s: Float, c: Float, round: Bool, pressed: Bool
    init(_ q: Prim) {
        self.q = q; limb = Int(q.info.w); way = q.b.lowHalf - q.a.lowHalf; long = simd_length(way); mid = (q.a.lowHalf + q.b.lowHalf) / 2; far = long / 2 + max(q.a.w, q.b.w) / min(1, q.low.z, q.low.w)
        let thin: Float = q.a.w - q.b.w; round = long * long <= thin * thin + 0.0001; s = round ? 0 : thin / long; c = sqrt(1 - s * s); pressed = q.low.z != 1 || q.low.w != 1
    }
    func beyond(_ p: V2, _ reach: Float) -> Bool { let x = p.x - mid.x, y = p.y - mid.y, r = far + reach; return x * x + y * y > r * r }
    /// How far the edge is, and the place along the bone where it is nearest, if it is not pressed flat.
    func edge(_ p: V2) -> V2 {
        let o: V2 = p - q.a.lowHalf; if round { let x = simd_length(o) - q.a.w, y = simd_length(o - way) - q.b.w; return x < y ? V2(x, 0) : V2(y, 1) }
        let u: Float = abs(way.x * o.y - way.y * o.x) / long, v: Float = simd_dot(way, o) / long, k: Float = v * c - u * s
        return V2(k < 0 ? simd_length(V2(u, v)) - q.a.w : k > c * long ? simd_length(V2(u, v - long)) - q.b.w : u * c + v * s - q.a.w, clamp01((v - u * s / c) / long))
    }
}
/// How far the edge of a bone is and the way straight out of it, and the middle of the bone where that is nearest and the way from there: the same as `hit` in the shader.
private func hit(_ d: Disc, _ p: V2) -> (edge: Float, out: V2, core: SIMD4<Float>, off: V2) {
    let q = d.q; var edge: Float, t: Float, flat: Float = 1
    func at(_ t: Float, _ flat: Float) -> V2 { V2(p.x - mix(q.a.x, q.b.x, t), (p.y - mix(q.a.y, q.b.y, t)) * flat) }
    func cone(_ flat: Float) -> V3 {
        let d = V2(q.b.x - q.a.x, (q.b.y - q.a.y) * flat), o = V2(p.x - q.a.x, (p.y - q.a.y) * flat), long = simd_length(d), thin = q.a.w - q.b.w
        if long * long <= thin * thin + 0.0001 { let x = simd_length(o) - q.a.w, y = simd_length(o - d) - q.b.w; return x < y ? V3(x, 0, 0) : V3(y, 1, 1) }
        let s = thin / long, c = sqrt(1 - s * s), w = V2(abs(d.x * o.y - d.y * o.x), simd_dot(d, o)) / long, k = w.y * c - w.x * s, lean = w.x * s / c
        let edge: Float = k < 0 ? simd_length(w) - q.a.w : k > c * long ? simd_length(w - V2(0, long)) - q.b.w : w.x * c + w.y * s - q.a.w
        return V3(edge, clamp01((w.y - lean) / long), clamp01((w.y + lean) / long))
    }
    func height(_ t: Float) -> Float { mix(q.a.w, q.b.w, t) / mix(q.a.w / q.low.z, q.b.w / q.low.w, t) }
    func flattened(_ t: Float) -> Float { let flat = height(t), off = at(t, flat), far = simd_length(off); return (far - mix(q.a.w, q.b.w, t)) * far / max(simd_length(V2(off.x, off.y * flat)), 0.001) }
    if !d.pressed { let e = d.edge(p); edge = e.x; t = e.y }
    else if q.info.x > 2, q.info.x < 8, abs(q.low.z - q.low.w) > 0.02 {
        let e = d.edge(p); edge = e.x; t = e.y
        if edge < 12 {
            var w: Float = 0.5, e3 = V3(flattened(0), flattened(0.5), flattened(1)); t = 0.5
            for _ in 0..<4 {
                if min(e3.x, e3.z) < e3.y { if e3.x < e3.z { t -= w; e3.y = e3.x } else { t += w; e3.y = e3.z } }
                w /= 2; e3.x = flattened(max(t - w, 0)); e3.z = flattened(min(t + w, 1))
            }
            t = clamp01(t + w * max(-1.5, min(1.5, (e3.x - e3.z) / max(e3.x + e3.z - 2 * e3.y, 0.0001) / 2))); edge = flattened(t); flat = height(t)
        }
    } else {
        flat = (q.low.z + q.low.w) / 2; var c = cone(flat); if q.low.z != q.low.w { flat = mix(q.low.z, q.low.w, c.z); c = cone(flat) }
        t = c.y; let off = at(t, flat); edge = c.x * simd_length(off) / max(simd_length(V2(off.x, off.y * flat)), 0.001)
    }
    let off = at(t, flat), out = V2(off.x, off.y * flat); return (edge, out / max(simd_length(out), 0.001), q.a + (q.b - q.a) * t, off)
}
/// Two outlines grow together, the more so the larger `k` is.
private func meld(_ a: Float, _ b: Float, _ k: Float) -> Float { if k < 0.01 { return min(a, b) }; let h = max(k - abs(a - b), 0) / k; return min(a, b) - h * h * k * 0.25 }

/// When a limb gets a thin line along its edge. The edge has to lie this deep inside the outline of everything else, for a cat that is curled up to roll by some more or less, and the limb has to be this much nearer to the viewer than what is behind it: than the body, the head, an ear, a leg, the other leg of its pair, the tail, the fur of the chest, and what fills a gap. The middle of the line runs a little outside the edge.
private struct Edge {
    let deep: Float, curled: Float, out: Float, than: [Float]
    static let head = Edge(deep: 0.35, curled: 2, out: -0.175, than: [3.4, 0, 0, 2.2, 2.2, 1.5, 5.25, 0]), ear = Edge(deep: 1.45, curled: -1, out: 0.45, than: [5, 0, 3, 2, 2, 3, -8, -99])
    static let fore = Edge(deep: 1.85, curled: 0, out: 0.4, than: [2.25, 2.75, 2.75, 2.5, 2.9, -1, -7.25, -0.75]), hind = Edge(deep: 1.05, curled: 1.9, out: 0.3, than: [2.9, 1.75, 1.75, 1.8, 0, -1, -8, -0.75]), tail = Edge(deep: 0.85, curled: 0, out: 0.45, than: [1.65, 2.5, 2.5, 1.2, 1.2, 0, -8, -99])
}
/// The thin lines of a dark cat: each limb has one along its edge where that stands clearly in front of something else.
/// This goes once around every limb and looks which places of its outline are seen. Each stretch of those gets a line that runs on a little at both ends and gets thinner there, but one that is too short would only look like a scratch, so it is left out.
private func lines(_ prims: [Prim], dog: Bool, curled: Float) -> [SIMD4<Float>] {
    let all = prims.map { Disc($0) }, step: Float = 2, half: Float = 0.454, short: Float = 5.6, on: Float = 7, head = 1
    var lines: [SIMD4<Float>] = [], apart = [Float](repeating: 0, count: 10)
    for limb in 1...8 {
        let own = all.filter { $0.limb == limb }, ear = (limb == 2 || limb == 3) && !dog, rule = limb == head ? Edge.head : ear ? Edge.ear : limb < 6 ? Edge.fore : limb < 8 ? Edge.hind : Edge.tail; if own.isEmpty { continue }
        let skull = ear ? all.filter { $0.limb == head } : [], pair = own.count > 1 && own[1].q.up.w < 0
        /// Everything it can stand in front of, and how much nearer it has to be than that. For the line of the head the ears do not count, nor does the head for those of the ears.
        let rest: [(bone: Disc, than: Float)] = all.compactMap { b in
            let g = b.limb, k = b.q.up.w; if g == limb || g == Int(Limb.extra.rawValue) || (ear && g == head) || (limb == head && (g == 2 || g == 3)) { return nil }
            if g == Int(Limb.web.rawValue) && k >= 0 { return (b, rule.than[7] - k) }
            return (b, rule.than[g == 11 ? 0 : g < 3 ? g : g == 3 ? 2 : g < 8 ? (g / 2 == limb / 2 ? 4 : 3) : g - 3])
        }
        /// The smooth outline of the limb: how far it is, the way straight out of it, how close to the viewer the bone there is, and above 0 unless there cannot be a line.
        func skin(_ p: V2) -> (far: Float, out: V2, z: Float, clear: Float) {
            var d: Float = 1000, out = V2(), z: Float = 0, best: Float = 1000, strand: Float = 1000, aside = V2()
            for (j, b) in own.enumerated() {
                if d < 900 && b.beyond(p, max(d, 0) + 9) { strand = 1000; continue }
                let h = hit(b, p); var e = h.edge, way = h.out, k = b.q.up.w; if e < best { best = e; z = h.core.z }
                if pair {                                                      // the two strands of an ear blend with each other, but not along their length
                    if j % 2 == 0 { strand = e; aside = way } else { let u = max(-k - abs(e - strand), 0) / -k / 2; way = aside + (way - aside) * (e < strand ? 1 - u : u); e = meld(e, strand, -k) }
                    k = 0
                } else if limb > 3 && limb < 8 { let b = simd_length(out / max(simd_length(out), 0.001) - way); k *= min(1, b * b / 2) }      // the bones of a leg melt into each other where they meet at an angle
                if k < 0.01 { if e < d { d = e; out = way } } else { let u = max(k - abs(e - d), 0) / k / 2; out += (way - out) * (e < d ? 1 - u : u); d = meld(d, e, k) }
            }
            var clear: Float = 2
            if ear {                                                           // an ear is one shape with the head, which counts a little smaller. The line starts where that stands clear of the head, and runs on along the top of the head in front of the other ear
                var near: Float = 1000, top = (out: V2(), core: SIMD4<Float>(), off: V2()); for b in skull { let h = hit(b, p); if h.edge < near { near = h.edge; top = (h.out, h.core, h.off) } }
                z = mix(top.core.z, z, clamp01(0.75 + (near + 1.77 - d) / 47.5)); clear = min(simd_length(V2(simd_length(top.off), max(z - top.core.z, 0))) - top.core.w - 7, 15 - d)
                if near + 1.35 < d { d = near + 1.35; out = top.out }
            }
            return (d, out / max(simd_length(out), 0.001), z, clear)
        }
        /// Above 0 where the edge of the limb is seen.
        func seen(_ p: V2, _ z: Float, _ clear: Float) -> Float {
            var m = min(2, clear); if m <= -2 { return -2 }
            for g in 0..<10 { apart[g] = 1000 }
            for (b, than) in rest where !b.beyond(p, 7.3) {
                let h = hit(b, p), high = h.core.w * h.core.w - simd_dot(h.off, h.off); if b.limb < 10 { apart[b.limb] = min(apart[b.limb], h.edge) }
                if high > 0 { m = min(m, z - h.core.z - sqrt(high) - than); if m <= -2 { return -2 } }
            }
            var d = min(apart[0], apart[9]); for g in 1..<9 { d = meld(d, apart[g], g == head ? 5.18 : g < 4 ? 2.5 : g < 6 ? 4.66 : g < 8 ? 3.91 : 5.65) }
            return max(-2, min(m, -d - rule.deep - rule.curled * curled))
        }
        // Around the limb, from its highest place.
        var p = V2(0, -1000), round: [(p: V2, out: V2, seen: Float)] = []; round.reserveCapacity(160)
        for b in own { for (end, flat) in [(b.q.a, b.q.low.z), (b.q.b, b.q.low.w)] { let top = end.y + end.w / max(1, flat); if top > p.y { p = V2(end.x, top) } } }
        for i in 0..<160 {
            var s = skin(p); p -= s.out * s.far; if i == 0 { s = skin(p); p -= s.out * s.far }
            if i > 2 && simd_length(p - round[0].p) < 1.1 && simd_dot(s.out, round[0].out) > 0 { break }
            round.append((p, s.out, seen(p, s.z, s.clear))); p += V2(-s.out.y, s.out.x) * step
        }
        // The stretches that are seen: how far along the way they start and end, and how much of the line of a short one is left.
        let n = round.count, hidden = round.firstIndex { $0.seen <= 0 }, first = hidden ?? 0; if n < 3 { continue }
        var along: [Float] = [0], stretches: [(from: Float, to: Float, left: Float)] = [], from: Float = 0
        for j in 0..<n {
            let a = round[(first + j) % n], b = round[(first + j + 1) % n], long = simd_length(a.p - b.p); along.append(along[j] + long); if (a.seen > 0) == (b.seen > 0) { continue }
            let to = along[j] + long * a.seen / (a.seen - b.seen); if b.seen > 0 { from = to } else { let left = clamp01(to - from - short + 0.5); if left > 0 { stretches.append((from, to, left)) } }
        }
        let whole = along[n], wide: [Float] = along.map { at in
            if hidden == nil { return half }; var w: Float = 0
            for q in stretches { for s in [at - whole, at, at + whole] { w += q.left * (smooth((s - q.from) / (2 * on) + 0.5) - smooth((s - q.to) / (2 * on) + 0.5)) } }
            return w * half
        }
        func point(_ j: Int, _ on: Float) -> SIMD4<Float> { let q = round[(first + j) % n], p = q.p + q.out * rule.out; return SIMD4(p.x, p.y, wide[j], on) }
        var last = -1
        for j in 0..<n where max(wide[j], wide[j + 1]) > 0.02 {
            if last == j { lines[lines.count - 1].w = 1 } else { lines.append(point(j, 1)) }
            lines.append(point(j + 1, 0)); last = j + 1
        }
    }
    return lines
}

import AppKit
enum NSColorCache {
    private static var map: [String: SIMD4<Float>] = [:]
    static func rgba(_ h: String) -> SIMD4<Float> {
        if let c = map[h] { return c }
        if map.count > 400 { map.removeAll() }
        let c = NSColor(hex: h).rgba; map[h] = c; return c
    }
}

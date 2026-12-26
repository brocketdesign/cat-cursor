import Foundation
import simd

/// Canvas: 240 x 220 units, ground point of the cat at (120, 58), y up.
let canvasW: Float = 240, canvasH: Float = 220
let originU = V2(120, 58)
private let camS: Float = 0.42, camC: Float = 0.9075     // camera looks down about 25 degrees

struct Prim {               // one rounded bone, already projected to the screen
    var a: SIMD4<Float>     // x, y, depth, radius
    var b: SIMD4<Float>
    var sh: SIMD4<Float>    // shadow end points on the ground
    var up: SIMD4<Float>    // "back of the cat" direction in view space, w = blend softness
    var info: SIMD4<Float>  // part, t0, t1, which ear (1 or -1), or 1 for the bell
    var poly = SIMD4<Float>()   // drawn from an outline instead: first point, how many, and the same for its opening
}
struct Uniforms {
    var view = SIMD4<Float>()       // px per unit, height px, prim count, time
    var headC = SIMD4<Float>(), headF = SIMD4<Float>(), headL = SIMD4<Float>(), headU = SIMD4<Float>()
    var fur = SIMD4<Float>(), fur2 = SIMD4<Float>(), eye = SIMD4<Float>(), pupil = SIMD4<Float>(), outline = SIMD4<Float>()
    var line = SIMD4<Float>(), inner = SIMD4<Float>(), acc = SIMD4<Float>()
    var paw = SIMD4<Float>(), chest = SIMD4<Float>(), bell = SIMD4<Float>()     // w = 0: not set, the usual colour
    var bib0 = SIMD4<Float>(), bib1 = SIMD4<Float>(), bib2 = SIMD4<Float>()     // throat, chest, tummy: x, y, depth, radius
    var p1 = SIMD4<Float>()         // pattern, outline width, eye mode, eye open
    var p2 = SIMD4<Float>()         // mouth, spinner (-1 = none), nose, eye size
    var p3 = SIMD4<Float>()         // shadow alpha, pupil size, animal, unused
}
enum Part: Float { case body = 0, neck, head, foreleg, forelow, hindleg, hindlow, paw, ear, tail, acc, white, muzzle }

struct RigFrame {
    var prims: [Prim] = [], points: [V2] = []
    var u = Uniforms()
    var head = V2(), earTop = V2(), paw = V2()
    var bones: [[V2]] = []
}

/// The outline around some points, anticlockwise.
func hull(_ all: [V2]) -> [V2] {
    let s = all.sorted { ($0.x, $0.y) < ($1.x, $1.y) }
    func half(_ l: [V2]) -> [V2] {
        var h: [V2] = []
        for p in l { while h.count > 1, simd_cross(h[h.count - 1] - h[h.count - 2], p - h[h.count - 1]).z <= 0 { h.removeLast() }; h.append(p) }
        return Array(h.dropLast())
    }
    return half(s) + half(s.reversed())
}

func projectGround(_ x: Float, _ y: Float) -> V2 { V2(x, y * camS) }

func buildRig(_ pose: Pose, style s: Style, heading: Float, eyes: EyeMode, spinner: Float, time: Float, shadow: Float = 1, wind: Float = 0) -> RigFrame {
    var out = RigFrame()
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
        return V3(q.x * ch - q.y * sh, q.x * sh + q.y * ch, q.z)
    }
    func viewDir(_ d: V3) -> V3 {
        let q = rot(d), w = V3(q.x * ch - q.y * sh, q.x * sh + q.y * ch, q.z)
        return V3(w.x, w.y * camS + w.z * camC, -w.y * camC + w.z * camS)
    }
    func proj(_ w: V3) -> V3 { V3(w.x + originU.x, w.y * camS + w.z * camC + originU.y, -w.y * camC + w.z * camS) }
    func ground(_ w: V3) -> V2 { V2(w.x + w.z * 0.24 + originU.x, (w.y - w.z * 0.02) * camS + originU.y - 1) }
    func flat(_ p: V3) -> V2 { let q = proj(world(p)); return V2(q.x, q.y) }

    func add(_ a: V3, _ ra: Float, _ b: V3, _ rb: Float, _ part: Part, k: Float, up: V3 = V3(0, 0, 1), t0: Float = 0, t1: Float = 1, side: Float = 0) {
        let wa = world(a), wb = world(b), pa = proj(wa), pb = proj(wb), ga = ground(wa), gb = ground(wb), u = viewDir(up)
        out.prims.append(Prim(a: SIMD4(pa, ra), b: SIMD4(pb, rb), sh: SIMD4(ga.x, ga.y, gb.x, gb.y), up: SIMD4(u, k), info: SIMD4(part.rawValue, t0, t1, side)))
    }

    // Torso
    let axis = simd_normalize(pose.chest - pose.hip)
    let dorsal = simd_normalize(V3(-axis.z, 0, axis.x) + V3(0, 0, 0.001))
    let hr = pose.hipR * s.chub, cr = pose.chestR * s.chub
    add(pose.hip, hr, pose.chest, cr, .body, k: 0, up: dorsal)

    // Head frame
    let cyaw = cos(pose.headYaw), syaw = sin(pose.headYaw), cp = cos(pose.headPitch), sp = sin(pose.headPitch), cr2 = cos(pose.headRoll), sr = sin(pose.headRoll)
    let F = V3(cyaw * cp, syaw * cp, sp), L0 = V3(-syaw, cyaw, 0), U0 = simd_cross(F, L0)
    let L = L0 * cr2 + U0 * sr, U = U0 * cr2 - L0 * sr
    let hs = s.head * 1.1
    func H(_ f: Float, _ l: Float, _ u: Float) -> V3 { pose.head + (F * f + L * l + U * u) * hs }
    let neckEnd = simd_mix(pose.chest, pose.head, V3(repeating: 0.6))
    add(pose.chest, cr * 0.92, neckEnd, 13 * hs, .neck, k: 9, up: dorsal)
    let R = 19 * hs
    add(H(-1.5, 0, 2), 18 * hs, H(3, 0, -3), 16 * hs, .head, k: 8, up: U)
    if s.animal == .fox || s.animal == .dog { add(H(8, 0, -6), 10 * hs, H(s.animal == .fox ? 23 : 19, 0, -7), (s.animal == .fox ? 3.2 : 7) * hs, .muzzle, k: 5, up: U) }
    if s.animal == .bear { add(H(8, 0, -6), 9 * hs, H(15, 0, -6), 7 * hs, .muzzle, k: 3, up: U) }

    // Ears
    let e = s.ears, back = pose.earBack
    for side in [Float(1), -1] {
        switch s.animal {
        case .bunny:
            let flop = 0.12 + back * 0.7
            let mid = H(-3 - 18 * flop, side * 9, 12 + 22 * e), tip = H(-4 - 46 * flop, side * (11 + 6 * flop), 10 + 46 * e * (1 - flop * 0.5))
            add(H(-1, side * 7, 11), 6, mid, 7.2, .ear, k: 5, up: F, t0: 0, t1: 0.5, side: side)
            add(mid, 7.2, tip, 3.6, .ear, k: 3, up: F, t0: 0.5, t1: 1, side: side)
        case .bear:
            add(H(-2, side * 12, 12), 7 * e, H(-3 - 4 * back, side * 14, 17), 7 * e, .ear, k: 2, up: F, side: side)
        case .dog:
            add(H(-2, side * 13, 12), 6, H(-3 - 6 * back, side * 20, 6), 7.5 * e, .ear, k: 3, up: F, t1: 0.5, side: side)
            add(H(-3 - 6 * back, side * 20, 6), 7.5 * e, H(-2 - 12 * back, side * 21, 6 - 15 * e), 6 * e, .ear, k: 2, up: F, t0: 0.5, side: side)
        default:
            // A hollow cone, wide at the skull. Its outline is the hull of a few rings, so its edges are crisp from every side.
            let long = 21 * (0.25 + 0.75 * e) * (1 - 0.22 * back) * (1 - pose.tuck * 0.5), wide = 8.2 * (0.35 + 0.65 * e)
            let root = V3(-1.5, 15.6 - 0.82 * wide, 12.5), tip = V3(-4 - 11 * back, 14.5 + 2.5 * e + 6 * back, 12.5 + long)      // the outer edge stays on the side of the skull
            let across = simd_normalize(V3(-0.25, 0.82, -0.5)), open = simd_normalize(V3(0.92, 0.36, 0.1))
            func at(_ t: Float, _ x: Float, _ z: Float) -> V2 {        // t: skull to tip, x: across, z: towards the opening
                let w = 1 - pow(t, 1.3), q = root + (tip - root) * t + across * (x * wide * w) + open * (z * wide * 0.6 * w)
                let v = proj(world(H(q.x, q.y * side, q.z))); return V2(v.x, v.y)
            }
            var rim: [V2] = [at(1, 0, 0)]
            for t in [Float(0), 0.3, 0.55, 0.8] { for k in 0..<8 { let a = Float(k) / 8 * 2 * .pi; rim.append(at(t, cos(a), sin(a))) } }
            let o = hull(rim), hole = [at(0, -0.6, 0.55), at(0, 0.6, 0.55), at(0.45, 0.62, 0.55), at(0.84, 0, 0.5), at(0.45, -0.62, 0.55)]
            let turn = (0..<5).reduce(Float(0)) { n, k in let p = hole[k], q = hole[(k + 1) % 5]; return n + p.x * q.y - q.x * p.y } * side
            add(H(root.x, root.y * side, root.z), wide, H(tip.x, tip.y * side, tip.z), 1.5, .ear, k: 2.5, up: F, side: side)
            out.prims[out.prims.count - 1].poly = SIMD4(Float(out.points.count), Float(o.count), Float(out.points.count + o.count), turn > 0 ? 5 : 0)
            out.points += o + hole
        }
    }

    // Legs: shoulder -> knee -> paw
    func leg(_ root: V3, _ paw: V3, front: Bool) {
        let bend: Float = front ? -2 : 4
        let knee = simd_mix(root, paw, V3(repeating: 0.52)) + V3(bend, 0, 0)
        let foot = paw + V3(3.2, 0, 0)
        add(root, front ? 8 : 9.4, knee, 6.7, front ? .foreleg : .hindleg, k: 6, t1: 0.5)
        add(knee, 6.7, paw, 6, front ? .forelow : .hindlow, k: 4, t0: 0.5)
        add(paw, 6.2, foot, 6, .paw, k: 2)
        out.bones.append([flat(root), flat(knee), flat(paw), flat(foot)])
    }
    leg(pose.chest + V3(0, 6, -3), pose.fl, front: true); leg(pose.chest + V3(0, -6, -3), pose.fr, front: true)
    leg(pose.hip + V3(-1, 7, -3), pose.hl, front: false); leg(pose.hip + V3(-1, -7, -3), pose.hr, front: false)

    // Tail
    var tp = pose.hip + pose.tailBase, el = pose.tailUp, sd = pose.tailSide
    var tailBones = [flat(pose.hip), flat(tp)]
    let short = s.animal == .bunny || s.animal == .bear
    if short {
        let n = pose.hip + V3(-hr * 0.95, 0, 4)
        add(n, 7 * s.tail, n + V3(-1, 0, 1), 7 * s.tail, s.animal == .bunny ? .white : .tail, k: 1)
    } else {
        let n = 18, seg = 60 * s.tail * (1 - pose.tuck * 0.55) / Float(n)
        for i in 0..<n {
            let dir = V3(-cos(el) * cos(sd), cos(el) * sin(sd), sin(el))
            var q = tp + dir * seg
            if !rolling { q.z = max(q.z, 4.5) }
            let t0 = Float(i) / Float(n), t1 = Float(i + 1) / Float(n)
            func rad(_ t: Float) -> Float {
                let thin = 5.2 - 2.2 * t
                return thin + (s.fluff - 1) * 4.2 * sin(.pi * min(1, 0.12 + t * 0.86)) + (t == 0 ? 0.8 : 0)
            }
            add(tp, rad(t0), q, rad(t1), .tail, k: i == 0 ? 7 : 1.5, up: V3(-1, 0, 0), t0: t0, t1: t1)
            tp = q; tailBones.append(flat(q))
            // Curls more towards the tip, with a slow wave running down it.
            let u = Float(i) / Float(n - 1), share = 7 / Float(n) * (0.55 + 0.9 * u)
            el += pose.tailCurl * 1.16 * share; sd += (pose.tailSideCurl + pose.tailWave * sin(time * 3.2 - u * 3.4)) * share
        }
    }

    // Accessories
    switch s.accessory {
    case .none: break
    case .collar, .bow:
        let n = simd_mix(pose.chest, pose.head, V3(repeating: 0.42)), f = simd_normalize(pose.head - pose.chest)
        let fw = simd_normalize(V3(f.z, 0, -f.x) + V3(0.001, 0, 0)), r = 12.6 * max(s.chub, hs)
        var prev = n + fw * r * 0.9
        for i in 1...10 {
            let a = Float(i) / 10 * 2 * .pi, q = n + (fw * cos(a) * 0.9 + V3(0, 1, 0) * sin(a)) * r
            add(prev, 2.6, q, 2.6, .acc, k: 0); prev = q
        }
        let c = n + fw * (r + 2.5) - f * 1
        if s.accessory == .collar { add(c - f * 2.5, 4, c - f * 3, 4, .white, k: 0, side: 1) }
        else {
            for y in [Float(1), -1] { add(c + V3(0, y * 1, 0), 1.6, c + V3(0, y * 8.5, 0) + f * 0.5, 5, .acc, k: 0) }
            add(c + fw * 2, 2.6, c + fw * 2, 2.5, .white, k: 0)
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
            add(a, 5, b, 5.5, .acc, k: 3); add(b, 5.5, c, 6, .acc, k: 3); add(c, 6, d, 5, .acc, k: 3)
        }
        let f = simd_normalize(pose.head - pose.chest), fw = simd_normalize(V3(f.z, 0, -f.x) + V3(0.001, 0, 0)), r = 12.4 * max(s.chub, hs), o = simd_mix(pose.chest, pose.head, V3(repeating: 0.4))
        var prev = o + fw * r * 0.9
        for i in 1...10 { let g = Float(i) / 10 * 2 * .pi, q = o + (fw * cos(g) * 0.9 + V3(0, 1, 0) * sin(g)) * r; add(prev, 2.8, q, 2.8, .acc, k: 0); prev = q }
    case .santa:
        let tilt = sin(time * 2) * 2
        var prev = H(1, 12.5, 14.5)
        for i in 1...10 { let a = Float(i) / 10 * 2 * .pi, q = H(1 + 10 * -sin(a), 12.5 * cos(a), 14.5); add(prev, 3.6, q, 3.6, .white, k: 0); prev = q }
        add(H(0, 0, 17), 11.5, H(-5, 4, 33), 5.5, .acc, k: 0)
        add(H(-5, 4, 33), 5.5, H(-12, 14 + tilt, 34), 2.6, .acc, k: 1)
        add(H(-13, 18 + tilt, 30), 4.8, H(-13, 18 + tilt, 30.1), 4.8, .white, k: 0)
    }

    // Face frame, colours and switches for the shader
    let hc = proj(world(H(1.2, 0, 0)))
    let furC = NSColorCache.rgba(s.fur), lum = simd_dot(V3(furC.x, furC.y, furC.z), V3(0.3, 0.59, 0.11))
    out.u.headC = SIMD4(hc, R)
    out.u.headF = SIMD4(viewDir(F), 0); out.u.headL = SIMD4(viewDir(L), 0); out.u.headU = SIMD4(viewDir(U), 0)
    out.u.fur = furC; out.u.fur2 = NSColorCache.rgba(s.fur2); out.u.eye = NSColorCache.rgba(s.eye); out.u.pupil = NSColorCache.rgba(s.pupil)
    out.u.outline = NSColorCache.rgba(s.outline); out.u.inner = NSColorCache.rgba(s.inner); out.u.acc = NSColorCache.rgba(s.accessoryColor)
    out.u.paw = s.paws.map(NSColorCache.rgba) ?? .zero; out.u.chest = s.chest.map(NSColorCache.rgba) ?? .zero; out.u.bell = s.bell.map(NSColorCache.rgba) ?? .zero
    // The bib is a soft shape lying on the front of the neck, the chest and the tummy. Whatever it touches gets the chest's colour.
    let up = simd_normalize(pose.head - pose.chest), front = simd_normalize(V3(up.z, 0, -up.x) + V3(0.001, 0, 0))
    out.u.bib0 = SIMD4(proj(world(neckEnd + front * 13 * hs)), 9 * hs); out.u.bib1 = SIMD4(proj(world(pose.chest + front * cr)), cr * 0.86); out.u.bib2 = SIMD4(proj(world(pose.hip - dorsal * hr)), hr * 0.42)
    let l3 = V3(furC.x, furC.y, furC.z)
    out.u.line = SIMD4(lum < 0.25 ? l3 + (V3(repeating: 1) - l3) * 0.26 : l3 * 0.72, 1)
    out.u.p1 = SIMD4(Float(s.pattern.rawValue), 3.4 * s.outlineWidth, eyes.rawValue, pose.eyeOpen)
    out.u.p2 = SIMD4(pose.mouth, spinner, s.nose ? 1 : 0, s.eyeSize)
    out.u.p3 = SIMD4(0.17 * shadow, s.pupilSize, Float(Animal.allCases.firstIndex(of: s.animal)!), 0)
    out.u.view.z = Float(out.prims.count); out.u.view.w = time
    out.head = V2(hc.x, hc.y)
    let e1 = flat(H(-4, 13, 38)), e2 = flat(H(-4, -13, 38))
    out.earTop = V2(hc.x, max(e1.y, e2.y))
    let lead = clamp01((pose.fr.x - pose.fl.x) / 12 + 0.5)
    out.paw = flat(simd_mix(pose.fl, pose.fr, V3(repeating: lead)) + V3(5, 0, -4))
    out.bones.append(tailBones)
    out.bones.append([flat(pose.hip), flat(simd_mix(pose.hip, pose.chest, V3(repeating: 0.5))), flat(pose.chest), flat(neckEnd), flat(pose.head)])
    out.bones.append([flat(pose.head), flat(H(-2, 9, 14)), flat(H(-4, 13, 36))]); out.bones.append([flat(pose.head), flat(H(-2, -9, 14)), flat(H(-4, -13, 36))])
    return out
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

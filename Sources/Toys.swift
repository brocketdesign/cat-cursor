import AppKit
import simd

/// What the character plays with when it is left alone.
enum Plaything: String, CaseIterable, Identifiable {
    case none, any, yarn, mouse, feather, fish, wheel, walnut
    var id: String { rawValue }
    var label: String { L("toy.\(rawValue)") }
    static let real: [Plaything] = [.yarn, .mouse, .feather, .fish]
    /// The toys to choose from. A rodent has its wheel and no use for a cat's toys, so for it any toy means the wheel.
    /// Nothing extra is saved: a cat finds its own toy again after a hamster has been here.
    static func choices(rodent: Bool) -> [Plaything] { rodent ? [.none, .wheel] : allCases.filter { !$0.rodents } }
    /// Only for rodents. They have no choice to make: the wheel and the walnut take turns, a new one each time it starts to play.
    var rodents: Bool { self == .wheel || self == .walnut }

    /// The walnuts after `t` seconds. It finds one, picks it up, gnaws, turning it between bites, and stuffs it into a cheek. The second
    /// goes into the other cheek. Then it sits there, full and pleased, chews, and the cheeks empty before the next round.
    /// `u` is the time since this nut appeared (nil: no nut now); `held`, `stuffed`: how far it is into the paws and into the mouth, 0 to 1.
    struct Nut { var u: Float?, size: Float = 1, held: Float = 0, gnaw = false, turn: Float = 0, stuffed: Float = 0, left: Float = 0, right: Float = 0, pleased = false, chew = false }
    /// Without `pouches` there is one nut, which gets smaller bite by bite until it is gone.
    static func walnut(_ t: Float, pouches: Bool = true) -> Nut {
        if !pouches {
            let u = fmod(t, 12.6), bite = max(0, min(u - 1.8, 7.6)) / 0.95, turned = floor(bite) + smooth((frac(bite) - 0.74) / 0.24); var n = Nut(u: u < 9.75 ? u : nil)
            n.held = smooth((u - 1.15) / 0.45); n.gnaw = u > 1.8 && u < 9.4 && frac(bite) < 0.72; n.turn = turned * 1.1; n.size = 1 - 0.075 * turned
            n.stuffed = smooth((u - 9.4) / 0.3); n.pleased = u > 9.9 && u < 12.2; n.chew = u > 9.75 && u < 11.2
            return n
        }
        let one: Float = 6.4, q = fmod(t, 2 * one + 3.6)
        if q >= 2 * one { let r = q - 2 * one, k = 1 - smooth((r - 1.3) / 1.9); return Nut(u: nil, left: k, right: k, pleased: r < 1.3, chew: r > 1.3 && r < 3.3) }
        let u = fmod(q, one), second = q >= one, bite = max(0, min(u - 1.8, 2.85)) / 0.95, full = smooth((u - 4.95) / 0.25)
        var n = Nut(u: u < 5.2 ? u : nil)
        n.held = smooth((u - 1.15) / 0.45); n.gnaw = u > 1.8 && u < 4.65 && frac(bite) < 0.72; n.turn = (floor(bite) + smooth((frac(bite) - 0.74) / 0.24)) * 1.1
        n.stuffed = smooth((u - 4.75) / 0.4); n.left = second ? 1 : full; n.right = second ? full : 0; n.pleased = u > 5.35
        return n
    }
    func suited(rodent: Bool) -> Plaything { self == .none ? .none : rodent ? .wheel : self }

    /// The running wheel after `t` seconds: how far it has turned, how fast the runner goes (0 to 1) and how far up the rim it is
    /// carried (radians, + is forward). It speeds up, stops dead, and the wheel swings it back and forth before it rests.
    /// Once in a while (`flip`) it stops a moment too late on the first round: the wheel takes it all the way over the top.
    static func wheel(_ t: Float, flip: Bool = false) -> (run: Float, turn: Float, speed: Float, swing: Float, clock: Float) {
        let period: Float = 10, u = fmod(t, period), over = flip && t < period && u > 5.6
        if over { let s = u - 5.6, i = min(Int(s * 120), overTop.count - 2), g = mix(overTop[i], overTop[i + 1], min(1, s * 120 - Float(i))); return (21.75, g - 21.75, 0, g + 0.1 * (1 - smooth(s / 0.2)), u) }
        let d = max(0, min(u - 5.6, 0.4)), rate: Float = 5
        let done = u < 2.5 ? u * u / 5 : 1.25 + (min(u, 5.6) - 2.5) + d - d * d / 0.8, run = rate * (floor(t / period) * 4.55 + done) - (flip && t >= period ? 1 : 0)      // (after a flip the wheel goes on from where it stopped)
        let s = max(0, u - 5.85), swing = -0.45 * exp(-1.5 * s) * sin(4.4 * s)
        return (run, swing - run, u < 5.6 ? min(1, u / 2.5) : 1 - d / 0.4, swing, u)
    }
    /// Over the top: the angle of a weight that holds on to a turning wheel, 120 times a second. It only just gets over, then the paws brake.
    private static let overTop: [Float] = { var l: [Float] = [], g: Float = 0, v: Float = -5; for _ in 0..<560 { l.append(g); v -= (4.6 * sin(g) + (g < -5 ? 3 : 0.1) * v) / 120; g += v / 120 }; return l }()
    /// Inside radius of the wheel: roomy, so that nose and tail end stay clear of the rim, and more so for a long rat.
    static func wheelSize(_ k: Rodent?) -> Float { 70 + 10 * (k?.length ?? 0) }
    var pick: Plaything { self == .any ? Self.real.randomElement()! : self == .none ? .yarn : self }

    /// Where the toy is after `t` seconds of play, in cat space (x forward, y left, z up). The cat's pose follows the same clock.
    struct Spot { var p = V3(42, 0, 8), turn: Float = 0, back = false }
    func spot(_ t: Float) -> Spot {
        var s = Spot()
        switch self {
        case .mouse:
            let u = fmod(t, 5.6), g = 2 * Float.pi * smooth(u / 2.8)
            s.p = V3(48 + 7 * sin(2 * g), 22 * sin(g), 5); s.back = u < 2.8 && cos(g) < 0
            if u > 3.1, u < 4.6 { s.p.y = sin(t * 42) * 0.7; s.turn = sin(t * 31) * 0.05 }
        case .feather:
            s.p = V3(37 + 3 * sin(t * 2.3), 15 * sin(t * 1.9), 47 + 9 * sin(t * 3.1)); s.turn = 0.45 * sin(t * 1.9 + 1.2) + 0.12 * sin(t * 9)
        case .fish:
            let u = fmod(t, 6.4), floor = V3(42, 0, 6), held = V3(-1, 0, 53)
            if u < 2.1 { let q = frac(u / 0.7), hop = 4 * q * (1 - q); s.p = floor + V3(0, 0, 13 * hop); s.turn = sin(q * 2 * .pi) * 0.5 }
            else if u < 5.4 { let k = smooth((u - 2.1) / 0.4); s.p = floor + (held - floor) * k + V3(0, sin(t * 15) * 0.8 * k, sin(t * 15) * 1.2 * k + 10 * sin(k * .pi)); s.turn = k * (0.25 + sin(t * 15) * 0.09) }
            else { let k = smooth((u - 5.4) / 0.5); s.p = held + (floor - held) * k + V3(0, 0, 10 * sin(k * .pi)); s.turn = (1 - k) * 0.25 }
        default:
            let (a, q, high) = Self.bat(t); let e = 1 - (1 - q) * (1 - q)
            s.p = V3(42, a * 12 * (1 - 2 * e), 8.5 + (high ? 34 : 4) * 4 * q * (1 - q)); s.turn = -s.p.y / 8.5
        }
        return s
    }
    /// One tap of the ball: from which side, how far along, and whether it flies up this time.
    static func bat(_ t: Float) -> (side: Float, along: Float, high: Bool) { let c = t / 0.75, n = Int(c); return (n % 2 == 0 ? 1 : -1, frac(c), n % 5 == 4) }

    /// The pose that goes with the toy.
    func pose(_ p: inout Pose, _ t: Float) {
        let y = spot(t).p.y, z = spot(t).p.z
        p.tailBase = V3(-13, 0, -4); p.tailUp = 0.35; p.tailCurl = 0.1; p.tailSide = sin(t * 5) * 0.6; p.tailSideCurl = sin(t * 5 - 0.9) * 0.12
        switch self {
        case .mouse:
            let u = fmod(t, 5.6)
            p.tailBase = V3(-11, 0, 5); p.tailUp = 1
            if u < 2.8 {                                        // low in front, back end wiggling
                let w: Float = u > 1.7 ? 1 : 0.3
                p.hip = V3(-15, sin(t * 17) * 2.6 * w, 33); p.chest = V3(9, 0, 20); p.head = V3(20, y * 0.22, 35); p.headPitch = -0.12; p.headYaw = y * 0.034
                p.fl = V3(25, 6, 5); p.fr = V3(25, -6, 5); p.tailSide = sin(t * 9) * 0.5
            } else if u < 3.1 {                                 // jump
                p.lift = 15 * sin((u - 2.8) / 0.3 * .pi); p.squash = 0.07
                p.hip = V3(-10, 0, 35); p.chest = V3(15, 0, 33); p.head = V3(28, 0, 49); p.headPitch = -0.25; p.fl = V3(36, 6, 20); p.fr = V3(36, -6, 20)
            } else if u < 4.6 {                                 // got it
                let b = sin(t * 12) * 1.3
                p.hip = V3(-13, 0, 36); p.chest = V3(15, 0, 21); p.head = V3(25, 0, 38 + b); p.headPitch = -0.3 + b * 0.04; p.headRoll = sin(t * 6) * 0.12
                p.fl = V3(42, 6, 7); p.fr = V3(42, -6, 7); p.squash = u < 3.25 ? -0.1 : 0; p.tailSide = sin(t * 11) * 0.5
            } else {                                            // let it go
                p.hip = V3(-14, 0, 28); p.chest = V3(6, 0, 29); p.head = V3(17, 0, 51); p.headRoll = 0.2; p.headPitch = -0.1; p.fl = V3(24, 7, 5); p.fr = V3(20, -7, 5)
            }
        case .feather:
            let c = t / 0.7, q = frac(c), jump = Int(c) % 4 == 3, left = y > 0
            p.hip = V3(-9, 0, 18); p.chest = V3(3, 0, 38); p.head = V3(9, y * 0.18, 63); p.hipR = 18; p.chestR = 14
            p.fl = V3(13, 6, 5); p.fr = V3(13, -6, 5); p.hl = V3(3, 11, 5); p.hr = V3(3, -11, 5); p.headYaw = y * 0.03; p.headPitch = 0.1 + (z - 47) * 0.02; p.headRoll = y * 0.01
            if jump, q < 0.6 {
                let k = sin(q / 0.6 * .pi); p.lift = 9 * k; p.hip.z += 8 * k; p.squash = 0.06 * k; p.fl = V3(31, y + 5, z - 8); p.fr = V3(31, y - 5, z - 8)
            } else if q < 0.45 { let to = V3(30, y, z - 6 + 6 * cos(q / 0.45 * .pi)); if left { p.fl = to } else { p.fr = to } }
            else { let up = V3(23, left ? 8 : -8, 27); if left { p.fl = up } else { p.fr = up } }
        case .fish:
            let u = fmod(t, 6.4)
            if u < 2.1 {
                let q = frac(u / 0.7), left = Int(u / 0.7) % 2 == 0
                crouch(&p); p.head.z += (z - 6) * 0.35; p.headPitch = -0.3 + (z - 6) * 0.025
                let paw = q < 0.25 ? V3(38, left ? 3 : -3, 9) : V3(28, left ? 7 : -7, 5 + 14 * smooth((q - 0.6) / 0.3)); if left { p.fl = paw } else { p.fr = paw }
            } else if u < 5.4 {                                 // on its back, hugging and kicking
                let k = sin(t * 15) * 6
                p.rollX = .pi * 0.92; p.lift = 2; p.hip = V3(-16, 0, 33); p.chest = V3(12, 0, 34); p.head = V3(31, 0, 33); p.headPitch = -0.6; p.headYaw = 0.3
                p.fl = V3(13, 9, -4); p.fr = V3(13, -9, -4); p.hl = V3(-15 + k, 7, -2); p.hr = V3(-15 - k, -7, -2); p.tailUp = 0; p.tailCurl = 0.03; p.tailBase = V3(-13, 0, 0)
            } else { crouch(&p) }
        default:
            let (a, q, high) = Self.bat(t)
            crouch(&p); p.head.y = y * 0.3; p.headYaw = y * 0.035; p.headRoll = -y * 0.008
            if high { p.head.z += (z - 8) * 0.3; p.headPitch += (z - 8) * 0.022 }
            let hit = V3(36, a * (12 - 10 * min(1, q / 0.25)), 11), wait = V3(30, -a * 13, 7 + 11 * smooth((q - 0.45) / 0.3))
            if q < 0.35 { if a > 0 { p.fl = hit } else { p.fr = hit } }
            if q > 0.45 { if a > 0 { p.fr = wait } else { p.fl = wait } }
        }
    }
    private func crouch(_ p: inout Pose) {
        p.hip = V3(-11, 0, 18); p.chest = V3(6, 0, 30); p.head = V3(17, 0, 50); p.hipR = 18; p.chestR = 14; p.headPitch = -0.22
        p.fl = V3(19, 7, 5); p.fr = V3(19, -7, 5); p.hl = V3(-1, 11, 5); p.hr = V3(-1, -11, 5)
    }
    func happy(_ t: Float, pouches: Bool = true) -> Bool { switch self { case .wheel: let u = fmod(t, 10); return u > 7.8 && u < 9.6; case .mouse: let u = fmod(t, 5.6); return u > 3.2 && u < 4.6; case .fish: let u = fmod(t, 6.4); return u > 2.6 && u < 5.3; case .walnut: return Self.walnut(t, pouches: pouches).pleased; default: return false } }

    // ---- drawings
    static func draw(_ c: CGContext, _ a: Animator) {
        if a.toy == .wheel { drawWheel(c, a); return }
        if a.toy == .walnut { drawWalnut(c, a); return }
        let s = a.toy.spot(a.toyTime), h = a.heading, k = CGFloat(a.toyShow)
        func on(_ v: V3) -> CGPoint { CGPoint(x: 120 + CGFloat(v.x * cos(h) - v.y * sin(h)), y: 58 + CGFloat((v.x * sin(h) + v.y * cos(h)) * 0.42 + v.z * 0.9075)) }
        let p = on(s.p), low = on(V3(s.p.x, s.p.y, 0)), far = max(0.4, 1 - CGFloat(s.p.z) / 90)
        c.saveGState(); c.setFillColor(NSColor(white: 0, alpha: 0.15 * k * far).cgColor); let w: CGFloat = a.toy == .fish ? 26 : 19; c.fillEllipse(in: CGRect(x: low.x - w / 2 * far + 2, y: low.y - 4, width: w * far, height: 6.5 * far)); c.restoreGState()
        if a.toy == .feather {                                  // the string goes up and fades
            let top = CGPoint(x: 120 + (p.x - 120) * 0.45, y: CGFloat(canvasH) - 4)
            for i in 0..<14 { let f = CGFloat(i) / 14, g = CGFloat(i + 1) / 14; c.setStrokeColor(NSColor(hex: "8A6A5A").withAlphaComponent((1 - f) * 0.9 * k).cgColor); c.setLineWidth(1.3)
                func at(_ q: CGFloat) -> CGPoint { CGPoint(x: p.x + (top.x - p.x) * q * q, y: p.y + (top.y - p.y) * q) }; c.move(to: at(f)); c.addLine(to: at(g)); c.strokePath() }
        }
        c.saveGState(); c.translateBy(x: p.x, y: p.y); c.scaleBy(x: k * (s.back ? -1 : 1), y: k); c.rotate(by: CGFloat(s.turn) * (cos(h) <= 0 ? -1 : 1)); a.toy.paint(c, CGFloat(a.toyTime)); c.restoreGState()
    }
    /// On the floor, then between the paws. It follows the real paws, not the clock, so it never slips out of them.
    static func drawWalnut(_ c: CGContext, _ a: Animator) {
        let n = walnut(a.toyTime, pouches: a.kin?.pouches ?? true), h = a.heading + a.spin, k = CGFloat(a.toyShow); guard let u = n.u else { return }
        func on(_ v: V3) -> CGPoint { CGPoint(x: 120 + CGFloat(v.x * cos(h) - v.y * sin(h)), y: 58 + CGFloat((v.x * sin(h) + v.y * cos(h)) * 0.42 + v.z * 0.9075)) }
        let paws = (a.pose.fl + a.pose.fr) / 2 + V3(5, 0, 1), v = nutFloor + (paws - nutFloor) * n.held + V3(-3, 0, 5) * n.stuffed, p = on(v)
        let far = max(0, 1 - CGFloat(v.z) / 26), low = on(V3(v.x, v.y, 0)), size = k * CGFloat(smooth(u / 0.25) * (1 - n.stuffed) * n.size)
        c.saveGState(); defer { c.restoreGState() }
        c.setFillColor(NSColor(white: 0, alpha: 0.15 * k * far).cgColor); c.fillEllipse(in: CGRect(x: low.x - 8, y: low.y - 4, width: 20, height: 6.5))
        if n.gnaw { for i in 0..<4 {                          // crumbs
            let q = frac(a.toyTime * 1.9 + Float(i) * 0.27), side: Float = i % 2 == 0 ? 1 : -1, d = on(v + V3(4 + 5 * q, side * (3 + Float(i) + 7 * q), 5 + 6 * q - 32 * q * q)), r = CGFloat(1.5 - 0.6 * q)
            c.setFillColor(NSColor(hex: i < 2 ? "A8703C" : "E8C48E").withAlphaComponent(k * CGFloat(1 - q * q)).cgColor); c.fillEllipse(in: CGRect(x: d.x - r, y: d.y - r, width: 2 * r, height: 2 * r))
        } }
        guard size > 0.02 else { return }
        c.translateBy(x: p.x, y: p.y); c.scaleBy(x: size, y: size); c.rotate(by: CGFloat(0.35 + n.turn)); Plaything.walnut.paint(c, 0)
    }
    static let nutFloor = V3(37, 0, 7.5)
    /// The runner is inside the wheel: all of it is drawn behind, except the near rim, which passes in front (`near`).
    static func drawWheel(_ c: CGContext, _ a: Animator, near: Bool = false) {
        let h = a.heading + a.spin, r = wheelSize(a.kin), k = CGFloat(a.toyShow), turn = wheel(a.toyTime, flip: a.flips).turn, far: Float = cos(h) < 0 ? -13 : 13
        func on(_ x: Float, _ y: Float, _ z: Float) -> CGPoint { CGPoint(x: 120 + CGFloat(x * cos(h) - y * sin(h)) * k, y: 58 + CGFloat((x * sin(h) + y * cos(h)) * 0.42 + z * 0.9075) * k) }
        func rim(_ y: Float, _ g: Float, _ q: Float) -> CGPoint { on(q * cos(g), y, r + q * sin(g)) }
        func ring(_ y: Float) -> CGPath { let p = CGMutablePath(); for i in 0...72 { let v = rim(y, Float(i) / 36 * .pi, r + 2.5); if i == 0 { p.move(to: v) } else { p.addLine(to: v) } }; p.closeSubpath(); return p }
        func bar(_ l: [(CGPoint, CGPoint)]) -> CGPath { let p = CGMutablePath(); for (u, v) in l { p.move(to: u); p.addLine(to: v) }; return p }
        func stroke(_ p: CGPath, _ hex: String, _ w: CGFloat) { c.addPath(p); c.setStrokeColor(NSColor(hex: hex).cgColor); c.setLineWidth(w * k); c.strokePath() }
        let step = 2 * Float.pi / 26, axle = on(0, far * 1.25, r), white = "FAFAF7", rimColour = Look.now.accentHex
        let stand = bar([(axle, on(-r * 0.62, far * 1.25, -5)), (axle, on(r * 0.62, far * 1.25, -5)), (on(-r * 0.74, far * 1.25, -5), on(r * 0.74, far * 1.25, -5))])
        let spokes = bar((0..<6).map { (rim(far, 0, 0), rim(far, turn + Float($0) * .pi / 3, r)) }), rungs = bar((0..<26).map { let g = turn + Float($0) * step; return (rim(far, g, r + 1.5), rim(-far, g, r + 1.5)) })
        c.saveGState(); defer { c.restoreGState() }; c.setLineCap(.round); c.setLineJoin(.round)
        let grown = a.toyShow > 0.93      // while it pops in or away it is too small to stand around anyone, so the near rim stays behind too
        if near { if grown { stroke(ring(-far), white, 9); stroke(ring(-far), rimColour, 4.6) }; return }
        if !grown { stroke(ring(-far), white, 9); stroke(ring(-far), rimColour, 4.6) }
        c.setFillColor(NSColor(white: 0, alpha: 0.13 * k).cgColor); let low = on(0, 0, -4), w = CGFloat(r) * 1.7 * k; c.fillEllipse(in: CGRect(x: low.x - w / 2 + 4, y: low.y - 7 * k, width: w, height: 13 * k))
        for p in [stand, ring(far), rungs, spokes] { stroke(p, white, p === stand || p === spokes || p === rungs ? 6 : 9) }
        stroke(stand, "8A6A5A", 3); stroke(spokes, "D9C7AE", 2); stroke(ring(far), rimColour, 4.6); stroke(rungs, "E9DAC3", 2.8)
        c.setFillColor(NSColor(hex: rimColour).cgColor); c.fillEllipse(in: CGRect(x: axle.x - 4.5 * k, y: axle.y - 4.5 * k, width: 9 * k, height: 9 * k))
    }
    /// One toy around (0, 0), about 26 units wide.
    func paint(_ c: CGContext, _ t: CGFloat) {
        c.setLineCap(.round); c.setLineJoin(.round)
        func pt(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: x, y: y) }
        func path(_ f: (CGMutablePath) -> Void) -> CGPath { let p = CGMutablePath(); f(p); return p }
        func oval(_ x: CGFloat, _ y: CGFloat, _ rx: CGFloat, _ ry: CGFloat) -> CGPath { CGPath(ellipseIn: CGRect(x: x - rx, y: y - ry, width: 2 * rx, height: 2 * ry), transform: nil) }
        func edge(_ l: [CGPath]) { c.setStrokeColor(NSColor(hex: "FAFAF7").cgColor); c.setLineWidth(3.6); for p in l { c.addPath(p); c.strokePath() } }
        func fill(_ p: CGPath, _ k: String) { c.addPath(p); c.setFillColor(NSColor(hex: k).cgColor); c.fillPath(); c.addPath(p); c.setStrokeColor(NSColor(white: 0, alpha: 0.22).cgColor); c.setLineWidth(0.7); c.strokePath() }
        func line(_ p: CGPath, _ k: String, _ w: CGFloat, _ al: CGFloat = 1) { c.addPath(p); c.setStrokeColor(NSColor(hex: k).withAlphaComponent(al).cgColor); c.setLineWidth(w); c.strokePath() }
        switch self {
        case .mouse:
            let wag = sin(t * 14) * 3
            let tail = path { $0.move(to: pt(-10, -2)); $0.addCurve(to: pt(-23, 1 + wag), control1: pt(-15, -5), control2: pt(-18, 5 - wag)) }
            let body = path { $0.move(to: pt(13, -2)); $0.addCurve(to: pt(-11, -4), control1: pt(8, 11), control2: pt(-11, 12)); $0.addCurve(to: pt(13, -2), control1: pt(-9, -6), control2: pt(10, -6)); $0.closeSubpath() }
            let key = path { p in let w = 1.2 + abs(cos(t * 9)) * 3.4; p.move(to: pt(-3, 6)); p.addLine(to: pt(-3, 10)); p.addEllipse(in: CGRect(x: -3 - w, y: 10, width: w, height: 4.4)); p.addEllipse(in: CGRect(x: -3, y: 10, width: w, height: 4.4)) }
            edge([tail, body, oval(3.5, 6, 3.6, 3.8), key]); line(tail, "E58B98", 1.8); line(key, "D9A02B", 1.7); fill(body, "9AA6B5"); fill(oval(3.5, 6, 3.6, 3.8), "B9C3CF"); fill(oval(3.7, 5.8, 2, 2.2), "F0A9B4")
            c.setFillColor(NSColor(hex: "1D1D1F").cgColor); c.addPath(oval(8, 1.6, 1.2, 1.4)); c.fillPath(); fill(oval(13, -1.6, 1.4, 1.3), "E58B98")
        case .feather:
            func plume(_ g: CGFloat, _ l: CGFloat) -> CGPath { var m = CGAffineTransform(rotationAngle: g); return path { $0.move(to: pt(0, 0)); $0.addCurve(to: pt(0, -l), control1: pt(-6.5, -l * 0.35), control2: pt(-4, -l * 0.9)); $0.addCurve(to: pt(0, 0), control1: pt(4, -l * 0.9), control2: pt(6.5, -l * 0.35)); $0.closeSubpath() }.copy(using: &m)! }
            let f = sin(t * 11) * 0.06, l = [plume(-0.62 - f, 15), plume(0.62 + f, 15), plume(0, 19)]
            edge(l + [oval(0, 0, 2.8, 2.8)]); for (p, k) in zip(l, ["37A6A0", "F0A33A", "E0567A"]) { fill(p, k) }
            for g in [-0.62 - f, 0.62 + f, 0] { line(path { $0.move(to: pt(0, 0)); $0.addLine(to: pt(sin(g) * 11, -cos(g) * 11)) }, "FFFFFF", 0.9, 0.7) }
            fill(oval(0, 0, 2.8, 2.8), "7A4B2E")
        case .wheel:
            let rim = oval(0, 1.5, 12, 12), stand = path { $0.move(to: pt(-8, -14)); $0.addLine(to: pt(0, 1.5)); $0.addLine(to: pt(8, -14)); $0.move(to: pt(-10, -14)); $0.addLine(to: pt(10, -14)) }
            edge([stand, rim]); line(stand, "8A6A5A", 2.2)
            line(path { p in for i in 0..<6 { let g = t + CGFloat(i) * .pi / 3; p.move(to: pt(0, 1.5)); p.addLine(to: pt(cos(g) * 11, 1.5 + sin(g) * 11)) } }, "D9C7AE", 1.4); line(rim, Look.now.accentHex, 3); fill(oval(0, 1.5, 2.6, 2.6), Look.now.accentHex)
        case .walnut:
            let shell = oval(0, 0, 9.2, 8), dark = "8A5930"
            edge([shell]); fill(shell, "CB9559"); c.saveGState(); c.addPath(shell); c.clip()
            c.addPath(oval(-2.5, 4, 5.5, 3)); c.setFillColor(NSColor(hex: "E3B77E").withAlphaComponent(0.75).cgColor); c.fillPath()
            for (a, b, d) in [(pt(-7, 3.5), pt(-4.5, 1.8), pt(-3.5, 4.6)), (pt(-1.5, 6.5), pt(0, 2.4), pt(2.5, 4.4)), (pt(4.6, 5), pt(4.4, 2.2), pt(7.4, 2.4)), (pt(-7, -3.2), pt(-4.6, -1.8), pt(-3.6, -4.8)), (pt(-1, -3), pt(1.4, -5), pt(2, -6.6)), (pt(4, -2.8), pt(5, -4.6), pt(7, -2.8))] {
                line(path { $0.move(to: a); $0.addQuadCurve(to: d, control: b) }, dark, 1, 0.65)
            }
            c.restoreGState()
            line(path { $0.move(to: pt(-9, 0)); $0.addCurve(to: pt(9, 0), control1: pt(-3, 1.6), control2: pt(3, -1.6)) }, dark, 1.6)      // the seam
        case .fish:
            let w = sin(t * 13) * 2, fin = path { $0.move(to: pt(-8, 0)); $0.addLine(to: pt(-16.5, 6.5 + w)); $0.addQuadCurve(to: pt(-16.5, -6.5 + w), control: pt(-12.5, w)); $0.closeSubpath() }
            let body = path { $0.move(to: pt(14, 0)); $0.addCurve(to: pt(-10, 0), control1: pt(8, 10.5), control2: pt(-4, 9)); $0.addCurve(to: pt(14, 0), control1: pt(-4, -9), control2: pt(8, -10.5)); $0.closeSubpath() }
            edge([fin, body]); fill(fin, "F08A4B"); fill(body, "4FA9D8")
            for x in [-4.5, -0.5, 3.5] as [CGFloat] { line(path { $0.move(to: pt(x, 4.6)); $0.addQuadCurve(to: pt(x, -4.6), control: pt(x + 2.6, 0)) }, "FFFFFF", 1.2, 0.75) }
            line(path { $0.move(to: pt(7.6, 3)); $0.addLine(to: pt(10, 0.6)); $0.move(to: pt(10, 3)); $0.addLine(to: pt(7.6, 0.6)) }, "1D1D1F", 1.1)
        default:
            let k = Look.now.accentHex, o = oval(0, 0, 8.5, 8.5), end = path { $0.move(to: pt(6, -6)); $0.addCurve(to: pt(17, -5), control1: pt(10, -11), control2: pt(12, -1)) }
            edge([o, end]); line(end, k, 1.5); fill(o, k); c.saveGState(); c.addPath(o); c.clip()
            for (a, b, d, w) in [(pt(-2, -8), pt(-6, -1), pt(-1, 8), false), (pt(2, -8), pt(-1, -1), pt(4, 7), false), (pt(-8, 3), pt(1, 8), pt(8, 1), true), (pt(-8, -1), pt(1, 4), pt(8, -2), true), (pt(-7, -5), pt(1, 0), pt(7, -5), true)] {
                line(path { $0.move(to: a); $0.addQuadCurve(to: d, control: b) }, w ? "FFFFFF" : "000000", 1, w ? 0.6 : 0.25)
            }
            c.restoreGState()
        }
    }
    /// For the tiles in the settings.
    static func picture(_ k: Plaything, _ side: CGFloat) -> NSImage {
        NSImage(size: NSSize(width: side, height: side), flipped: false) { r in
            guard let c = NSGraphicsContext.current?.cgContext else { return false }
            let one = r.width / 38
            if k == .any {
                for (i, t) in real.enumerated() { c.saveGState(); c.translateBy(x: side * (i % 2 == 0 ? 0.27 : 0.73), y: side * (i < 2 ? 0.74 : 0.25)); c.scaleBy(x: one * 0.52, y: one * 0.52); if t == .feather { c.translateBy(x: 0, y: 9) }; t.paint(c, 0.1); c.restoreGState() }
            } else if k == .none { c.setStrokeColor(NSColor(white: 0, alpha: 0.35).cgColor); c.setLineWidth(2); let o = r.insetBy(dx: side * 0.26, dy: side * 0.26); c.strokeEllipse(in: o); c.move(to: CGPoint(x: side * 0.33, y: side * 0.33)); c.addLine(to: CGPoint(x: side * 0.67, y: side * 0.67)); c.strokePath() }
            else if k == .wheel {      // stands for both of a rodent's pastimes
                c.translateBy(x: side * 0.44, y: side * 0.54); c.scaleBy(x: one, y: one); k.paint(c, 0.1); c.translateBy(x: 11, y: -10.5); c.scaleBy(x: 0.72, y: 0.72); c.rotate(by: 0.35); Plaything.walnut.paint(c, 0)
            } else { c.translateBy(x: side / 2 + (k == .mouse ? 3 : 0) * one, y: side / 2 + (k == .feather ? 9 : k == .mouse ? -3 : 0) * one); c.scaleBy(x: one * 1.05, y: one * 1.05); k.paint(c, 0.1) }
            return true
        }
    }
}

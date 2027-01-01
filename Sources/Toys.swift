import AppKit
import simd

/// What the character plays with when it is left alone.
enum Plaything: String, CaseIterable, Identifiable {
    case none, any, yarn, mouse, feather, fish
    var id: String { rawValue }
    var label: String { L("toy.\(rawValue)") }
    static let real: [Plaything] = [.yarn, .mouse, .feather, .fish]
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
        let y = spot(t).p.y, z = spot(t).p.z, floor = Pose.floor
        var root = V3(-13, 0, -4), up: Float = 0.35, curl: Float = 0.1, side = sin(t * 5) * 0.6
        switch self {
        case .mouse:
            let u = fmod(t, 5.6)
            root = V3(-13, 0, 3); up = 1
            if u < 2.8 {                                        // low in front, back end wiggling
                let w: Float = u > 1.7 ? 1 : 0.3
                p.hip = V3(-18, sin(t * 17) * 2.6 * w, 34); p.chest = V3(11, 0, 20); p.head = V3(21, y * 0.22, 39); p.headPitch = -0.12; p.headYaw = y * 0.034
                p.fl = V3(26, 7.5, floor); p.fr = V3(26, -7.5, floor); side = sin(t * 9) * 0.5
            } else if u < 3.1 {                                 // jump
                p.lift = 15 * sin((u - 2.8) / 0.3 * .pi); p.squash = 0.07
                p.hip = V3(-15, 0, 34); p.chest = V3(18, 0, 32); p.head = V3(29, 0, 54); p.headPitch = -0.25; p.fl = V3(36, 7, 20); p.fr = V3(36, -7, 20); p.flToes = -0.2; p.frToes = -0.2
            } else if u < 4.6 {                                 // got it
                let b = sin(t * 12) * 1.3
                p.hip = V3(-18, 0, 36); p.chest = V3(15, 0, 20); p.head = V3(25.5, 0, 39 + b); p.headPitch = -0.3 + b * 0.04; p.headRoll = sin(t * 6) * 0.12
                p.fl = V3(41, 6.5, 7); p.fr = V3(41, -6.5, 7); p.squash = u < 3.25 ? -0.1 : 0; side = sin(t * 11) * 0.5
            } else {                                            // let it go
                p.hip = V3(-17, 0, 29); p.chest = V3(12, 0, 30); p.head = V3(21, 0, 54); p.headRoll = 0.2; p.headPitch = -0.1; p.fl = V3(24, 8.5, floor); p.fr = V3(20, -8.5, floor)
            }
        case .feather:
            let c = t / 0.7, q = frac(c), jump = Int(c) % 4 == 3, left = y > 0
            p.hip = V3(-7, 0, 16); p.chest = V3(3.5, 0, 38); p.head = V3(10, y * 0.18, 67); p.hipR = 1.41; p.midR = 1.28; p.chestR = 1.13; p.bib = 0.4
            p.fl = V3(18, 8, floor); p.fr = V3(18, -8, floor); p.hl = V3(8, 17.5, floor); p.hr = V3(8, -17.5, floor); p.headYaw = y * 0.03; p.headPitch = 0.1 + (z - 47) * 0.02; p.headRoll = y * 0.01
            if jump, q < 0.6 {
                let k = sin(q / 0.6 * .pi); p.lift = 9 * k; p.hip.z += 8 * k; p.squash = 0.06 * k; p.fl = V3(31, y + 5, z - 8); p.fr = V3(31, y - 5, z - 8); p.flToes = 0.6; p.frToes = 0.6
            } else {
                let hit = q < 0.45, to = hit ? V3(30, y, z - 6 + 6 * cos(q / 0.45 * .pi)) : V3(23, left ? 8 : -8, 27), toes: Float = hit ? 0.5 : -0.5
                if left { p.fl = to; p.flToes = toes } else { p.fr = to; p.frToes = toes }
            }
        case .fish:
            let u = fmod(t, 6.4)
            if u < 2.1 {
                let q = frac(u / 0.7), left = Int(u / 0.7) % 2 == 0
                crouch(&p); p.head.z += (z - 6) * 0.35; p.headPitch = -0.3 + (z - 6) * 0.025
                let paw = q < 0.25 ? V3(38, left ? 3 : -3, 9) : V3(28, left ? 7 : -7, floor + 14 * smooth((q - 0.6) / 0.3)); if left { p.fl = paw } else { p.fr = paw }
            } else if u < 5.4 {                                 // on its back, hugging and kicking
                let k = sin(t * 15) * 6
                p.rollX = .pi * 0.92; p.lift = 2; p.hip = V3(-18, 0, 33); p.chest = V3(13, 0, 34); p.head = V3(32, 0, 32); p.headPitch = -0.6; p.headYaw = 0.3
                p.fl = V3(10, 9, -1); p.fr = V3(10, -9, -1); p.hl = V3(-15 + k, 8, 3); p.hr = V3(-15 - k, -8, 3); p.flToes = -0.7; p.frToes = -0.7; p.hlToes = -0.9; p.hrToes = -0.9
                root = V3(-14, 0, 0); up = 0; curl = 0.03
            } else { crouch(&p) }
        default:
            let (a, q, high) = Self.bat(t)
            crouch(&p); p.head.y = y * 0.3; p.headYaw = y * 0.035; p.headRoll = -y * 0.008
            if high { p.head.z += (z - 8) * 0.3; p.headPitch += (z - 8) * 0.022 }
            let hit = V3(36, a * (12 - 10 * min(1, q / 0.25)), 11), wait = V3(30, -a * 13, 7 + 11 * smooth((q - 0.45) / 0.3))
            if q < 0.35 { if a > 0 { p.fl = hit } else { p.fr = hit } }
            if q > 0.45 { if a > 0 { p.fr = wait; p.frToes = -0.4 } else { p.fl = wait; p.flToes = -0.4 } }
        }
        p.tail(root, up: up, curl: curl, side: side, bend: sin(t * 5 - 0.9) * 0.12)
    }
    private func crouch(_ p: inout Pose) {
        p.hip = V3(-11, 0, 17); p.chest = V3(6, 0, 30); p.head = V3(18, 0, 54); p.hipR = 1.35; p.midR = 1.24; p.chestR = 1.1; p.bib = 0.6; p.headPitch = -0.22
        p.fl = V3(19, 8, Pose.floor); p.fr = V3(19, -8, Pose.floor); p.hl = V3(1, 16, Pose.floor); p.hr = V3(1, -16, Pose.floor)
    }
    func happy(_ t: Float) -> Bool { switch self { case .mouse: let u = fmod(t, 5.6); return u > 3.2 && u < 4.6; case .fish: let u = fmod(t, 6.4); return u > 2.6 && u < 5.3; default: return false } }

    // ---- drawings
    static func draw(_ c: CGContext, _ a: Animator) {
        let s = a.toy.spot(a.toyTime), h = a.heading, k = CGFloat(a.toyShow)
        func on(_ v: V3) -> CGPoint { CGPoint(x: 120 + CGFloat(v.x * cos(h) - v.y * sin(h)), y: 58 + CGFloat((v.x * sin(h) + v.y * cos(h)) * camS + v.z * camC)) }
        let p = on(s.p), low = on(V3(s.p.x, s.p.y, 0)), far = max(0.4, 1 - CGFloat(s.p.z) / 90)
        c.saveGState(); c.setFillColor(NSColor(white: 0, alpha: 0.15 * k * far).cgColor); let w: CGFloat = a.toy == .fish ? 26 : 19; c.fillEllipse(in: CGRect(x: low.x - w / 2 * far + 2, y: low.y - 4, width: w * far, height: 6.5 * far)); c.restoreGState()
        if a.toy == .feather {                                  // the string goes up and fades
            let top = CGPoint(x: 120 + (p.x - 120) * 0.45, y: CGFloat(canvasH) - 4)
            for i in 0..<14 { let f = CGFloat(i) / 14, g = CGFloat(i + 1) / 14; c.setStrokeColor(NSColor(hex: "8A6A5A").withAlphaComponent((1 - f) * 0.9 * k).cgColor); c.setLineWidth(1.3)
                func at(_ q: CGFloat) -> CGPoint { CGPoint(x: p.x + (top.x - p.x) * q * q, y: p.y + (top.y - p.y) * q) }; c.move(to: at(f)); c.addLine(to: at(g)); c.strokePath() }
        }
        c.saveGState(); c.translateBy(x: p.x, y: p.y); c.scaleBy(x: k * (s.back ? -1 : 1), y: k); c.rotate(by: CGFloat(s.turn) * (cos(h) <= 0 ? -1 : 1)); a.toy.paint(c, CGFloat(a.toyTime)); c.restoreGState()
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
            else { c.translateBy(x: side / 2 + (k == .mouse ? 3 : 0) * one, y: side / 2 + (k == .feather ? 9 : k == .mouse ? -3 : 0) * one); c.scaleBy(x: one * 1.05, y: one * 1.05); k.paint(c, 0.1) }
            return true
        }
    }
}

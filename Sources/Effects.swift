import AppKit

/// Hand-drawn extras around the character: speech bubble, Zzz, hearts, stars, tap marks.
enum Effects {
    static func active(_ a: Animator) -> Bool {
        if a.toyShow > 0.02 { return true }
        switch a.act {
        case .leftPaw, .rightPaw, .bothPaws, .sleep, .meow, .purr, .fall: return true
        case .wake: return a.t < 0.3
        default: return false
        }
    }

    /// Where a paw has come down a ring runs out over the ground, quickly at first, and fades. It lies under the cat.
    static func wave(_ a: Animator) -> (box: CGRect, fill: CGColor, rim: CGColor)? {
        let u = CGFloat(a.time - a.landed) / 0.5; guard u >= 0, u < 1 else { return nil }
        let q = 1 - u, r = 48 * (1 - q * q * q * q), p = Follower.paw(a.heading, 1), at = a.landedAt.map { CGPoint(x: CGFloat($0.x), y: CGFloat($0.y)) } ?? p, low = CGFloat(camS)
        return (CGRect(x: 120 + at.x - r, y: 58 + at.y - r * low, width: 2 * r, height: 2 * r * low), NSColor(white: 0, alpha: 0.075 * q).cgColor, NSColor(hex: "F6F6F3").withAlphaComponent(0.95 * q * q).cgColor)
    }
    static func wave(_ c: CGContext, _ a: Animator) {
        guard let w = wave(a) else { return }
        c.setFillColor(w.fill); c.fillEllipse(in: w.box); c.setStrokeColor(w.rim); c.setLineWidth(1.6); c.strokeEllipse(in: w.box)
    }

    static func draw(_ c: CGContext, _ a: Animator, _ f: RigFrame, _ s: Style, bones: Bool = false) {
        let t = CGFloat(a.t), head = CGPoint(x: CGFloat(f.head.x), y: CGFloat(f.head.y)), top = CGFloat(f.earTop.y)
        let accent = NSColor(hex: s.accent), white = NSColor(hex: "FAFAF7"), ink = NSColor(hex: "2B2B2B"), side: CGFloat = cos(a.heading) <= 0 ? 1 : -1      // which way its body is, seen from its head
        func rise(_ x: CGFloat) -> CGFloat { let k = min(max(x, 0), 1); return k * k * (3 - 2 * k) }
        c.setLineCap(.round); c.setLineJoin(.round)
        if a.toyShow > 0.02 { Plaything.draw(c, a) }
        switch a.act {
        case .leftPaw, .rightPaw, .bothPaws:
            // Five short strokes shoot out over the ground around the paw. The one that would lie on the leg is left out.
            let k = (t - CGFloat(Animator.contact)) / 0.15, on = 1 - rise((k - 0.65) / 0.35), r0 = 11 + 12 * k * (2 - k), low = CGFloat(camS)
            guard k >= 0, k < 1 else { break }
            for i in -2...2 {
                let g = CGFloat(a.heading) + CGFloat(i) * .pi / 5, r1 = r0 + (i % 2 == 0 ? 9.8 : 6.6), x = cos(g), y = sin(g) * low
                if sin(g) > 0.8 { continue }
                line(c, [CGPoint(x: CGFloat(f.paw.x) + x * r0, y: CGFloat(f.paw.y) + y * r0), CGPoint(x: CGFloat(f.paw.x) + x * r1, y: CGFloat(f.paw.y) + y * r1)], ink.withAlphaComponent(on), 2, halo: white.withAlphaComponent(on))
            }
        case .sleep where t > 1.06, .wake where t < 0.25:
            // Every 1.2 seconds a Z leaves the ears and drifts up. It grows and leans over on its way. When the cat wakes up they are gone at once.
            let show = a.act == .sleep ? rise((t - 1.06) / 0.12) : 1 - t / 0.25
            for i in 0..<3 {
                let age = (CGFloat(a.time) + CGFloat(i) * 1.2).truncatingRemainder(dividingBy: 3.6)
                guard age < 3.34 else { continue }
                let p = CGPoint(x: head.x + side * (19.9 + 4.96 * age + 2.3 * sin(1.96 * age)), y: head.y + 22.6 + 9.43 * age)
                snore(c, p, 4.5 + 1.55 * age, NSColor(white: 0.23, alpha: show * min(1, age * 2.4, (3.34 - age) * 1.5)), white, side * (0.09 * age - 0.02))
            }
        case .meow:
            // It pops up in front of the ears and shrinks away again.
            let grow = 1 - pow(1 - min(1, max(0, (t - 0.028) / 0.166)), 2), k = grow - pow(max(0, (t - 0.749) / 0.262), 2), loud = 0.65 + 0.5 * CGFloat(a.loudness), size = loud * k
            guard k > 0.4 else { break }
            c.saveGState(); c.setAlpha(min(1, 4 * k - 1.6))
            let left: CGFloat = cos(CGFloat(a.heading)) > 0.2 ? 1 : -1
            let font = bubbleFont(18, s.says), w = max(60, (s.says as NSString).size(withAttributes: [.font: font]).width + 20)
            let half = w / 2 * loud
            let cx = min(max(head.x + left * 28.5, half + 4), CGFloat(canvasW) - half - 4), cy = min(top + 28.8, CGFloat(canvasH) - 3 - 17 * size)
            c.translateBy(x: cx, y: cy); c.scaleBy(x: size, y: size)
            for (x, y, r) in [(-left * 15.1, -21.6, 4.1), (-left * 20.8, -29, 2.3)] as [(CGFloat, CGFloat, CGFloat)] { oval(c, CGRect(x: x - r, y: y - r * 0.76, width: 2 * r, height: 1.52 * r), 1.8, halo: 1.9) }
            oval(c, CGRect(x: -w / 2, y: -15.4, width: w, height: 30.8), 2.6)
            text(c, s.says, at: .zero, size: 18, color: NSColor(white: 0.04, alpha: 1), halo: nil, tilt: 0.03)
            c.restoreGState()
        case .purr:
            // Hearts beside the ears, two on one side and then one on the other, and a hum around the body.
            let show = rise((t - 0.4) / 0.25) * (1 - rise((t - 2.22) / 0.25))
            for i in -2..<6 {
                let k = (t - CGFloat(i) * 0.425) / 1.2, way: CGFloat = (i + 6) % 3 == 2 ? -1 : 1
                guard k > 0, k < 1, show > 0 else { continue }
                let x = head.x + way * (26 + 9 * k * k) + 1.2 * sin(k * 8 + CGFloat(i)), on = show * min(1, k * 8) * (1 - rise((k - 0.72) / 0.28))
                heart(c, CGPoint(x: x, y: head.y + 14 + 34 * k), 3.6 + 1.4 * min(1, k * 2.4), accent.withAlphaComponent(on), white.withAlphaComponent(on))
            }
            // Three lines on each side run outwards from whatever is widest, the head or the hips.
            let hum = rise((t - 0.195) / 0.21) * (1 - rise((t - 2.145) / 0.26)), hip = f.bones[5][0], chest = f.bones[5][2]
            for way in [CGFloat(-1), 1] { for i in 0..<3 {
                let u = (1.6 * t + CGFloat(i) / 3).truncatingRemainder(dividingBy: 1), on = hum * rise(u / 0.245) * (1 - rise((u - 0.55) / 0.45))
                let q = CGMutablePath(), x = max(way * head.x + 32.3, way * CGFloat(hip.x) + 24.5) + 12.4 * u, y = CGFloat(chest.y) + 2.5, h = 8.8 + 4.2 * u
                q.move(to: CGPoint(x: way * (x - 1.8), y: y - h)); q.addQuadCurve(to: CGPoint(x: way * (x - 1.8), y: y + h), control: CGPoint(x: way * (x + 1.8), y: y))
                c.addPath(q); c.setStrokeColor(NSColor(white: 0.5, alpha: 0.9 * on).cgColor); c.setLineWidth(1.6); c.strokePath()
            } }
        case .fall where t > 1.835:
            // Stars circle over its head. The ring and the stars grow while they appear.
            let on = rise((t - 1.835) / 0.215) * (1 - rise((t - 3.035) / 0.1)), wide = 0.62 + 0.38 * on
            for i in 0..<5 {
                let g = CGFloat(i) / 5 * 2 * .pi - t * 5.345
                star(c, CGPoint(x: head.x + side * cos(g) * 26 * wide, y: head.y + 41.5 + sin(g) * 10.5 * wide), (3.7 - 0.8 * sin(g)) * (0.25 + 0.75 * on), accent.withAlphaComponent(on), white.withAlphaComponent(on))
            }
        default: break
        }
        if bones {
            let cols = ["E8536B", "4FB3E0", "E8536B", "4FB3E0", "9A6BE8", "E5B437", "62D08C", "62D08C"]
            for (i, b) in f.bones.enumerated() {
                let col = NSColor(hex: cols[i % cols.count]), pts = b.map { CGPoint(x: CGFloat($0.x), y: CGFloat($0.y)) }
                line(c, pts, col, 1.3, halo: nil)
                for p in pts { let r: CGFloat = 1.5; c.setFillColor(.white); c.fillEllipse(in: CGRect(x: p.x - r, y: p.y - r, width: 2 * r, height: 2 * r)); c.setStrokeColor(col.cgColor); c.setLineWidth(0.7); c.strokeEllipse(in: CGRect(x: p.x - r, y: p.y - r, width: 2 * r, height: 2 * r)) }
            }
        }
    }

    private static func line(_ c: CGContext, _ p: [CGPoint], _ col: NSColor, _ w: CGFloat, halo: NSColor?) {
        if let halo { c.addLines(between: p); c.setLineWidth(w + 2.4); c.setStrokeColor(halo.cgColor); c.strokePath() }
        c.addLines(between: p); c.setLineWidth(w); c.setStrokeColor(col.cgColor); c.strokePath()
    }
    private static func oval(_ c: CGContext, _ r: CGRect, _ w: CGFloat, halo: CGFloat = 0) {
        if halo > 0 { c.setStrokeColor(NSColor.white.cgColor); c.setLineWidth(w + 2 * halo); c.strokeEllipse(in: r) }
        c.setFillColor(.white); c.fillEllipse(in: r); c.setStrokeColor(NSColor(white: 0.04, alpha: 1).cgColor); c.setLineWidth(w); c.strokeEllipse(in: r)
        if r.width > 30 { c.setLineWidth(w * 0.55); c.strokeEllipse(in: r.insetBy(dx: -0.6, dy: 1).offsetBy(dx: 1.1, dy: -0.8)) }
    }
    /// The hand-written font has no Chinese, Japanese or Korean, and what macOS puts in its place is thin. The heavy system font suits a shout better.
    static func bubbleFont(_ s: CGFloat, _ t: String = "") -> NSFont { (t.unicodeScalars.contains { $0.value >= 0x2E80 && $0.value < 0x10000 } ? nil : NSFont(name: "ChalkboardSE-Bold", size: s)) ?? .systemFont(ofSize: s, weight: .black) }
    private static func text(_ c: CGContext, _ s: String, at p: CGPoint, size: CGFloat, color: NSColor, halo: NSColor?, tilt: CGFloat) {
        let font = bubbleFont(size, s), lang = NSAttributedString.Key(kCTLanguageAttributeName as String), code = Lang.now?.code ?? "en"      // Chinese and Japanese share characters but not shapes
        c.saveGState(); c.translateBy(x: p.x, y: p.y); c.rotate(by: tilt)
        let old = NSGraphicsContext.current; NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: false)
        let a = NSAttributedString(string: s, attributes: [.font: font, .foregroundColor: color, lang: code]), z = a.size(), at = CGPoint(x: -z.width / 2, y: -z.height / 2)
        if let halo { NSAttributedString(string: s, attributes: [.font: font, .strokeColor: halo.withAlphaComponent(color.alphaComponent * 0.9), .strokeWidth: 22]).draw(at: at) }
        a.draw(at: at)
        NSGraphicsContext.current = old; c.restoreGState()
    }
    private static func shape(_ c: CGContext, _ p: CGPath, _ col: NSColor, _ halo: NSColor) {
        c.addPath(p); c.setStrokeColor(halo.cgColor); c.setLineWidth(2.4); c.strokePath(); c.addPath(p); c.setFillColor(col.cgColor); c.fillPath()
    }
    /// A hand-drawn Z.
    private static func snore(_ c: CGContext, _ o: CGPoint, _ w: CGFloat, _ col: NSColor, _ halo: NSColor, _ g: CGFloat) {
        let h = w * 1.19
        func q(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: o.x + (x * w * cos(g) - y * h * sin(g)) * 0.5, y: o.y + (x * w * sin(g) + y * h * cos(g)) * 0.5) }
        line(c, [q(-1, 0.94), q(1, 1), q(-1, -1), q(1, -0.9)], col, 1.9, halo: halo.withAlphaComponent(col.alphaComponent))
    }
    private static func heart(_ c: CGContext, _ o: CGPoint, _ r: CGFloat, _ col: NSColor, _ halo: NSColor) {
        let p = CGMutablePath(); func q(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: o.x + x * r, y: o.y + y * r) }
        p.move(to: q(0, -1.15)); p.addCurve(to: q(0, 0.62), control1: q(-1.75, 0.05), control2: q(-1.0, 1.55)); p.addCurve(to: q(0, -1.15), control1: q(1.0, 1.55), control2: q(1.75, 0.05)); p.closeSubpath()
        shape(c, p, col, halo)
    }
    private static func star(_ c: CGContext, _ o: CGPoint, _ r: CGFloat, _ col: NSColor, _ halo: NSColor) {
        let p = CGMutablePath()
        for i in 0..<10 { let g = CGFloat(i) / 10 * 2 * .pi + .pi / 2, k = i % 2 == 0 ? r : r * 0.48, q = CGPoint(x: o.x + cos(g) * k, y: o.y + sin(g) * k); i == 0 ? p.move(to: q) : p.addLine(to: q) }
        p.closeSubpath(); shape(c, p, col, halo)
    }
}

import AppKit
import simd

// The superhero film. heroes <scene> [frame] writes raw 1080x1920 frames of one scene (or just one frame) to standard output.
// Each scene is played by the app's own characters and powers, on a world measured in points, y up, with the rooftop at 0.
let scene = Int(CommandLine.arguments[1])!, only = CommandLine.arguments.count > 2 ? Int(CommandLine.arguments[2]) : nil
let W = 1080, H = 1920, fps = 60.0, srgb = CGColorSpace(name: CGColorSpace.sRGB)!
func canvas(_ w: Int, _ h: Int) -> CGContext { CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: srgb, bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)! }
let c = canvas(W, H); c.interpolationQuality = .medium
func col(_ h: String, _ a: CGFloat = 1) -> NSColor { NSColor(hex: h).withAlphaComponent(a) }
func ease(_ x: Double) -> CGFloat { let t = min(max(x, 0), 1); return CGFloat(t * t * (3 - 2 * t)) }
func outBack(_ x: Double) -> CGFloat { let t = min(max(x, 0), 1) - 1; return CGFloat(1 + 2.4 * t * t * t + 1.4 * t * t) }
var seed: UInt64 = 7
func rnd(_ a: CGFloat = 0, _ b: CGFloat = 1) -> CGFloat { seed = seed &* 6364136223846793005 &+ 1442695040888963407; return a + (b - a) * CGFloat(seed >> 40) / CGFloat(1 << 24) }

struct Look { var name: String, line: String, sky: [String], glow: String }
let looks: [Look] = [
    Look(name: "", line: "", sky: ["070718", "1B1B52", "5B3A8E"], glow: "FFE9A8"),
    Look(name: "VOLTPAW", line: "Faster than your Wi-Fi", sky: ["0B0930", "35249A", "24B4EC"], glow: "27C4F5"),
    Look(name: "EMBERFOX", line: "Burns through your to-do list", sky: ["17060F", "8A1C2C", "FF8A2A"], glow: "FF7A1A"),
    Look(name: "FROSTBUN", line: "Keeps your laptop cool", sky: ["061736", "1D5CA6", "A9E2FB"], glow: "8FDCFF"),
    Look(name: "BOULDOR", line: "Clicks that hit hard", sky: ["0E1A15", "35614A", "EDB04C"], glow: "F0B24A"),
    Look(name: "DUSKCLAW", line: "Works the night shift", sky: ["050410", "27175A", "7E52E8"], glow: "8B5CF0"),
    Look(name: "NOVAHOUND", line: "Makes every click shine", sky: ["1A0A3C", "A9327F", "FFC046"], glow: "FFC933"),
    Look(name: "", line: "", sky: ["0B0A2C", "64298C", "FF8C55"], glow: "FFD27A"),
]
let L = looks[scene], lengths = [1.8, 2.3, 2.3, 2.3, 2.3, 2.3, 2.3, 4.9], len = lengths[scene]

// ---- the city
func skyline(_ s: UInt64, _ lo: CGFloat, _ hi: CGFloat, _ wide: ClosedRange<CGFloat>, _ body: NSColor, _ top: NSColor, lit: CGFloat, cell: CGFloat) -> CGImage {
    seed = s; let w = 2160, h = 1300, x = canvas(w, h); var at: CGFloat = 0
    while at < CGFloat(w) {
        var bw = rnd(wide.lowerBound, wide.upperBound); if CGFloat(w) - at - bw < wide.lowerBound { bw = CGFloat(w) - at }
        let bh = rnd(lo, hi), r = CGRect(x: at, y: 0, width: bw, height: bh)
        x.saveGState(); x.clip(to: r); x.drawLinearGradient(CGGradient(colorsSpace: srgb, colors: [body.cgColor, top.cgColor] as CFArray, locations: nil)!, start: CGPoint(x: 0, y: 0), end: CGPoint(x: 0, y: bh), options: .drawsAfterEndLocation)
        x.setFillColor(NSColor(white: 1, alpha: 0.07).cgColor); x.fill(CGRect(x: at, y: 0, width: 5, height: bh)); x.setFillColor(NSColor(white: 0, alpha: 0.18).cgColor); x.fill(CGRect(x: at + bw * 0.72, y: 0, width: bw, height: bh)); x.restoreGState()
        x.setFillColor(top.cgColor)
        switch Int(rnd(0, 5)) {        // rooftops
        case 0: x.fill(CGRect(x: at + bw * 0.45, y: bh, width: 5, height: rnd(40, 120)))
        case 1: x.fill(CGRect(x: at + bw * 0.2, y: bh, width: bw * 0.6, height: 34)); x.fill(CGRect(x: at + bw * 0.34, y: bh + 34, width: bw * 0.32, height: 30))
        case 2: x.move(to: CGPoint(x: at + bw * 0.2, y: bh)); x.addLine(to: CGPoint(x: at + bw * 0.5, y: bh + 90)); x.addLine(to: CGPoint(x: at + bw * 0.8, y: bh)); x.fillPath()
        case 3: let q = at + bw * 0.55; x.fill(CGRect(x: q - 26, y: bh + 24, width: 52, height: 50)); x.fill(CGRect(x: q - 22, y: bh, width: 5, height: 26)); x.fill(CGRect(x: q + 17, y: bh, width: 5, height: 26)); x.move(to: CGPoint(x: q - 32, y: bh + 74)); x.addLine(to: CGPoint(x: q, y: bh + 100)); x.addLine(to: CGPoint(x: q + 32, y: bh + 74)); x.fillPath()
        default: break
        }
        let n = max(1, Int((bw - cell) / (cell * 1.9))), gap = (bw - CGFloat(n) * cell) / CGFloat(n + 1); var y = bh - cell * 2.6
        while y > 0 { for i in 0..<n where rnd() < lit { x.setFillColor(col(["FFE08A", "FFC766", "FFF2C4", L.glow][Int(rnd(0, 3.99))], rnd(0.45, 1)).cgColor); x.fill(CGRect(x: at + gap + CGFloat(i) * (cell + gap), y: y, width: cell, height: cell * 1.35)) }; y -= cell * 2.5 }
        at += bw
    }
    return x.makeImage()!
}
func mix(_ a: String, _ b: String, _ k: CGFloat) -> NSColor { NSColor(hex: a).blended(withFraction: k, of: NSColor(hex: b))! }
let far = skyline(11, 420, 900, 90...190, mix(L.sky[1], L.sky[2], 0.55), mix(L.sky[1], L.sky[2], 0.2), lit: 0.12, cell: 8)
let mid = skyline(29, 260, 720, 130...260, mix(L.sky[1], L.sky[2], 0.12), mix(L.sky[0], L.sky[1], 0.75), lit: 0.3, cell: 13)
let near = skyline(53, 100, 430, 210...400, mix(L.sky[0], L.sky[1], 0.45), mix(L.sky[0], L.sky[1], 0.22), lit: 0.34, cell: 21)
let sky: CGImage = {
    let x = canvas(W, H); x.drawLinearGradient(CGGradient(colorsSpace: srgb, colors: [L.sky[2], L.sky[1], L.sky[0]].map { col($0).cgColor } as CFArray, locations: [0.3, 0.62, 1])!, start: .zero, end: CGPoint(x: 0, y: H), options: [.drawsBeforeStartLocation])
    seed = 3; for _ in 0..<150 { let r = rnd(0.8, 2.8); x.setFillColor(NSColor(white: 1, alpha: rnd(0.2, 0.9)).cgColor); x.fillEllipse(in: CGRect(x: rnd(0, 1080), y: rnd(1150, 1920), width: r * 2, height: r * 2)) }
    let m = scene == 0 ? CGPoint(x: 800, y: 1090) : CGPoint(x: 720, y: 1230)
    x.drawRadialGradient(CGGradient(colorsSpace: srgb, colors: [col(L.glow, 0.75).cgColor, col(L.glow, 0.22).cgColor, col(L.glow, 0).cgColor] as CFArray, locations: [0, 0.4, 1])!, startCenter: m, startRadius: 230, endCenter: m, endRadius: 760, options: [])
    x.setFillColor(mix("FFFDF3", L.glow, 0.22).cgColor); x.fillEllipse(in: CGRect(x: m.x - 250, y: m.y - 250, width: 500, height: 500))
    for (a, b, r) in [(-90, 80, 52), (70, 120, 30), (110, -40, 64), (-50, -110, 38), (-150, -30, 26), (20, 10, 22)] as [(CGFloat, CGFloat, CGFloat)] { x.setFillColor(col(L.glow, 0.28).cgColor); x.fillEllipse(in: CGRect(x: m.x + a - r, y: m.y + b - r, width: 2 * r, height: 2 * r)) }
    for i in 0..<60 { for j in 0..<44 { let y = CGFloat(j) * 26 + 620, r = 9 * max(0, 1 - CGFloat(j) / 40); x.setFillColor(NSColor(white: 1, alpha: 0.085).cgColor); x.fillEllipse(in: CGRect(x: CGFloat(i) * 26 + (j % 2 == 0 ? 0 : 13) - r, y: y - r, width: 2 * r, height: 2 * r)) } }   // comic dots
    return x.makeImage()!
}()
func clouds(_ s: UInt64, _ a: CGFloat) -> CGImage {
    seed = s; let x = canvas(2160, 420)
    for _ in 0..<9 { let cx = rnd(150, 2010), cy = rnd(120, 280); for _ in 0..<9 { let r = rnd(26, 74); x.setFillColor(mix(L.sky[1], L.sky[2], 0.5).withAlphaComponent(a).cgColor); x.fillEllipse(in: CGRect(x: cx + rnd(-130, 130) - r, y: cy + rnd(-16, 20) - r * 0.55, width: 2 * r, height: r * 1.1)) } }
    return x.makeImage()!
}
let cloud = clouds(91, 0.22)

// ---- the players
final class Hero {
    let s: Style, f = Follower(), p = Powers(), path: (Double) -> CGPoint, taps: [(Double, Int)], talk: Double?, k: CGFloat
    var ptr = CGPoint.zero, ground: CGFloat
    private var done = 0, talked = false
    init(_ id: String, k: CGFloat = 1, ground: CGFloat = 0, taps: [(Double, Int)] = [], talk: Double? = nil, _ path: @escaping (Double) -> CGPoint) {
        s = Style.builtins.first { $0.id == id }!; self.k = k; self.ground = ground; self.taps = taps; self.talk = talk; self.path = path
        f.size = k; f.allowSleep = false; ptr = path(0); f.jump(to: CGPoint(x: ptr.x - 30, y: ptr.y))
        let next = path(0.05); if abs(next.x - ptr.x) > 1 { f.anim.heading = next.x > ptr.x ? 0 : .pi; f.anim.play(.run); f.anim.seek(0.1) }      // already running when the scene opens
    }
    func step(_ t: Double, _ dt: Double) {
        var m = MouseSample(); ptr = path(t); m.p = ptr
        if done < taps.count, t >= taps[done].0 { switch taps[done].1 { case 0: m.leftClicks = 1; case 1: m.rightClicks = 1; default: m.otherClicks = 1 }; done += 1 }
        if let w = talk, !talked, t >= w { talked = true; m.volume = 0.75 }
        f.step(dt, m); let g = Follower.paw(f.anim.heading, k)
        p.step(dt, s.power, style: s, feet: f.pos, k: k * 1.12, act: f.anim.act, cue: f.cue, paw: CGPoint(x: f.pos.x + g.x, y: f.pos.y + g.y))
    }
}
struct Cam { var x: CGFloat = 0, y: CGFloat = 110, z: CGFloat = 4.4 }
var heroes: [Hero] = [], hits: [(t: Double, power: CGFloat)] = [], slow: (Double, Double) = (9, 9), cam: (Double) -> Cam = { _ in Cam() }, streaks: (Double) -> CGFloat = { _ in 0 }, titleAt = 0.75
func bounce(_ t: Double, _ every: Double, _ h: CGFloat) -> CGFloat { abs(CGFloat(sin(t / every * .pi))) * h }
switch scene {
case 1:     // Voltpaw never stops
    heroes = [Hero("voltpaw", talk: nil) { t in
        let x: CGFloat = -200 + 440 * CGFloat(t), leap: CGFloat = 70 * sin(CGFloat((t - 0.95) / 0.5) * .pi)
        return CGPoint(x: x, y: t > 0.95 && t < 1.45 ? leap : 0) }]
    cam = { t in
        let run: CGFloat = 440 * CGFloat(t) - 200, behind: CGFloat = 175 * (1 - ease(t / 0.55)), away: CGFloat = 150 * ease((t - 1.75) / 0.4)
        return Cam(x: run - 62 + behind - away, y: 98 + 14 * ease((t - 0.7) / 0.4), z: 4.0 + 0.6 * ease(t / 0.8)) }
    streaks = { _ in 1 }; slow = (0.85, 1.35); titleAt = 0.8
case 2:     // Emberfox comes in from the right and sets off the fireworks
    heroes = [Hero("emberfox", taps: [(1.0, 2), (1.35, 0), (1.62, 2)]) { t in let x: CGFloat = 330 - 350 * ease(t / 0.85); return CGPoint(x: x, y: 0) }]
    cam = { t in Cam(x: 140 - 118 * ease(t / 0.8), y: 96, z: 4.2 + 0.7 * ease((t - 0.7) / 1.4)) }; hits = [(1.05, 14), (1.4, 8), (1.67, 18)]; streaks = { t in 1 - ease((t - 0.6) / 0.3) }; slow = (1.05, 1.3); titleAt = 0.95
case 3:     // Frostbun hops
    heroes = [Hero("frostbun", taps: [(0.5, 0), (1.0, 1), (1.5, 2)]) { t in t < 1.5 ? CGPoint(x: -190 + 150 * CGFloat(t), y: bounce(t, 0.5, 84)) : CGPoint(x: 35, y: 0) }]
    cam = { t in Cam(x: -120 + 135 * ease(t / 1.6), y: 108, z: 4.3 + 0.5 * ease((t - 1.2) / 1.0)) }; hits = [(0.52, 7), (1.02, 7), (1.52, 15)]; slow = (1.55, 1.8); titleAt = 0.8
case 4:     // Bouldor drops from the sky
    heroes = [Hero("bouldor", k: 1.12, taps: [(0.43, 2), (1.3, 2)]) { t in
        let u = CGFloat(t / 0.27), jump: CGFloat = 80 * sin(CGFloat((t - 0.75) / 0.35) * .pi)
        return CGPoint(x: 0, y: t < 0.27 ? 420 * (1 - u * u) : (t > 0.75 && t < 1.1 ? jump : 0)) }]
    cam = { t in Cam(x: -22, y: 104, z: 4.0 + 0.7 * ease((t - 0.35) / 1.6)) }; hits = [(0.46, 34), (1.33, 40)]; slow = (1.35, 1.65); titleAt = 0.55
case 5:     // Duskclaw is everywhere at once
    heroes = [Hero("duskclaw", taps: [(1.42, 0), (1.72, 2)]) { t in
        let q: [(Double, CGFloat, CGFloat)] = [(0, -230, 10), (0.32, 60, 0), (0.48, 60, 0), (0.72, -75, 96), (0.86, -70, 90), (1.15, 48, 0), (9, 48, 0)]
        for i in 1..<q.count where t < q[i].0 { let u = ease((t - q[i - 1].0) / (q[i].0 - q[i - 1].0)); return CGPoint(x: q[i - 1].1 + (q[i].1 - q[i - 1].1) * u, y: q[i - 1].2 + (q[i].2 - q[i - 1].2) * u) }; return .zero }]
    cam = { t in Cam(x: 0 + 14 * ease((t - 0.8) / 0.6), y: 106, z: 3.9 + 0.9 * ease((t - 0.9) / 1.2)) }; hits = [(1.77, 12)]; slow = (0.7, 0.95); titleAt = 1.0
case 6:     // Novahound flies a loop and lands with a bow
    heroes = [Hero("novahound", taps: [(1.25, 2)], talk: 1.62) { t in
        if t < 1.1 { let a = -CGFloat.pi / 2 + CGFloat(t / 1.1) * 2 * .pi, e = 1 - ease(t / 0.35); return CGPoint(x: 86 * cos(a) + 20 - 200 * e, y: 78 + 78 * sin(a)) }; return CGPoint(x: 20, y: 0) }]
    cam = { t in Cam(x: 4, y: 112, z: 3.7 + 0.9 * ease((t - 0.9) / 1.1)) }; hits = [(1.3, 13)]; slow = (1.28, 1.5); titleAt = 0.5
case 7:     // together
    let spots: [(String, CGFloat, CGFloat, Double)] = [("bouldor", -70, 46, -0.2), ("duskclaw", 2, 54, 0.12), ("frostbun", 72, 46, -0.1), ("emberfox", -92, -8, 0.25), ("voltpaw", 0, -18, 0.5), ("novahound", 92, -8, 0.05)]
    heroes = spots.enumerated().map { i, q in Hero(q.0, k: i < 3 ? 0.86 : 0.96, ground: q.2, taps: [(2.25 + Double(i % 3) * 0.05, 2)]) { t in
        let side: CGFloat = i % 2 == 0 ? -1 : 1, u = ease((t - q.3) / 0.95); return CGPoint(x: q.1 - side * 22 + side * 330 * (1 - u), y: q.2 + 46 * sin(.pi * u) * (i % 3 == 1 ? 1 : 0.3)) } }
    cam = { t in Cam(x: 0, y: 118, z: 3.0 + 0.36 * ease((t - 0.3) / 2.0) + 0.02 * CGFloat(t)) }; hits = [(2.32, 24)]
default: cam = { t in Cam(x: 40 * CGFloat(t), y: 260 - 120 * ease((t - 0.1) / 1.7), z: 3.4) }
}

// ---- drawing
var view = Cam(), shake = CGPoint.zero
func S(_ p: CGPoint) -> CGPoint { CGPoint(x: (p.x - view.x) * view.z + 540 + shake.x, y: (p.y - view.y) * view.z + 960 + shake.y) }
func strip(_ i: CGImage, _ f: CGFloat, _ y: CGFloat) { var x = (-view.x * view.z * f).truncatingRemainder(dividingBy: CGFloat(i.width)); if x > 0 { x -= CGFloat(i.width) }; while x < 1080 { c.draw(i, in: CGRect(x: x.rounded() + shake.x * f, y: y + shake.y * f, width: CGFloat(i.width), height: CGFloat(i.height))); x += CGFloat(i.width) } }
func words(_ s: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat, _ fill: NSColor, _ edge: NSColor?, _ width: CGFloat = 0, heavy: NSFont.Weight = .black, slant: CGFloat = 0, alpha: CGFloat = 1, maxW: CGFloat = 980) {
    var f = NSFont.systemFont(ofSize: size, weight: heavy); let w0 = (s as NSString).size(withAttributes: [.font: f]).width; if w0 > maxW { f = .systemFont(ofSize: size * maxW / w0, weight: heavy) }
    c.saveGState(); c.setAlpha(alpha); c.beginTransparencyLayer(auxiliaryInfo: nil); c.translateBy(x: x, y: y); c.concatenate(CGAffineTransform(a: 1, b: 0, c: slant, d: 1, tx: 0, ty: 0)); let line = CTLineCreateWithAttributedString(NSAttributedString(string: s, attributes: [.font: f, .foregroundColor: NSColor.white])), b = CTLineGetBoundsWithOptions(line, .useGlyphPathBounds), path = CGMutablePath()
    for r in CTLineGetGlyphRuns(line) as! [CTRun] { let n = CTRunGetGlyphCount(r); var g = [CGGlyph](repeating: 0, count: n), q = [CGPoint](repeating: .zero, count: n); CTRunGetGlyphs(r, CFRange(), &g); CTRunGetPositions(r, CFRange(), &q)
        let rf = (CTRunGetAttributes(r) as NSDictionary)[kCTFontAttributeName] as! CTFont; for i in 0..<n { if let o = CTFontCreatePathForGlyph(rf, g[i], nil) { path.addPath(o, transform: CGAffineTransform(translationX: q[i].x - b.midX, y: -b.midY)) } } }
    c.setLineJoin(.round)
    if let edge { c.addPath(path.copy(using: [CGAffineTransform(translationX: width * 0.5, y: -width * 0.62)])!); c.setStrokeColor(NSColor(white: 0.04, alpha: 1).cgColor); c.setLineWidth(width * 2); c.strokePath(); c.addPath(path); c.setStrokeColor(edge.cgColor); c.setLineWidth(width * 1.5); c.strokePath() }
    c.addPath(path); c.setFillColor(fill.cgColor); c.fillPath(); c.endTransparencyLayer(); c.restoreGState()
}
extension CGPath { func copy(using t: [CGAffineTransform]) -> CGPath? { var m = t[0]; return copy(using: &m) } }
func arrow(_ p: CGPoint, _ k: CGFloat, _ a: CGFloat) {
    let q: [(CGFloat, CGFloat)] = [(0, 0), (0, -17), (4, -13.4), (6.8, -19.6), (9.6, -18.4), (6.8, -12.4), (12.2, -12.2)], o = S(p); c.saveGState(); c.setAlpha(a); c.setShadow(offset: CGSize(width: 0, height: -6), blur: 12, color: NSColor(white: 0, alpha: 0.5).cgColor)
    c.beginTransparencyLayer(auxiliaryInfo: nil); c.addLines(between: q.map { CGPoint(x: o.x + $0.0 * k, y: o.y + $0.1 * k) }); c.closePath(); c.setLineJoin(.round); c.setLineWidth(k * 2.4); c.setStrokeColor(.white); c.setFillColor(.black); c.drawPath(using: .fillStroke); c.addLines(between: q.map { CGPoint(x: o.x + $0.0 * k, y: o.y + $0.1 * k) }); c.closePath(); c.fillPath(); c.endTransparencyLayer(); c.restoreGState()
}
func glow(_ p: CGPoint, _ r: CGFloat, _ k: NSColor, _ a: CGFloat, squash: CGFloat = 1) { c.saveGState(); c.translateBy(x: p.x, y: p.y); c.scaleBy(x: 1, y: squash); c.drawRadialGradient(CGGradient(colorsSpace: srgb, colors: [k.withAlphaComponent(a).cgColor, k.withAlphaComponent(0).cgColor] as CFArray, locations: nil)!, startCenter: .zero, startRadius: 0, endCenter: .zero, endRadius: r, options: []); c.restoreGState() }

func rooftop() {
    let y0 = S(.zero).y, z = view.z, top = y0 + (scene == 7 ? 84 : 46) * z, edge = y0 - 40 * z, wall = mix(L.sky[0], L.sky[1], 0.3)
    c.saveGState(); c.clip(to: CGRect(x: 0, y: edge, width: 1080, height: top - edge)); c.drawLinearGradient(CGGradient(colorsSpace: srgb, colors: [mix(L.sky[1], L.sky[2], 0.42).cgColor, mix(L.sky[0], L.sky[1], 0.8).cgColor] as CFArray, locations: nil)!, start: CGPoint(x: 0, y: edge), end: CGPoint(x: 0, y: top), options: [])
    let step = 74 * z; var x = 540 - (view.x * z).truncatingRemainder(dividingBy: step) - step * 9     // roof seams, wider apart towards the viewer
    c.setStrokeColor(NSColor(white: 0, alpha: 0.16).cgColor); c.setLineWidth(4); while x < 540 + step * 9 { c.move(to: CGPoint(x: 540 + (x - 540) * 0.86, y: top)); c.addLine(to: CGPoint(x: 540 + (x - 540) * 1.16, y: edge)); x += step }; c.strokePath(); c.restoreGState()
    c.setFillColor(mix(L.sky[1], L.sky[2], 0.72).cgColor); c.fill(CGRect(x: 0, y: edge - 9 * z, width: 1080, height: 9 * z)); c.setFillColor(col(L.glow, 0.75).cgColor); c.fill(CGRect(x: 0, y: edge - 1.2 * z, width: 1080, height: 1.6 * z))
    c.saveGState(); c.clip(to: CGRect(x: 0, y: 0, width: 1080, height: max(0, edge - 9 * z))); c.drawLinearGradient(CGGradient(colorsSpace: srgb, colors: [col(L.sky[0]).cgColor, wall.cgColor] as CFArray, locations: nil)!, start: .zero, end: CGPoint(x: 0, y: edge), options: [])
    let ws = 40 * z; var wx = -(view.x * z).truncatingRemainder(dividingBy: ws) - ws, n = Int((view.x * z / ws).rounded(.towardZero)) - 1
    while wx < 1080 + ws { for j in 0..<4 { let v = abs((n &* 7919 &+ j &* 104729) % 10); c.setFillColor(v < 5 ? col(v < 2 ? L.glow : "FFD98A", 0.75).cgColor : NSColor(white: 0, alpha: 0.28).cgColor); c.fill(CGRect(x: wx, y: edge - 36 * z - CGFloat(j) * 38 * z, width: 19 * z, height: 24 * z)) }; wx += ws; n += 1 }; c.restoreGState()
}
func draw(_ h: Hero, bubble: Bool) {
    let a = h.f.anim, z = view.z * h.k, high = max(0, h.f.pos.y - h.ground), at = S(h.f.pos), accent = NSColor(hex: h.s.accent)
    c.saveGState(); c.setFillColor(NSColor(white: 0, alpha: 0.3 * max(0, 1 - high / 150)).cgColor); let g = S(CGPoint(x: h.f.pos.x, y: h.ground)); if high > 3 { let w = 60 * z * max(0.3, 1 - high / 200); c.fillEllipse(in: CGRect(x: g.x - w / 2, y: g.y - w * 0.13, width: w, height: w * 0.26)) }; c.restoreGState()
    glow(CGPoint(x: at.x, y: at.y + 34 * z), 120 * z, accent, scene == 7 ? 0.22 : 0.42); glow(g, 95 * z, accent, 0.3, squash: 0.35)
    let r = buildRig(a.pose, style: h.s, heading: a.heading + a.spin, eyes: a.eyes, spinner: -1, time: a.time, shadow: Float(max(0, 1 - high / 14)) * 1.6, wind: a.wind), box = CGRect(x: 0, y: 0, width: 240, height: 220)
    let o = CGRect(x: at.x - 120 * z, y: at.y - 58 * z, width: 240 * z, height: 220 * z)
    if let i = Renderer.shared.image(r, crop: box, scale: z) { c.draw(i, in: o) }
    if bubble, a.act == .meow || a.act == .purr { c.saveGState(); c.translateBy(x: o.minX, y: o.minY); c.scaleBy(x: z, y: z); Effects.draw(c, a, r, h.s); c.restoreGState() }
}

let total = Int(len * fps); var sim = 0.0, flash = 0.0
for n in 0..<total {
    let t = Double(n) / fps, rate = t > slow.0 && t < slow.1 ? 0.28 : 1, before = sim
    for _ in 0..<2 { sim += rate / fps / 2; for h in heroes { h.step(sim, rate / fps / 2) } }
    _ = before
    if let only, only != n { continue }
    view = cam(sim); shake = .zero; flash = 0
    for h in hits { let u = sim - h.t; if u > 0, u < 0.45 { let k = h.power * CGFloat(exp(-u * 8)); shake.x += k * CGFloat(sin(u * 95)); shake.y += k * CGFloat(cos(u * 81)) * 1.3; flash = max(flash, exp(-u * 16) * Double(min(1, h.power / 30))) } }
    c.draw(sky, in: CGRect(x: 0, y: 0, width: W, height: H))
    if scene == 0 {      // the call: a paw in the clouds
        let on = ease((t - 0.45) / 0.18) * (0.88 + 0.12 * CGFloat(sin(t * 40))), p = CGPoint(x: 370, y: 1540), b = CGPoint(x: 860, y: 520)
        c.saveGState(); c.setAlpha(on * 0.5); c.addLines(between: [b, CGPoint(x: p.x - 175, y: p.y - 95), CGPoint(x: p.x + 160, y: p.y + 130)]); c.closePath(); c.clip(); c.drawLinearGradient(CGGradient(colorsSpace: srgb, colors: [col("FFF3C2", 0.9).cgColor, col("FFF3C2", 0.12).cgColor] as CFArray, locations: nil)!, start: b, end: p, options: []); c.restoreGState()
        glow(p, 330, col("FFF0B8"), 0.55 * on, squash: 0.82); c.saveGState(); c.setAlpha(on); c.setFillColor(col("FFF6D5", 0.95).cgColor); c.fillEllipse(in: CGRect(x: p.x - 185, y: p.y - 152, width: 370, height: 304)); c.setFillColor(col("2A2360").cgColor)
        c.fillEllipse(in: CGRect(x: p.x - 66, y: p.y - 100, width: 132, height: 104)); for (x, y, r) in [(-94, 12, 31), (-36, 62, 34), (36, 62, 34), (94, 12, 31)] as [(CGFloat, CGFloat, CGFloat)] { c.fillEllipse(in: CGRect(x: p.x + x - r * 0.84, y: p.y + y - r, width: r * 1.68, height: r * 2)) }; c.restoreGState()
    }
    c.saveGState(); c.translateBy(x: CGFloat(t) * -22, y: 0); strip(cloud, 0.03, 1120); strip(cloud, 0.05, 860); c.restoreGState()
    let base = S(.zero).y
    strip(far, 0.10, base * 0.35 + 90); glow(CGPoint(x: 540, y: base + 300), 900, col(L.sky[2]), 0.28, squash: 0.35); strip(mid, 0.22, base * 0.55 - 120); glow(CGPoint(x: 540, y: base + 190), 900, col(L.sky[2]), 0.2, squash: 0.22); strip(near, 0.42, base * 0.85 - 160)
    let st = streaks(sim); if st > 0.02 { seed = UInt64(n / 2) &+ 99; for _ in 0..<26 { let y = rnd(base - 60, 1500), w = rnd(180, 620), x = rnd(-300, 1080); c.setFillColor(NSColor(white: 1, alpha: rnd(0.05, 0.28) * st).cgColor); c.fill(CGRect(x: x, y: y, width: w, height: rnd(2, 6))) } }
    rooftop()
    let sparks = heroes.flatMap { $0.p.sparks($0.s, k: $0.k * 1.12) }, vw = 1080 / view.z, vh = 1920 / view.z, world = CGRect(x: view.x - vw / 2 - shake.x / view.z, y: view.y - vh / 2 - shake.y / view.z, width: vw, height: vh)
    if !sparks.isEmpty, let i = SparkRenderer.shared.image(sparks, world, scale: view.z) { c.saveGState(); c.setShadow(offset: .zero, blur: 40, color: col(L.glow, 0.8).cgColor); c.draw(i, in: CGRect(x: 0, y: 0, width: W, height: H)); c.restoreGState() }
    for h in heroes { draw(h, bubble: true) }
    if scene >= 1, scene <= 6, let h = heroes.first { arrow(CGPoint(x: h.ptr.x, y: h.ptr.y + 4), 3.6, 1) }
    if flash > 0.01 { c.setFillColor(NSColor(white: 1, alpha: 0.55 * CGFloat(flash)).cgColor); c.fill(CGRect(x: 0, y: 0, width: W, height: H)) }
    // Darker corners
    c.drawRadialGradient(CGGradient(colorsSpace: srgb, colors: [NSColor(white: 0, alpha: 0).cgColor, NSColor(white: 0, alpha: 0.42).cgColor] as CFArray, locations: [0.55, 1])!, startCenter: CGPoint(x: 540, y: 900), startRadius: 0, endCenter: CGPoint(x: 540, y: 900), endRadius: 1200, options: .drawsAfterEndLocation)
    // Words
    if scene == 0 { let k = outBack((t - 0.75) / 0.3); if t > 0.75 { words("YOUR CURSOR", 540, 940, 128 * k, .white, col("2A2360"), 16, slant: 0.12); words("NEEDS A HERO", 540, 800, 128 * k, col("FFD34D"), col("2A2360"), 16, slant: 0.12) } }
    else if scene < 7, t > titleAt {
        let k = 1 + 1.1 * (1 - ease((t - titleAt) / 0.16)), a = ease((t - titleAt) / 0.1), wob = CGFloat(t - titleAt) * 8
        c.saveGState(); c.setAlpha(a); c.translateBy(x: 540, y: 1590); c.rotate(by: 0.055); c.setFillColor(NSColor(hex: heroes[0].s.accessoryColor).cgColor); let w = 1300 * ease((t - titleAt) / 0.2); c.addLines(between: [CGPoint(x: -w / 2 - 40, y: -96), CGPoint(x: w / 2, y: -122), CGPoint(x: w / 2 + 40, y: 104), CGPoint(x: -w / 2, y: 122)]); c.closePath(); c.fillPath(); c.restoreGState()
        c.saveGState(); c.translateBy(x: 540, y: 1590); c.rotate(by: 0.055); words(L.name, wob - 8, 0, 176 * k, .white, NSColor(hex: heroes[0].s.fur2).blended(withFraction: 0.25, of: .black)!, 17, slant: 0.16, alpha: a, maxW: 930 * k); c.restoreGState()
        let u = ease((t - titleAt - 0.18) / 0.2); if u > 0 { words(L.line, 540, 1412 - 26 * (1 - u), 58, .white, NSColor(white: 0.05, alpha: 1), 8, heavy: .bold, alpha: u, maxW: 960) }
    } else if scene == 7 {
        let u = t - 2.3; if u > 0 { let k = outBack(u / 0.32); words("CAT CURSOR", 540, 1660, 168 * k, col("FFD34D"), col("2B145C"), 19, slant: 0.12, maxW: 960 * k)
            let v = ease((u - 0.35) / 0.25); words("SUPERHEROES", 540, 1500 - 20 * (1 - v), 104, .white, col("2B145C"), 13, slant: 0.12, alpha: v); let w = ease((u - 0.85) / 0.25); words("Coming soon, free for Mac", 540, 1385 - 16 * (1 - w), 52, .white, col("1A0E3C"), 8, heavy: .bold, alpha: w) }
    }
    // Comic-panel cut: a slanted sheet in the next hero's colour sweeps across.
    func wipe(_ k: CGFloat, _ hex: String) { let x = -500 + 2100 * k; c.setFillColor(NSColor(hex: hex).cgColor); c.addLines(between: [CGPoint(x: x - 1500, y: -20), CGPoint(x: x - 160, y: -20), CGPoint(x: x + 260, y: 1940), CGPoint(x: x - 1080, y: 1940)]); c.closePath(); c.fillPath(); c.setFillColor(NSColor.white.cgColor); c.addLines(between: [CGPoint(x: x - 160, y: -20), CGPoint(x: x - 125, y: -20), CGPoint(x: x + 295, y: 1940), CGPoint(x: x + 260, y: 1940)]); c.closePath(); c.fillPath() }
    let edge = 0.13
    if scene < 7, t > len - edge { wipe(CGFloat((t - len + edge) / edge) * 0.72, looks[scene + 1].glow) }
    if scene > 0, t < edge { wipe(0.72 + CGFloat(t / edge) * 0.95, L.glow) }
    if scene == 0, t < 0.3 { c.setFillColor(NSColor(white: 0, alpha: 1 - ease(t / 0.3)).cgColor); c.fill(CGRect(x: 0, y: 0, width: W, height: H)) }
    if scene == 7, t > len - 0.4 { c.setFillColor(NSColor(white: 0, alpha: ease((t - len + 0.4) / 0.38)).cgColor); c.fill(CGRect(x: 0, y: 0, width: W, height: H)) }
    fwrite(c.data!, 1, W * H * 4, stdout)
}

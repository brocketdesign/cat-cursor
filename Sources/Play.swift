import SwiftUI

/// How the settings look and move. Yarn is what everybody starts with.
enum Look: String, CaseIterable, Identifiable {
    case yarn, parts
    var id: String { rawValue }
    static var now = Look.yarn                                           // for drawings that don't know the model
    var accentHex: String { self == .yarn ? "C23A54" : "E5B437" }
    var pageHex: String { self == .yarn ? "EDC5C3" : "F1E0B2" }
    var accent: Color { .hex(accentHex) }
    var page: Color { .hex(pageHex) }                                    // behind the cards
    var card: Color { self == .yarn ? .hex("FBF1E6") : .hex("FFFAEC") }
    var tile: Color { self == .yarn ? .white : .hex("F7EBC8") }          // on a card
    var soft: Color { self == .yarn ? .hex("7B4349") : .hex("6E5A2B") }  // quiet text on the page
    var badge: String { self == .yarn ? "D9566D" : "F3CB57" }
    var icon: (String, String) { self == .yarn ? ("DE5F76", "A92C46") : ("F3CB57", "DDA526") }     // app icon, top and bottom
    var ink: Color { self == .yarn ? .white : .black }                    // on top of the accent
}
extension Color { static func hex(_ h: String) -> Color { Color(nsColor: NSColor(hex: h)) } }

/// The small drawings: handles of the "cat parts" sliders, and the tabs. Drawn on a square of 52.
enum Bit {
    case coat, eyeSize, pupilSize, body, head, ears, tail, fluff, extras, edge, size, opacity, volume

    func draw(_ g: GraphicsContext, _ side: CGFloat, _ f: CGFloat, _ s: Style) {
        var c = g; c.scaleBy(x: side / 52, y: side / 52)
        let fur = Color.hex(s.fur), two = Color.hex(s.fur2), dark = Color.hex(s.pupil), rim = GraphicsContext.Shading.color(.black.opacity(0.2))
        func oval(_ x: CGFloat, _ y: CGFloat, _ rx: CGFloat, _ ry: CGFloat) -> Path { Path(ellipseIn: CGRect(x: x - rx, y: y - ry, width: rx * 2, height: ry * 2)) }
        func poly(_ p: [(CGFloat, CGFloat)]) -> Path { Path { q in q.addLines(p.map { CGPoint(x: $0.0, y: $0.1) }); q.closeSubpath() } }
        func line(_ p: Path, _ k: Color, _ w: CGFloat) { c.stroke(p, with: .color(k), style: StrokeStyle(lineWidth: w, lineCap: .round, lineJoin: .round)) }
        func curve(_ a: CGPoint, _ b: CGPoint, _ d: CGPoint, _ e: CGPoint) -> Path { Path { $0.move(to: a); $0.addCurve(to: e, control1: b, control2: d) } }
        func paw(_ z: CGFloat, _ k: Color) {
            var h = c; h.translateBy(x: 26, y: 27); h.scaleBy(x: z, y: z)
            for (x, y, rx, ry) in [(0, 7, 13, 10.5), (-15, -4, 4.8, 6.5), (-5.5, -12, 4.8, 6.5), (5.5, -12, 4.8, 6.5), (15, -4, 4.8, 6.5)] as [(CGFloat, CGFloat, CGFloat, CGFloat)] { h.fill(oval(x, y, rx, ry), with: .color(k)); h.stroke(oval(x, y, rx, ry), with: rim, lineWidth: 1) }
        }
        switch self {
        case .eyeSize: let r = 8 + 13 * f; c.fill(oval(26, 26, r, r), with: .color(.hex(s.eye))); c.stroke(oval(26, 26, r, r), with: rim, lineWidth: 1.5); c.fill(oval(26, 26, r * 0.6, r * 0.6), with: .color(dark)); c.fill(oval(28 + 3 * f, 23 - 3 * f, 2 + 2 * f, 2 + 2 * f), with: .color(.white))
        case .pupilSize: c.fill(oval(26, 26, 20, 20), with: .color(.hex(s.eye))); c.stroke(oval(26, 26, 20, 20), with: rim, lineWidth: 1.5); c.fill(oval(26, 26, 3 + 13 * f, 16), with: .color(dark)); c.fill(oval(31, 19, 3.5, 3.5), with: .color(.white))
        case .body:
            let p = Path(roundedRect: CGRect(x: 16 - 10 * f, y: 13, width: 20 + 20 * f, height: 26), cornerRadius: 13)
            for x in [20 - 6 * f, 32 + 6 * f] { c.fill(oval(x, 39, 4.5, 4.5), with: .color(two)); c.stroke(oval(x, 39, 4.5, 4.5), with: rim, lineWidth: 1) }
            c.fill(p, with: .color(fur)); c.stroke(p, with: rim, lineWidth: 1)
        case .head: Bit.face(c, 26, 29, 0.62 + 0.5 * f, s)
        case .ears:
            let t = 30 - 25 * f
            for x in [14.0, 38.0] as [CGFloat] { let e = poly([(x - 9, 42), (x, t), (x + 9, 42)]); line(e, .black.opacity(0.2), 6); line(e, fur, 4); c.fill(e, with: .color(fur)); c.fill(poly([(x - 4, 40), (x, t + 10), (x + 4, 40)]), with: .color(.hex(s.inner))) }
        case .tail: let p = curve(CGPoint(x: 10, y: 42), CGPoint(x: 14 + 22 * f, y: 46), CGPoint(x: 22 + 22 * f, y: 40 - 10 * f), CGPoint(x: 18 + 18 * f, y: 34 - 26 * f)); line(p, .black.opacity(0.2), 9.5); line(p, fur, 8)
        case .fluff:
            let p = curve(CGPoint(x: 13, y: 40), CGPoint(x: 32, y: 43), CGPoint(x: 39, y: 30), CGPoint(x: 32, y: 15))
            line(p, .black.opacity(0.2), 6.5 + 17 * f); line(p, fur, 5 + 17 * f); line(Path { $0.move(to: CGPoint(x: 33, y: 18)); $0.addLine(to: CGPoint(x: 32, y: 14)) }, two, 3 + 14 * f)
        case .edge: let r = 13 + 4 * f; line(oval(26, 26, r, r), .black.opacity(0.22), 2.5 + 8 * f); line(oval(26, 26, r, r), .hex(s.outline), 1 + 8 * f); c.fill(oval(26, 26, 12, 12), with: .color(fur))
        case .size: paw(0.45 + 0.6 * f, fur)
        case .opacity: c.opacity = 0.15 + 0.85 * f; paw(0.95, fur)
        case .volume:
            c.fill(oval(14, 26, 4 + 3 * f, 4 + 3 * f), with: .color(dark))
            for i in 0..<3 { let x = 23 + CGFloat(i) * 7, h = 7 + CGFloat(i) * 4; line(Path { $0.move(to: CGPoint(x: x, y: 26 - h)); $0.addQuadCurve(to: CGPoint(x: x, y: 26 + h), control: CGPoint(x: x + 7, y: 26)) }, dark.opacity(f > CGFloat(i) * 0.33 ? 1 : 0.15), 4) }
        case .coat:
            let p = Path(roundedRect: CGRect(x: 8, y: 11, width: 36, height: 30), cornerRadius: 12); c.fill(p, with: .color(fur)); c.stroke(p, with: rim, lineWidth: 1); var h = c; h.clip(to: p)
            for x in [17.0, 26, 35] as [CGFloat] { h.stroke(Path { $0.move(to: CGPoint(x: x + 3, y: 9)); $0.addQuadCurve(to: CGPoint(x: x + 1, y: 30), control: CGPoint(x: x - 4, y: 20)) }, with: .color(two), style: StrokeStyle(lineWidth: 4.5, lineCap: .round)) }
        case .extras:
            let k = Color.hex(s.accessoryColor), b = poly([(26, 26), (8, 15), (8, 37)]), d = poly([(26, 26), (44, 15), (44, 37)])
            for p in [b, d] { line(p, .black.opacity(0.2), 6); line(p, k, 4); c.fill(p, with: .color(k)) }; c.fill(oval(26, 26, 6, 6), with: .color(k)); c.stroke(oval(26, 26, 6, 6), with: .color(.black.opacity(0.35)), lineWidth: 1.5)
        }
    }
    static func face(_ g: GraphicsContext, _ x: CGFloat, _ y: CGFloat, _ z: CGFloat, _ s: Style) {
        var h = g; h.translateBy(x: x, y: y); h.scaleBy(x: z, y: z)
        let e = Path { $0.addLines([(-17, -2), (-14, -23), (-3, -13), (3, -13), (14, -23), (17, -2)].map { CGPoint(x: $0.0, y: $0.1) }); $0.closeSubpath() }, o = Path(ellipseIn: CGRect(x: -18, y: -15, width: 36, height: 30))
        for (p, k, w) in [(e, Color.black.opacity(0.22), 5.0), (o, .black.opacity(0.22), 2.4), (e, .hex(s.fur), 3)] { h.stroke(p, with: .color(k), style: StrokeStyle(lineWidth: w, lineJoin: .round)) }
        h.fill(e, with: .color(.hex(s.fur))); h.fill(o, with: .color(.hex(s.fur)))
        for m in [-7.5, 7.5] { h.fill(Path(ellipseIn: CGRect(x: m - 4.5, y: -4.5, width: 9, height: 9)), with: .color(.hex(s.eye))); h.fill(Path(ellipseIn: CGRect(x: m - 2.8, y: -2.8, width: 5.6, height: 5.6)), with: .color(.hex(s.pupil))) }
    }
}
struct BitView: View {
    let part: Bit, f: CGFloat, style: Style; var side: CGFloat = 40
    var body: some View { Canvas { g, _ in part.draw(g, side, f, style) }.frame(width: side, height: side).accessibilityHidden(true) }
}
struct FaceView: View {
    let style: Style; var side: CGFloat = 26
    var body: some View { Canvas { g, _ in Bit.face(g, side / 2, side * 0.58, side / 44, style) }.frame(width: side, height: side).accessibilityHidden(true) }
}

// ---- yarn
struct Ball: View {
    var color = Look.yarn.accent, side: CGFloat = 36
    var body: some View { Canvas { g, _ in Ball.draw(g, CGPoint(x: side / 2, y: side / 2), side / 2 - 1, color, 0) }.frame(width: side, height: side).accessibilityHidden(true) }
    static func draw(_ g: GraphicsContext, _ at: CGPoint, _ r: CGFloat, _ color: Color, _ turn: Double) {
        var c = g; c.translateBy(x: at.x, y: at.y); c.rotate(by: .degrees(turn)); c.scaleBy(x: r / 21, y: r / 21)
        let o = Path(ellipseIn: CGRect(x: -21, y: -21, width: 42, height: 42)); c.fill(o, with: .color(color)); c.stroke(o, with: .color(.black.opacity(0.18)), lineWidth: 1); c.clip(to: o)
        func arc(_ a: (CGFloat, CGFloat), _ b: (CGFloat, CGFloat), _ d: (CGFloat, CGFloat), _ k: Color) { c.stroke(Path { $0.move(to: CGPoint(x: a.0, y: a.1)); $0.addQuadCurve(to: CGPoint(x: d.0, y: d.1), control: CGPoint(x: b.0, y: b.1)) }, with: .color(k), style: StrokeStyle(lineWidth: 2.2, lineCap: .round)) }
        for (a, b, d) in [((-6, 20), (-14, 2), (-2, -20)), ((5, 20), (-2, 2), (9, -18))] as [((CGFloat, CGFloat), (CGFloat, CGFloat), (CGFloat, CGFloat))] { arc(a, b, d, .black.opacity(0.22)) }
        for (a, b, d) in [((-18, -8), (2, -18), (18, -4)), ((-20, 1), (2, -11), (21, 4)), ((-17, 10), (2, -2), (18, 11))] as [((CGFloat, CGFloat), (CGFloat, CGFloat), (CGFloat, CGFloat))] { arc(a, b, d, .white.opacity(0.55)) }
    }
}
/// A ball of yarn that rolls along and leaves a strand behind, which wobbles for a moment.
private struct Rope: View {
    let f: CGFloat
    @State private var from = Date.distantPast
    @State private var push = 0.0
    @State private var live = false
    @Environment(\.accessibilityReduceMotion) private var calm
    var body: some View {
        TimelineView(.animation(paused: !live)) { now in
            Canvas { g, z in
                let R: CGFloat = 18, t = now.date.timeIntervalSince(from), w = live ? push * exp(-t * 3.6) * cos(t * 26) : 0, x = R + f * (z.width - 2 * R), y = z.height / 2 + 7, n = max(1, Int((x / 20).rounded()))
                g.stroke(Path { $0.move(to: CGPoint(x: x, y: y)); $0.addLine(to: CGPoint(x: z.width - 4, y: y)) }, with: .color(.hex("D9C6B1")), style: StrokeStyle(lineWidth: 3, lineCap: .round, dash: [1, 8]))
                let p = Path { p in p.move(to: CGPoint(x: 4, y: y)); let s = (x - 4) / CGFloat(n), a = (4.5 + CGFloat(w) * 12) * (1 + (1 - f) * 0.5)
                    for i in 0..<n { p.addQuadCurve(to: CGPoint(x: 4 + s * CGFloat(i + 1), y: y), control: CGPoint(x: 4 + s * (CGFloat(i) + 0.5), y: y + (i % 2 == 0 ? a : -a))) } }
                g.stroke(p, with: .color(Look.yarn.accent), style: StrokeStyle(lineWidth: 5.5, lineCap: .round)); g.stroke(p, with: .color(.white.opacity(0.4)), style: StrokeStyle(lineWidth: 1.8, dash: [3, 6]))
                g.fill(Path(ellipseIn: CGRect(x: 0, y: y - 4.5, width: 9, height: 9)), with: .color(.hex("8B6A4A")))
                Ball.draw(g, CGPoint(x: x, y: z.height / 2), R - 1, Look.yarn.accent, Double(x / R) * 57)
            }
        }.onChange(of: f) { old, new in
            guard !calm else { return }
            let t = Date().timeIntervalSince(from), left = live ? push * exp(-t * 3.6) : 0
            push = max(-1, min(1, left + Double(new - old) * 5)); from = Date(); live = true; let mine = from
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.4) { if from == mine { live = false } }
        }
    }
}
private struct Wedge: Shape {
    func path(in r: CGRect) -> Path { Path { $0.addLines([CGPoint(x: 0, y: r.midY - 1.5), CGPoint(x: r.maxX, y: r.midY - 7), CGPoint(x: r.maxX, y: r.midY + 7), CGPoint(x: 0, y: r.midY + 1.5)]); $0.closeSubpath() } }
}

struct PlaySlider: View {
    let label: String, part: Bit, look: Look, style: Style, range: ClosedRange<Double>
    @Binding var value: Double
    var done: (() -> Void)?
    @State private var grab: CGFloat?
    @FocusState private var focused: Bool
    private var f: CGFloat { CGFloat(max(0, min(1, (value - range.lowerBound) / (range.upperBound - range.lowerBound)))) }
    private func put(_ x: CGFloat) { value = range.lowerBound + Double(max(0, min(1, x))) * (range.upperBound - range.lowerBound) }
    var body: some View {
        VStack(alignment: .leading, spacing: 1) {
            Text(label).font(.system(size: 12.5, weight: .semibold))
            GeometryReader { g in
                let R: CGFloat = look == .yarn ? 18 : 20, run = max(1, g.size.width - 2 * R)
                ZStack(alignment: .leading) {
                    if look == .yarn { Rope(f: f) }
                    else {
                        Wedge().fill(Color.hex("E2E0DB")); Wedge().fill(look.accent).mask(alignment: .leading) { Rectangle().frame(width: R + f * run) }
                        BitView(part: part, f: f, style: style, side: 34).padding(3).background(Circle().fill(.white).shadow(color: .black.opacity(0.28), radius: 3, y: 1.5)).offset(x: f * run)
                    }
                }.contentShape(Rectangle())
                .gesture(DragGesture(minimumDistance: 0).onChanged { d in
                    if grab == nil { let off = d.startLocation.x - (R + f * run); grab = abs(off) <= R ? off : 0 }
                    put((d.location.x - (grab ?? 0) - R) / run)
                }.onEnded { _ in grab = nil; done?() })
            }.frame(height: 40)
            .overlay { if focused { RoundedRectangle(cornerRadius: 10).stroke(Color.accentColor, lineWidth: 2) } }
            .focusable(interactions: .edit).focused($focused).focusEffectDisabled()
            .onMoveCommand { d in if d == .left || d == .right { put(f + (d == .right ? 0.04 : -0.04)); done?() } }
        }.accessibilityElement(children: .ignore).accessibilityLabel(label).accessibilityValue("\(Int((f * 100).rounded())) %")
        .accessibilityAdjustableAction { d in put(f + (d == .increment ? 0.05 : -0.05)); done?() }
    }
}

struct PlayToggle: ToggleStyle {
    let look: Look, style: Style; var plain = false          // plain: the label sits right beside it
    @Environment(\.isEnabled) private var enabled
    @Environment(\.accessibilityReduceMotion) private var calm
    func makeBody(configuration c: Configuration) -> some View {
        Button { withAnimation(calm ? nil : .spring(duration: 0.4, bounce: 0.35)) { c.isOn.toggle() } } label: {
            HStack(spacing: 10) {
                c.label.multilineTextAlignment(.leading); if !plain { Spacer(minLength: 0) }
                ZStack(alignment: .leading) {
                    if look == .yarn { Capsule().fill(c.isOn ? look.accent : .hex("D9C6B1")).frame(width: 48, height: 4).offset(x: 3); Ball(color: c.isOn ? look.accent : .hex("B9A58F"), side: 27).rotationEffect(.degrees(c.isOn ? 250 : 0)).offset(x: c.isOn ? 27 : 0) }
                    else { Capsule().fill(c.isOn ? look.accent : .hex("D2CFC8")).frame(width: 50, height: 26).offset(x: 2); FaceView(style: style, side: 30).offset(x: c.isOn ? 25 : -1, y: -1) }
                }.frame(width: 54, height: 30, alignment: .leading)
            }.contentShape(Rectangle()).opacity(enabled ? 1 : 0.45)
        }.buttonStyle(.plain).accessibilityRepresentation { Toggle(isOn: c.$isOn) { c.label } }
    }
}

/// The system's colour window. It belongs to the row that opened it, and goes away with that row.
final class AnyColour: NSObject {
    static let shared = AnyColour()
    private var row: UUID?, pick: ((String) -> Void)?
    func open(_ id: UUID, _ hex: String, _ f: @escaping (String) -> Void) {
        let p = NSColorPanel.shared; pick = nil; row = id
        p.showsAlpha = false; p.isContinuous = true; p.color = NSColor(hex: hex); p.setTarget(self); p.setAction(#selector(changed(_:)))
        pick = f; p.makeKeyAndOrderFront(nil)
    }
    func close(_ id: UUID) { if row == id { row = nil; pick = nil; NSColorPanel.shared.close() } }
    @objc private func changed(_ p: NSColorPanel) { pick?(p.color.hex) }
}

/// Ready-made colours, and a well for any other one.
struct Swatches: View {
    let label: String, look: Look
    @Binding var hex: String
    @State private var id = UUID()
    static let all = ["050505", "FFFFFF", "8A5A3C", "F08A2C", "F3CB57", "D8382E", "F2A0B5", "8E4FD0", "3E86D0"]
    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(label).font(.system(size: 12.5, weight: .semibold))
            HStack(spacing: 4) {
                let own = !Self.all.contains { $0.caseInsensitiveCompare(hex) == .orderedSame }
                Button { AnyColour.shared.open(id, hex) { hex = $0 } } label: {
                    ZStack {
                        Circle().fill(AngularGradient(colors: [.red, .yellow, .green, .cyan, .blue, .purple, .red], center: .center)); Circle().fill(Color.hex(hex)).padding(4)
                        Image(systemName: "eyedropper").font(.system(size: 10, weight: .bold)).foregroundStyle(NSColor(hex: hex).luma < 0.55 ? .white : .black)
                    }.frame(width: 27, height: 27).overlay { if own { Circle().stroke(.black, lineWidth: 2).padding(-1) } }.contentShape(Circle())
                }.buttonStyle(.plain).help(L("edit.anyColour")).accessibilityLabel("\(label), \(L("edit.anyColour"))").onDisappear { AnyColour.shared.close(id) }
                ForEach(Self.all, id: \.self) { h in
                    let on = h.caseInsensitiveCompare(hex) == .orderedSame
                    Button { hex = h } label: {
                        Group { if look == .yarn { Ball(color: .hex(h), side: 24) } else { Circle().fill(Color.hex(h)).overlay(Circle().stroke(.black.opacity(0.18))).frame(width: 23, height: 23).padding(0.5) } }
                            .padding(1).overlay { if on { Circle().stroke(.black, lineWidth: 2).padding(-2) } }
                    }.buttonStyle(.plain).accessibilityLabel("\(label) #\(h)").accessibilityAddTraits(on ? .isSelected : [])
                }
            }
        }
    }
}

/// Choices as pictures of the character itself.
struct Tiles: View {
    struct Item: Identifiable { let id: String, label: String; var style: Style? = nil, symbol: String? = nil, picture: NSImage? = nil, on: Bool, pick: () -> Void }
    let label: String, look: Look, tint: Color, items: [Item]
    var across = 4
    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(label).font(.system(size: 12.5, weight: .semibold))
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 6), count: across), spacing: 6) {
                ForEach(items) { i in
                    Button(action: i.pick) {
                        VStack(spacing: 1) {
                            if let s = i.style { Image(nsImage: Thumbs.image(s, 50)).frame(width: 50, height: 50) } else if let p = i.picture { Image(nsImage: p).frame(width: 46, height: 46) } else { Image(systemName: i.symbol ?? "circle").font(.system(size: 21)).foregroundStyle(tint).shadow(color: .black.opacity(0.35), radius: 0.6).frame(height: 38) }
                            Text(i.label).font(.system(size: 10.5, weight: i.on ? .bold : .regular)).multilineTextAlignment(.center).lineLimit(2).minimumScaleFactor(0.8).fixedSize(horizontal: false, vertical: true).foregroundStyle(i.on ? look.ink : .black)
                        }.padding(4).frame(maxWidth: .infinity, maxHeight: .infinity).background(RoundedRectangle(cornerRadius: 10).fill(i.on ? look.accent : look.tile)).contentShape(Rectangle())
                    }.buttonStyle(.plain).accessibilityLabel(i.label).accessibilityAddTraits(i.on ? .isSelected : [])
                }
            }
        }
    }
}

// ---- languages
/// A speech bubble with a tail.
struct Bubble: Shape {
    func path(in r: CGRect) -> Path {
        let b = CGRect(x: r.minX, y: r.minY, width: r.width, height: r.height - 6)
        return Path(roundedRect: b, cornerRadius: min(13, b.height / 2)).union(Path { $0.addLines([CGPoint(x: b.minX + b.width * 0.24, y: b.maxY - 3), CGPoint(x: b.minX + b.width * 0.2, y: r.maxY), CGPoint(x: b.minX + b.width * 0.42, y: b.maxY - 3)]); $0.closeSubpath() })
    }
}
/// Every language shows how its cats say hello.
struct LanguagePicker: View {
    @ObservedObject var model: Model
    var close: () -> Void
    private func say(_ l: Language?) -> String { l?.texts["word.meow"] ?? Lang.english?.texts["word.meow"] ?? "MEOW!" }
    private func card(_ id: String, _ word: String, _ name: String) -> some View {
        let on = model.language == id
        return Button { model.language = id; close() } label: {
            VStack(alignment: .leading, spacing: 3) {
                Text(word).font(.system(size: 17, weight: .black, design: .rounded)).lineLimit(1).minimumScaleFactor(0.6).padding(.horizontal, 10).padding(.bottom, 6).frame(maxWidth: .infinity).frame(height: 44)
                    .background(Bubble().fill(on ? model.look.accent : .white)).background(Bubble().stroke(.black.opacity(0.14), lineWidth: 1)).foregroundStyle(on ? model.look.ink : .black)
                HStack(spacing: 5) { FaceView(style: model.current, side: 22); Text(name).font(.system(size: 12.5, weight: on ? .bold : .medium)).lineLimit(1).minimumScaleFactor(0.75) }
            }.contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityElement(children: .ignore).accessibilityLabel(name).accessibilityAddTraits(on ? [.isButton, .isSelected] : .isButton)
    }
    private func act(_ t: String, _ icon: String, _ a: @escaping () -> Void) -> some View { Button { close(); DispatchQueue.main.async(execute: a) } label: { Label(t, systemImage: icon).font(.system(size: 12, weight: .semibold)).padding(.horizontal, 10).frame(maxWidth: .infinity, minHeight: 30, alignment: .leading).background(RoundedRectangle(cornerRadius: 9).fill(.black.opacity(0.06))).contentShape(Rectangle()) }.buttonStyle(.plain) }
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(L("language.title")).font(.system(size: 15, weight: .bold))
            ScrollView {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 12), count: 2), alignment: .leading, spacing: 12) {
                    card("", say(Lang.match(Locale.preferredLanguages) ?? Lang.english), L("language.auto"))
                    ForEach(Lang.all) { l in card(l.id, say(l), l.file == nil || l.author.isEmpty ? l.name : "\(l.name) (\(l.author))") }
                }.padding(1)
            }.frame(height: min(330, CGFloat((Lang.all.count + 2) / 2) * 81 - 10))
            VStack(spacing: 6) {
                act(L("language.add"), "plus") { model.addLanguage() }; act(L("language.create"), "pencil") { model.createLanguage() }
                if Lang.now?.file != nil { act(L("language.remove"), "trash") { model.removeLanguage() } }
            }
        }.padding(16).frame(width: 316).background(model.look.card).foregroundStyle(.black).preferredColorScheme(.light)
    }
}

// ---- the menu in the menu bar
/// A card with cat ears.
private struct Ears: Shape {
    static let up: CGFloat = 24
    func path(in r: CGRect) -> Path {
        let y = r.minY + Self.up; var p = Path(roundedRect: CGRect(x: r.minX, y: y, width: r.width, height: r.height - Self.up), cornerRadius: 24)
        let ears: [(CGFloat, CGFloat, CGFloat)] = [(r.minX + 6, r.minX + 22, r.minX + 78), (r.maxX - 6, r.maxX - 22, r.maxX - 78)]
        for (a, tip, b) in ears {
            let base = y + 24, s: CGFloat = a < b ? 1 : -1
            let p1 = CGPoint(x: a - 6 * s, y: base), p2 = CGPoint(x: tip - 5 * s, y: r.minY + 7), p3 = CGPoint(x: tip + 7 * s, y: r.minY + 5), top = CGPoint(x: tip - 2 * s, y: r.minY - 4), p4 = CGPoint(x: b, y: base)
            let ear = Path { q in q.move(to: p1); q.addLine(to: p2); q.addQuadCurve(to: p3, control: top); q.addLine(to: p4); q.closeSubpath() }
            p = p.union(ear)
        }
        return p
    }
}
struct CatMenu: View {
    @ObservedObject var model: Model
    var yarnOut: Bool, throwYarn: () -> Void, customize: () -> Void, quit: () -> Void
    static let edge: CGFloat = 18                                  // room for the shadow
    var body: some View {
        let s = model.current, look = model.look, pic = s.animal == .picture, fur = pic ? "F3CB57" : (s.pattern.rawValue >= 6 ? s.fur2 : s.fur), dark = NSColor(hex: fur).luma < 0.55
        VStack(spacing: 0) {
            HStack(spacing: 6) {
                VStack(alignment: .leading, spacing: 5) {
                    Text(s.title).font(.system(size: 19, weight: .bold, design: .rounded)).lineLimit(1).minimumScaleFactor(0.7)
                    Toggle(isOn: $model.enabled) { Text(L(model.enabled ? "state.on" : "state.off")).font(.system(size: 13, weight: .semibold)) }.toggleStyle(PlayToggle(look: look, style: s, plain: true))
                        .padding(.leading, 11).padding(.trailing, 6).frame(height: 36).background(Capsule().fill(.white)).foregroundStyle(.black).accessibilityLabel("Cat Cursor").help("⌃⌥⌘C")
                }.foregroundStyle(dark ? .white : .black)
                Spacer(minLength: 0)
                Image(nsImage: Thumbs.image(s, 104)).frame(width: 104, height: 100).opacity(model.enabled ? 1 : 0.45).accessibilityHidden(true)
            }.padding(.leading, 20).padding(.trailing, 12).padding(.top, Ears.up + 6).padding(.bottom, 4)

            VStack(alignment: .leading, spacing: 13) {
                ScrollViewReader { sc in
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 6) {
                            ForEach(model.custom.reversed() + Style.builtins) { x in
                                Button { model.selected = x.id } label: { Image(nsImage: Thumbs.image(x)).resizable().frame(width: 50, height: 50).padding(3).background(RoundedRectangle(cornerRadius: 14).fill(x.id == model.selected ? look.accent.opacity(0.4) : .black.opacity(0.05))) }
                                    .buttonStyle(.plain).id(x.id).help(x.title).accessibilityLabel(x.title).accessibilityAddTraits(x.id == model.selected ? .isSelected : [])
                            }
                        }.padding(.horizontal, 16)
                    }.onAppear { sc.scrollTo(model.selected, anchor: .center) }
                }
                Group {
                    Button(action: throwYarn) {
                        HStack(spacing: 10) { Ball(color: look == .yarn ? .hex("F3CB57") : Look.yarn.accent, side: 32); Text(L(yarnOut ? "menu.yarnAway" : "menu.yarnThrow")).font(.system(size: 13.5, weight: .bold)).lineLimit(2).multilineTextAlignment(.leading); Spacer(minLength: 0) }
                            .padding(.horizontal, 12).frame(height: 48).background(RoundedRectangle(cornerRadius: 15).fill(look.accent)).foregroundStyle(look.ink).contentShape(Rectangle())
                    }.buttonStyle(.plain).disabled(!model.enabled).opacity(model.enabled ? 1 : 0.45)
                    PlaySlider(label: L("cursor.size"), part: .size, look: look, style: s, range: 36...150, value: $model.size)
                    Toggle(isOn: Binding(get: { model.sounds }, set: { model.sounds = $0; model.sound(.meow) })) { Text(L("menu.sounds")).font(.system(size: 12.5, weight: .semibold)) }.toggleStyle(PlayToggle(look: look, style: s))
                    HStack(spacing: 8) {
                        foot(L("menu.customize"), "paintbrush.fill", customize).keyboardShortcut(",", modifiers: .command)
                        foot(L("menu.quit"), "power", quit).keyboardShortcut("q", modifiers: .command)
                    }
                }.padding(.horizontal, 16)
            }.padding(.vertical, 14).background(look.card)
        }.frame(width: 300).foregroundStyle(.black).background(Color.hex(fur)).clipShape(Ears())
        .background(Ears().fill(Color.hex(fur)).shadow(color: .black.opacity(0.35), radius: 9, y: 4)).overlay(Ears().stroke(.black.opacity(0.12), lineWidth: 1))
        .padding(Self.edge).preferredColorScheme(.light)
    }
    private func foot(_ t: String, _ icon: String, _ a: @escaping () -> Void) -> some View {
        Button(action: a) { HStack(spacing: 6) { Image(systemName: icon).font(.system(size: 11)); Text(t).font(.system(size: 12, weight: .semibold)).lineLimit(2).minimumScaleFactor(0.75).multilineTextAlignment(.leading) }.padding(.horizontal, 6).frame(maxWidth: .infinity).frame(height: 36).background(RoundedRectangle(cornerRadius: 12).fill(.black.opacity(0.07))).contentShape(Rectangle()) }.buttonStyle(.plain)
    }
}
extension NSColor { var luma: CGFloat { let c = usingColorSpace(.sRGB) ?? self; return 0.3 * c.redComponent + 0.59 * c.greenComponent + 0.11 * c.blueComponent } }

/// Holds the menu under the icon, and closes it when you click anywhere else.
final class MenuPanel: NSPanel {
    private var eyes: [Any] = [], gone: (() -> Void)?
    override var canBecomeKey: Bool { true }
    private static func holding(_ p: CGPoint) -> NSScreen? { NSScreen.screens.first { $0.frame.contains(p) } }
    static func screen(_ r: CGRect) -> CGRect { (holding(CGPoint(x: r.midX, y: r.midY)) ?? NSScreen.main)?.visibleFrame ?? .zero }
    /// Where the icon is. macOS sometimes says it is off the screen; then it is where the mouse just clicked.
    private static func place(_ b: NSStatusBarButton) -> CGRect {
        let r = b.window?.convertToScreen(b.convert(b.bounds, to: nil)) ?? .zero; if holding(CGPoint(x: r.midX, y: r.midY)) != nil { return r }
        let m = NSEvent.mouseLocation, s = (holding(m) ?? NSScreen.main)?.visibleFrame ?? .zero; return CGRect(x: m.x - 14, y: s.maxY, width: 28, height: 24)
    }
    init<V: View>(_ v: V, under b: NSStatusBarButton, gone: @escaping () -> Void) {
        let h = NSHostingView(rootView: v), z = h.fittingSize, at = MenuPanel.place(b), s = MenuPanel.screen(at)
        super.init(contentRect: CGRect(x: max(s.minX - 8, min(s.maxX - z.width + 8, at.midX - z.width / 2)), y: min(at.minY, s.maxY) - z.height + CatMenu.edge - 3, width: z.width, height: z.height), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        self.gone = gone; contentView = h; isOpaque = false; backgroundColor = .clear; hasShadow = false; level = .popUpMenu; isReleasedWhenClosed = false; collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        let clicks: NSEvent.EventTypeMask = [.leftMouseDown, .rightMouseDown]
        if let m = NSEvent.addGlobalMonitorForEvents(matching: clicks, handler: { [weak self] _ in if !at.contains(NSEvent.mouseLocation) { self?.close() } }) { eyes.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: clicks, handler: { [weak self, weak b] e in if let self, e.window !== self, e.window !== b?.window { self.close() }; return e }) { eyes.append(m) }
    }
    override func cancelOperation(_ sender: Any?) { close() }
    override func close() { guard gone != nil else { return }; eyes.forEach(NSEvent.removeMonitor); eyes = []; super.close(); let g = gone; gone = nil; g?() }
}

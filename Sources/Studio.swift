import SwiftUI
import UniformTypeIdentifiers

private let gold = Color(nsColor: NSColor(hex: "E5B437")), page = Color(nsColor: NSColor(hex: "E8E8E8")), card = Color(nsColor: NSColor(hex: "F5F5F3"))

struct Pill: ButtonStyle {
    var on = false
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 12, weight: on ? .semibold : .medium)).lineLimit(1).fixedSize()
            .padding(.horizontal, 12).frame(height: 28)
            .background(Capsule().fill(on ? gold : (c.isPressed ? Color.black.opacity(0.12) : card)))
            .foregroundStyle(.black).contentShape(Capsule())
    }
}

/// Drives the big preview.
final class Stage: ObservableObject {
    let anim = Animator()
    @Published var act = Act.idle
    @Published var bones = false
    var cue: Act?
    static weak var shown: Stage?          // for filming the window
    init() { Stage.shown = self }
    var gait: Float { act == .run ? 2.7 : 1.5 }
    func play(_ a: Act) { act = a; cue = a; anim.play(a, restart: true) }
}

struct StageView: NSViewRepresentable {
    let stage: Stage, model: Model
    final class Host: NSView {
        let cat = CatView(frame: .zero), sparks = SparkView(frame: .zero), powers = Powers(); var lit = false, link: CADisplayLink?, last: CFTimeInterval = 0, stage: Stage!, model: Model!
        override init(frame: NSRect) { super.init(frame: frame); addSubview(sparks); addSubview(cat) }
        required init?(coder: NSCoder) { fatalError() }
        override func layout() { super.layout(); cat.frame = bounds; sparks.frame = bounds }
        override func viewDidMoveToWindow() {
            link?.invalidate(); link = nil
            if window != nil { link = displayLink(target: self, selector: #selector(tick(_:))); link?.add(to: .main, forMode: .common) }
        }
        override func mouseDragged(with e: NSEvent) { stage.anim.heading = wrapAngle(stage.anim.heading + Float(e.deltaX) * 0.014) }
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
        override var mouseDownCanMoveWindow: Bool { false }
        @objc func tick(_ l: CADisplayLink) {
            let dt = last == 0 ? 1 / 60.0 : min(0.05, l.timestamp - last); last = l.timestamp
            stage.anim.gait = stage.gait
            if stage.anim.finished { stage.anim.play(stage.act, restart: true) }
            stage.anim.step(Float(dt)); cat.render(stage.anim, model.current, bones: stage.bones)
            // The preview runs on the spot, so its trail is carried backwards instead.
            let s = model.current, a = stage.anim, k = bounds.width / CGFloat(canvasW), h = CGFloat(a.heading), v: CGFloat = a.act == .run ? 420 : 0, feet = CGPoint(x: 120 * k, y: 58 * k)
            powers.step(dt, s.animal == .picture ? .none : s.power, style: s, feet: feet, k: k, act: a.act, cue: stage.cue, paw: CGPoint(x: feet.x + cos(h) * 33 * k, y: feet.y + sin(h) * 14 * k), drift: CGVector(dx: -cos(h) * v * k, dy: -sin(h) * v * 0.42 * k)); stage.cue = nil
            if !powers.empty || lit { lit = !powers.empty; sparks.show(powers.sparks(s, k: k), bounds) }
        }
    }
    func makeNSView(context: Context) -> Host { let h = Host(frame: .zero); h.stage = stage; h.model = model; return h }
    func updateNSView(_ v: Host, context: Context) {}
}

/// Left-aligned rows that wrap.
struct Flow: Layout {
    var gap: CGFloat = 6
    private func place(_ w: CGFloat, _ s: Subviews) -> (CGSize, [CGRect]) {
        var rows: [[(Int, CGSize)]] = [[]], x: CGFloat = 0
        for (i, v) in s.enumerated() { let z = v.sizeThatFits(.unspecified); if x + z.width > w, x > 0 { rows.append([]); x = 0 }; rows[rows.count - 1].append((i, z)); x += z.width + gap }
        var out = [CGRect](repeating: .zero, count: s.count), y: CGFloat = 0
        for r in rows {
            let total = r.reduce(0) { $0 + $1.1.width } + gap * CGFloat(max(0, r.count - 1)); var px = (w - total) / 2; let h = r.map(\.1.height).max() ?? 0
            for (i, z) in r { out[i] = CGRect(x: px, y: y, width: z.width, height: z.height); px += z.width + gap }
            y += h + gap
        }
        return (CGSize(width: w, height: max(0, y - gap)), out)
    }
    func sizeThatFits(proposal p: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize { place(p.width ?? 480, subviews).0 }
    func placeSubviews(in b: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        for (i, r) in place(b.width, subviews).1.enumerated() { subviews[i].place(at: CGPoint(x: b.minX + r.minX, y: b.minY + r.minY), proposal: .init(r.size)) }
    }
}

enum Thumbs {
    private static var cache: [String: NSImage] = [:]
    static func image(_ s: Style) -> NSImage {
        let key = "\(s)"; if let i = cache[key] { return i }
        if cache.count > 150 { cache.removeAll() }
        let crop = s.animal == .picture ? CGRect(x: 52, y: 40, width: 136, height: 136) : CGRect(x: 52, y: 38, width: 142, height: 142)
        let i = Still.image(s, heading: -2.2, scale: 1.4, crop: crop).map { NSImage(cgImage: $0, size: NSSize(width: 72, height: 72)) } ?? NSImage()
        cache[key] = i; return i
    }
}

struct Studio: View {
    @ObservedObject var model: Model
    @StateObject var stage = Stage()
    @State var tab = CommandLine.arguments.contains("--cursortab") ? 1 : 0
    @State private var confirmDelete: Style?

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                Image(nsImage: Still.badge(model.current, px: 72).map { NSImage(cgImage: $0, size: NSSize(width: 36, height: 36)) } ?? NSImage()).accessibilityHidden(true)
                Text("Cat Cursor").font(.system(size: 17, weight: .bold))
                Spacer()
                languages
                Toggle(isOn: $model.enabled) { Text(L(model.enabled ? "state.on" : "state.off")).font(.system(size: 13, weight: .semibold)) }.toggleStyle(.switch).tint(gold)
                    .accessibilityLabel("Cat cursor")
            }.padding(.horizontal, 20).padding(.top, 14).padding(.bottom, 6)

            HStack(alignment: .top, spacing: 18) {
                VStack(spacing: 12) {
                    ZStack(alignment: .bottomTrailing) {
                        ZStack {
                            Ellipse().fill(Color.black.opacity(0.055)).frame(width: 300, height: 126).offset(y: 74)
                            StageView(stage: stage, model: model).frame(width: 436, height: 400).offset(y: -20)
                        }.frame(maxWidth: .infinity).frame(height: 326).clipped()
                        HStack(spacing: 6) {
                            Text(L("stage.turn")).font(.system(size: 11)).foregroundStyle(.secondary)
                            Button(L("stage.bones")) { stage.bones.toggle() }.buttonStyle(Pill(on: stage.bones)).disabled(model.current.animal == .picture)
                        }
                    }
                    Flow { ForEach(Act.allCases) { a in Button(a.label) { stage.play(a); model.sound(a) }.buttonStyle(Pill(on: stage.act == a)) } }
                }.frame(maxWidth: .infinity)

                VStack(spacing: 10) {
                    Picker("", selection: $tab) { Text(L("tab.style")).tag(0); Text(L("tab.cursor")).tag(1) }.pickerStyle(.segmented).labelsHidden()
                    ScrollView { Group { if tab == 0 { StyleEditor(model: model) } else { CursorSettings(model: model) } }.id(Lang.now?.id).padding(14)      // made anew for another language: pop-up menus keep their old words otherwise
                     }
                        .background(RoundedRectangle(cornerRadius: 14).fill(card))
                }.frame(width: 300)
            }.padding(.horizontal, 20)

            gallery.padding(.top, 12)
        }
        .frame(minWidth: 860, minHeight: 690).background(page).preferredColorScheme(.light).tint(gold)
        .confirmationDialog(L("delete.ask", ["name": confirmDelete?.name ?? ""]), isPresented: Binding(get: { confirmDelete != nil }, set: { if !$0 { confirmDelete = nil } })) {
            Button(L("delete.title"), role: .destructive) { if let s = confirmDelete { model.remove(s) }; confirmDelete = nil }
        } message: { Text(L("delete.warning")) }
    }

    /// The globe is there so that people who can't read the current language still find it.
    private var languages: some View {
        Menu {
            Picker(L("language.title"), selection: $model.language) {
                Text(L("language.auto")).tag("")
                ForEach(Lang.all) { l in Text(l.file == nil || l.author.isEmpty ? l.name : "\(l.name) (\(l.author))").tag(l.id) }
            }.pickerStyle(.inline).labelsHidden()
            Divider()
            Button(L("language.add")) { model.addLanguage() }
            Button(L("language.create")) { model.createLanguage() }
            if Lang.now?.file != nil { Button(L("language.remove")) { model.removeLanguage() } }
        } label: { Label(Lang.now?.name ?? "English", systemImage: "globe").labelStyle(.titleAndIcon) }
            .menuStyle(.borderlessButton).tint(.black).fixedSize().accessibilityLabel(L("language.title"))
    }

    private var gallery: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 8) {
                Text(L("gallery.title")).font(.system(size: 13, weight: .bold))
                Spacer()
                Button(L("gallery.surprise")) { model.add(.random()) }.buttonStyle(Pill())
                Button(L("gallery.copy")) { model.duplicate() }.buttonStyle(Pill())
                if !model.current.isBuiltin { Button(L("gallery.delete")) { confirmDelete = model.current }.buttonStyle(Pill()) }
            }.padding(.horizontal, 20)
            ScrollViewReader { sc in
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 8) {
                        ForEach(model.custom.reversed() + Style.builtins) { s in
                            Button { model.selected = s.id } label: {
                                VStack(spacing: 2) {
                                    Image(nsImage: Thumbs.image(s)).frame(width: 78, height: 72)
                                    Text(s.title).font(.system(size: 11, weight: s.id == model.selected ? .bold : .regular)).lineLimit(1).frame(width: 78)
                                }.padding(.vertical, 6).padding(.horizontal, 4)
                                .background(RoundedRectangle(cornerRadius: 12).fill(s.id == model.selected ? gold.opacity(0.45) : card)).contentShape(Rectangle())
                            }.buttonStyle(.plain).id(s.id).accessibilityLabel(s.title).accessibilityAddTraits(s.id == model.selected ? .isSelected : [])
                        }
                    }.padding(.horizontal, 20).padding(.bottom, 16)
                }.onAppear { let first = CommandLine.arguments.contains("--film") ? "voltpaw" : model.selected; DispatchQueue.main.async { sc.scrollTo(first, anchor: .center) } }
                .onChange(of: model.selected) { _, n in withAnimation { sc.scrollTo(n, anchor: .center) } }
            }
        }
    }
}

struct StyleEditor: View {
    @ObservedObject var model: Model
    private func bind<T>(_ k: WritableKeyPath<Style, T>) -> Binding<T> { Binding(get: { model.current[keyPath: k] }, set: { v in model.edit { $0[keyPath: k] = v } }) }
    private func color(_ t: String, _ k: WritableKeyPath<Style, String>) -> some View {
        HStack { Text(t); Spacer(); ColorPicker(t, selection: Binding(get: { Color(nsColor: NSColor(hex: model.current[keyPath: k])) }, set: { c in let h = NSColor(c).hex; model.edit { $0[keyPath: k] = h } }), supportsOpacity: false).labelsHidden() }
    }
    private func slider(_ t: String, _ k: WritableKeyPath<Style, Float>, _ r: ClosedRange<Float>) -> some View {
        HStack { Text(t).lineLimit(1).minimumScaleFactor(0.7).frame(width: 92, alignment: .leading); Slider(value: bind(k), in: r).accessibilityLabel(t) }
    }
    private func title(_ t: String) -> some View { Text(t).font(.system(size: 12, weight: .bold)).padding(.top, 8) }

    var body: some View {
        let s = model.current, pic = s.animal == .picture
        VStack(alignment: .leading, spacing: 9) {
            HStack { Text(L("edit.name")); TextField(L("edit.name"), text: Binding(get: { model.current.title }, set: { v in if v != model.current.title { model.edit { $0.name = v } } })).textFieldStyle(.roundedBorder) }
            if s.isBuiltin { Text(L("edit.copyNote")).font(.system(size: 11)).foregroundStyle(.secondary) }
            Picker(L("edit.character"), selection: Binding(get: { s.animal }, set: { a in model.edit { let old = $0.animal; if $0.word == old.word { $0.word = a.word }; $0.animal = a; if a == .fox { $0.fluff = 2.4 } else if old == .fox { $0.fluff = 1 } } })) { ForEach(Animal.allCases) { Text($0.label).tag($0) } }
            if pic {
                HStack { Text(L("edit.emoji")); TextField("🐸", text: Binding(get: { s.emoji }, set: { v in model.edit { $0.emoji = v.last.map(String.init) ?? ""; $0.imageFile = nil } })).textFieldStyle(.roundedBorder).frame(width: 60); Spacer(); Button(L("edit.emojiList")) { NSApp.orderFrontCharacterPalette(nil) } }
                Button(L("edit.ownPicture")) { model.choosePicture() }
            } else {
                title(L("edit.coat"))
                Picker(L("edit.pattern"), selection: bind(\.pattern)) { ForEach(Pattern.allCases) { Text($0.label).tag($0) } }
                color(L("edit.mainColour"), \.fur)
                if s.pattern != .solid || s.animal == .bear { color(L("edit.secondColour"), \.fur2) }
                color(L("edit.insideEars"), \.inner)
                title(L("edit.face"))
                color(L("edit.eyes"), \.eye); color(L("edit.pupils"), \.pupil)
                slider(L("edit.eyeSize"), \.eyeSize, 0.6...1.4); slider(L("edit.pupilSize"), \.pupilSize, 0.3...0.95)
                if s.animal == .cat || s.animal == .bunny || s.animal == .bear { Toggle(L("edit.nose"), isOn: bind(\.nose)) }
                title(L("edit.shape"))
                slider(L("edit.body"), \.chub, 0.8...1.35); slider(L("edit.head"), \.head, 0.8...1.25); slider(L("edit.ears"), \.ears, 0.5...1.5); slider(L("edit.tail"), \.tail, 0.4...1.3)
                if s.animal != .bunny && s.animal != .bear { slider(L("edit.fluff"), \.fluff, 0.8...3) }
                title(L("edit.extras"))
                Picker(L("edit.wearing"), selection: bind(\.accessory)) { ForEach(Accessory.allCases) { Text($0.label).tag($0) } }
                if s.accessory != .none || s.pattern.rawValue >= 6 { color(L("edit.itsColour"), \.accessoryColor) }
                Picker(L("edit.power"), selection: bind(\.power)) { ForEach(Power.allCases) { Text($0.label).tag($0) } }
            }
            title(L("edit.sticker"))
            color(L("edit.edgeColour"), \.outline); slider(L("edit.edgeWidth"), \.outlineWidth, 0...2)
            HStack { Text(L("edit.says")); TextField(L("word.meow"), text: Binding(get: { model.current.says }, set: { v in if v != model.current.says { model.edit { $0.word = String(v.prefix(10)) } } })).textFieldStyle(.roundedBorder) }
            color(L(s.power == .none ? "edit.hearts" : "edit.powerColour"), \.accent)
        }.font(.system(size: 12.5)).frame(maxWidth: .infinity, alignment: .leading)
    }
}

struct CursorSettings: View {
    @ObservedObject var model: Model
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack { Text(L("cursor.size")).lineLimit(1).minimumScaleFactor(0.7).frame(width: 70, alignment: .leading); Slider(value: $model.size, in: 36...150).accessibilityLabel(L("cursor.size")) }
            HStack { Text(L("cursor.opacity")).lineLimit(1).minimumScaleFactor(0.7).frame(width: 70, alignment: .leading); Slider(value: $model.opacity, in: 0.3...1).accessibilityLabel(L("cursor.opacity")) }
            Divider()
            Toggle(L("cursor.hideArrow"), isOn: $model.hidePointer)
            Toggle(L("cursor.dot"), isOn: $model.showDot).disabled(!model.hidePointer)
            Toggle(L("cursor.typing"), isOn: $model.hideTyping)
            Toggle(L("cursor.naps"), isOn: $model.naps)
            Divider()
            Toggle(L("cursor.sounds"), isOn: Binding(get: { model.sounds }, set: { model.sounds = $0; model.sound(.meow) }))
            HStack { Text(L("cursor.volume")).lineLimit(1).minimumScaleFactor(0.7).frame(width: 70, alignment: .leading); Slider(value: $model.soundVolume, in: 0.05...1) { if !$0 { model.sound(.meow) } }.accessibilityLabel(L("cursor.volume")) }.disabled(!model.sounds)
            Divider()
            Toggle(L("cursor.login"), isOn: Binding(get: { model.atLogin }, set: { model.atLogin = $0 }))
            if let e = model.loginError { Text(e).font(.system(size: 11)).foregroundStyle(.red) }
            Divider()
            Text(L("cursor.reactsTitle")).font(.system(size: 12, weight: .bold))
            Text(["click", "drag", "scroll", "volume", "gentle", "hard", "opening", "alone"].map { L("reacts.\($0)") }.joined(separator: "\n")).font(.system(size: 12)).lineSpacing(4).foregroundStyle(.secondary)
            Text(L("cursor.shortcut", ["keys": "Control-Option-Command-C"])).font(.system(size: 12)).foregroundStyle(.secondary)
        }.font(.system(size: 12.5)).toggleStyle(.checkbox).frame(maxWidth: .infinity, alignment: .leading)
    }
}

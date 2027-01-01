import AppKit
import CoreAudio
import QuartzCore

/// Hides the real arrow system-wide. A background app needs this window-server property for the hide to stick.
enum SystemPointer {
    private typealias Conn = @convention(c) () -> Int32
    private typealias SetProp = @convention(c) (Int32, Int32, CFString, CFTypeRef) -> Int32
    private static var hidden = 0
    private static let ready: Bool = {
        let h = dlopen(nil, RTLD_NOW)
        guard let a = dlsym(h, "_CGSDefaultConnection") ?? dlsym(h, "CGSMainConnectionID"), let b = dlsym(h, "CGSSetConnectionProperty") else { return false }
        let c = unsafeBitCast(a, to: Conn.self)()
        return unsafeBitCast(b, to: SetProp.self)(c, c, "SetsCursorInBackground" as CFString, kCFBooleanTrue) == 0
    }()
    private static let isVisible: (@convention(c) () -> UInt32)? = dlsym(dlopen(nil, RTLD_NOW), "CGCursorIsVisible").map { unsafeBitCast($0, to: (@convention(c) () -> UInt32).self) }
    static var visible: Bool { (isVisible?() ?? 1) != 0 }

    static func hide() {
        guard ready else { return }
        if hidden == 0 { if CGDisplayHideCursor(CGMainDisplayID()) == .success { hidden = 1 } }
        else if visible {       // macOS brings the arrow back when apps activate: release our hide and take it again
            CGDisplayShowCursor(CGMainDisplayID()); CGDisplayHideCursor(CGMainDisplayID())
        }
    }
    static func show() { if hidden > 0 { CGDisplayShowCursor(CGMainDisplayID()); hidden = 0 } }
}

enum SystemVolume {
    static func read() -> Float? {
        var dev = AudioDeviceID(0), n = UInt32(MemoryLayout<AudioDeviceID>.size)
        var a = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultOutputDevice, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &a, 0, nil, &n, &dev) == noErr else { return nil }
        var v = Float32(0); n = 4
        a = AudioObjectPropertyAddress(mSelector: AudioObjectPropertySelector(0x766D7663) /* 'vmvc' main volume */, mScope: kAudioDevicePropertyScopeOutput, mElement: kAudioObjectPropertyElementMain)
        guard AudioObjectGetPropertyData(dev, &a, 0, nil, &n, &v) == noErr else { return nil }
        var mute = UInt32(0); n = 4
        a.mSelector = kAudioDevicePropertyMute
        if AudioObjectGetPropertyData(dev, &a, 0, nil, &n, &mute) == noErr, mute == 1 { return 0 }
        return v
    }
}

func overlayWindow(_ size: CGSize, level: Int) -> NSWindow {
    let w = NSPanel(contentRect: CGRect(origin: .zero, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    w.isOpaque = false; w.backgroundColor = .clear; w.hasShadow = false; w.ignoresMouseEvents = true; w.hidesOnDeactivate = false; w.isReleasedWhenClosed = false
    w.level = NSWindow.Level(level); w.animationBehavior = .none
    w.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
    return w
}

final class Overlay: NSObject {
    let follower = Follower()
    private let cat = CatView(frame: .zero)
    private let win = overlayWindow(CGSize(width: 100, height: 100), level: 2001)
    private let dotWin = overlayWindow(CGSize(width: 96, height: 96), level: 2002)
    private let dot = CALayer(), glyph = CALayer()
    private var link: CADisplayLink?, before: CFTimeInterval = 0
    private var nextPointer = 0.0, nextGlyph = 0.0, nextScan = 0.0, nextVolume = 0.0
    private var scanning = false, lastPoint: CGPoint?, lastFrame: CGRect?
    private var wakeMonitors: [Any] = [], idleTimer: Timer?
    private var parked: Bool { idleTimer != nil }
    private var lastScan = -Double.infinity, dotVisible = false
    private let polls = DispatchQueue(label: "local.catcursor.polls", qos: .utility)
    private var counts = SIMD3<UInt32>(), keys: UInt32 = 0, typingHidden = false, fade: CGFloat = 1
    private var scroll: CGFloat = 0, monitors: [Any] = [], volume: Float?, volumeEvent: Float?, busyUntil: CFTimeInterval = 0, menuOpen = false, observers: [NSObjectProtocol] = []
    private var arrowSig = "", glyphSig = ""
    let yarn = Yarn(), power = PowerLayer()
    /// Self-test only: replaces the real mouse.
    var script: ((Double) -> MouseSample?)?
    private var scriptT = 0.0
    private(set) var running = false
    var model: Model!

    override init() {
        super.init()
        win.contentView = cat
        let v = NSView(); v.wantsLayer = true; dotWin.contentView = v
        dot.bounds = CGRect(x: 0, y: 0, width: 9, height: 9); dot.cornerRadius = 4.5; dot.position = CGPoint(x: 48, y: 48)
        dot.borderWidth = 1.5; dot.borderColor = NSColor.white.cgColor; dot.backgroundColor = NSColor(white: 0.25, alpha: 0.95).cgColor
        dot.shadowOpacity = 0.3; dot.shadowRadius = 1.5; dot.shadowOffset = .zero
        v.layer!.addSublayer(dot); v.layer!.addSublayer(glyph)
    }

    func start() {
        guard !running else { return }
        running = true; before = 0; lastFrame = nil; lastPoint = nil
        nextScan = 0; nextGlyph = 0; nextVolume = 0; nextPointer = 0
        counts = readCounts(); keys = CGEventSource.counterForEventType(.combinedSessionState, eventType: .keyDown)
        volume = nil; volumeEvent = nil; arrowSig = Self.signature(NSCursor.arrow)
        follower.jump(to: CGPoint(x: NSEvent.mouseLocation.x + 60, y: NSEvent.mouseLocation.y + 30))
        win.alphaValue = 1; fade = 1; typingHidden = false
        win.orderFrontRegardless()
        let onScroll: (NSEvent) -> Void = { [weak self] e in self?.scroll += e.scrollingDeltaY == 0 ? e.scrollingDeltaX : e.scrollingDeltaY }
        if let g = NSEvent.addGlobalMonitorForEvents(matching: .scrollWheel, handler: onScroll) { monitors.append(g) }
        if let l = NSEvent.addLocalMonitorForEvents(matching: .scrollWheel, handler: { onScroll($0); return $0 }) { monitors.append(l) }
        let nc = NSWorkspace.shared.notificationCenter
        observers = [nc.addObserver(forName: NSWorkspace.willLaunchApplicationNotification, object: nil, queue: .main) { [weak self] _ in self?.busyUntil = CACurrentMediaTime() + 12 },
                     nc.addObserver(forName: NSWorkspace.didLaunchApplicationNotification, object: nil, queue: .main) { [weak self] _ in self?.busyUntil = min(self?.busyUntil ?? 0, CACurrentMediaTime() + 0.8) }]
        makeLink()
    }
    func stop() {
        guard running else { return }
        setIdleRate(0); running = false; link?.invalidate(); link = nil
        monitors.forEach(NSEvent.removeMonitor); monitors = []
        observers.forEach(NSWorkspace.shared.notificationCenter.removeObserver); observers = []
        win.orderOut(nil); dotWin.orderOut(nil); dotVisible = false; power.hide(); yarn.remove(); SystemPointer.show()
    }
    private func makeLink() {
        link?.invalidate()
        link = win.displayLink(target: self, selector: #selector(frame(_:)))
        link?.preferredFrameRateRange = CAFrameRateRange(minimum: 30, maximum: 60, preferred: 60)
        link?.add(to: .main, forMode: .common)       // .common keeps the cat alive while menus are open
    }

    // Only listen for motion while parked. Registering a global monitor during
    // tracking would dispatch every event from a high-polling-rate mouse.
    private func setIdleRate(_ fps: Double) {
        if fps == 0 {
            guard parked else { return }
            idleTimer?.invalidate(); idleTimer = nil
            link?.isPaused = false
            wakeMonitors.forEach(NSEvent.removeMonitor); wakeMonitors.removeAll()
            return
        }
        let interval = 1 / fps
        if idleTimer?.timeInterval == interval { return }
        idleTimer?.invalidate()
        link?.isPaused = true
        let pulse = Timer(timeInterval: interval, repeats: true) { [weak self] _ in
            guard let self, self.running, self.parked else { return }
            self.advance(CACurrentMediaTime())
        }
        pulse.fireDate = Date(timeIntervalSinceNow: interval)
        pulse.tolerance = interval * 0.05
        idleTimer = pulse
        RunLoop.main.add(pulse, forMode: .common)
        guard wakeMonitors.isEmpty else { return }
        let events: NSEvent.EventTypeMask = [.mouseMoved, .leftMouseDown, .rightMouseDown, .otherMouseDown,
                                               .leftMouseDragged, .rightMouseDragged, .otherMouseDragged, .scrollWheel]
        let wake: (NSEvent) -> Void = { [weak self] _ in
            guard let self, self.parked, self.running else { return }
            self.setIdleRate(0)
            if self.win.alphaValue == 0 { self.win.alphaValue = 0.01 }
            // The new display rate may not take effect until the next refresh.
            self.positionDot(NSEvent.mouseLocation, show: self.model.showDot && self.model.hidePointer)
            self.nextGlyph = 0
            DispatchQueue.main.async { [weak self] in
                guard let self, self.running, !self.parked else { return }
                self.advance(CACurrentMediaTime())
            }
        }
        if let g = NSEvent.addGlobalMonitorForEvents(matching: events, handler: wake) { wakeMonitors.append(g) }
        if let l = NSEvent.addLocalMonitorForEvents(matching: events, handler: { wake($0); return $0 }) { wakeMonitors.append(l) }
    }

    private func positionDot(_ point: CGPoint, show: Bool) {
        if !show {
            if dotVisible { dotWin.orderOut(nil); dotVisible = false }
            return
        }
        if point != lastPoint {
            lastPoint = point
            dotWin.setFrameOrigin(CGPoint(x: point.x - 48, y: point.y - 48))
        }
        if !dotVisible { dotWin.orderFrontRegardless(); dotVisible = true }
    }

    private func readCounts() -> SIMD3<UInt32> {
        SIMD3(CGEventSource.counterForEventType(.combinedSessionState, eventType: .leftMouseDown),
              CGEventSource.counterForEventType(.combinedSessionState, eventType: .rightMouseDown),
              CGEventSource.counterForEventType(.combinedSessionState, eventType: .otherMouseDown))
    }
    private static func signature(_ c: NSCursor) -> String { "\(c.image.size)\(c.hotSpot)" }

    private func sample(_ p: CGPoint, keysNow: UInt32) -> MouseSample {
        var m = MouseSample(); m.p = p
        let b = NSEvent.pressedMouseButtons; m.left = b & 1 != 0; m.right = b & 2 != 0; m.other = b & 4 != 0
        let c = readCounts()
        m.leftClicks = Int(c[0] &- counts[0]); m.rightClicks = Int(c[1] &- counts[1]); m.otherClicks = Int(c[2] &- counts[2]); counts = c
        m.scroll = scroll; scroll = 0; m.volume = volumeEvent; volumeEvent = nil
        m.busy = CACurrentMediaTime() < busyUntil; m.small = menuOpen
        m.typed = keysNow != keys
        return m
    }

    // Keep synchronous WindowServer and audio queries off the input thread.
    // Only one poll may be in flight, including when the system is busy.
    private func poll(_ now: Double, click: Bool) {
        if click { nextScan = min(nextScan, lastScan + 0.18) }
        if !scanning && (now >= nextScan || now >= nextVolume) {
            let scan = now >= nextScan, audio = now >= nextVolume
            if scan { lastScan = now; nextScan = now + (menuOpen ? 0.25 : parked ? 5 : 1.5) }
            if audio { nextVolume = now + (parked ? 0.75 : 0.35) }
            scanning = true
            polls.async { [weak self] in
                let v = audio ? SystemVolume.read() : nil
                let menu: Bool? = scan ? Self.hasMenu() : nil
                DispatchQueue.main.async {
                    guard let self else { return }
                    self.scanning = false
                    guard self.running else { return }
                    if let menu { self.menuOpen = menu }
                    if let v {
                        if let o = self.volume, abs(o - v) > 0.004 { self.volumeEvent = v }
                        self.volume = v
                    }
                }
            }
        }
        guard now >= nextGlyph else { return }
        nextGlyph = now + (parked ? 2 : 0.18)
        if model.showDot, model.hidePointer, !typingHidden, let c = NSCursor.currentSystem {
            let sig = Self.signature(c)
            if sig != glyphSig {
                glyphSig = sig
                CATransaction.begin(); CATransaction.setDisableActions(true)
                if sig == arrowSig { glyph.isHidden = true; dot.isHidden = false }
                else {
                    var r = CGRect(origin: .zero, size: c.image.size)
                    glyph.contents = c.image.cgImage(forProposedRect: &r, context: nil, hints: [.ctm: NSAffineTransform(transform: AffineTransform(scale: 2))])
                    glyph.frame = CGRect(x: 48 - c.hotSpot.x, y: 48 - (c.image.size.height - c.hotSpot.y), width: c.image.size.width, height: c.image.size.height)
                    glyph.isHidden = false; dot.isHidden = true
                }
                CATransaction.commit()
            }
        }
    }

    private static func hasMenu() -> Bool {
        let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
        return list.contains { ($0[kCGWindowLayer as String] as? Int) == 101 }
    }

    @objc private func frame(_ l: CADisplayLink) {
        if running && !parked { advance(l.timestamp) }
    }

    private func advance(_ now: Double) {
        let elapsed = now - before
        // Some displays ignore preferredFrameRateRange. Keep a software cap
        // as well, and use elapsed time so naps and play stay on time.
        if before != 0 && elapsed < 1.0 / 60 - 0.001 { return }
        let dt = before == 0 ? 1 / 60.0 : min(parked ? 0.35 : 0.05, elapsed)
        before = now
        var m: MouseSample
        if let s = script {
            scriptT += dt; guard let x = s(scriptT) else { NSApp.terminate(nil); return }; m = x
        } else {
            let kc = CGEventSource.counterForEventType(.combinedSessionState, eventType: .keyDown)
            m = sample(NSEvent.mouseLocation, keysNow: kc)
            keys = kc
            poll(now, click: m.leftClicks + m.rightClicks + m.otherClicks > 0)
        }
        if model.hidePointer, script == nil {
            if now >= nextPointer { SystemPointer.hide(); nextPointer = now + (parked ? 0.3 : 0.1) }
        } else { SystemPointer.show(); nextPointer = 0 }
        let k = CGFloat(model.size) / 100
        follower.size = k; follower.allowSleep = model.naps; follower.toy = model.toy
        let wasP = follower.pos
        follower.step(dt, m)
        if script == nil, let c = follower.cue { model.sound(c) }

        let act = follower.anim.act
        if m.typed, model.hideTyping, follower.idle > 0.3 { typingHidden = true }
        if !model.hideTyping || follower.idle < 0.05 || follower.calm > 30 && act == .play { typingHidden = false }
        positionDot(m.p, show: model.showDot && model.hidePointer && !typingHidden)
        yarn.step(dt, pointer: m.p, held: m.left, catDrag: false)
        let target: CGFloat = typingHidden ? 0 : 1
        fade += (target - fade) * CGFloat(1 - exp(-10 * dt))
        if abs(fade - target) < 0.003 { fade = target }
        let alpha = fade * CGFloat(model.opacity)
        // The timer owns the fully hidden state. Restore opacity before
        // handing updates back to the window's display link.
        if win.alphaValue != alpha { win.alphaValue = alpha }
        let settled = follower.idle > 1 && hypot(follower.pos.x - wasP.x, follower.pos.y - wasP.y) < 0.05 &&
                      !m.left && !m.right && !m.other && !yarn.moving && !power.showing && fade == target
        let rest = settled && (act == .sleep || act == .sit || act == .idle) && follower.anim.t > 0.6
        let idleRate: Double
        if !settled || script != nil { idleRate = 0 }
        else if alpha == 0 { idleRate = 4 }
        else if rest { idleRate = act == .sleep ? 5 : 10 }
        else { idleRate = 20 }
        setIdleRate(idleRate)
        guard alpha > 0 else {
            if power.showing { power.hide() }
            return
        }

        // Round window geometry once. Tiny spring deltas and fractional cat
        // sizes used to cause a WindowServer resize even at complete rest.
        let q = k * (follower.shrink < 0.995 ? follower.shrink : 1)
        let rect = CGRect(x: (follower.pos.x - CGFloat(originU.x) * q).rounded(),
                          y: (follower.pos.y - CGFloat(originU.y) * q).rounded(),
                          width: (CGFloat(canvasW) * q).rounded(), height: (CGFloat(canvasH) * q).rounded())
        let resized = rect.size != lastFrame?.size
        if resized { win.setFrame(rect, display: false) }
        else if rect.origin != lastFrame?.origin { win.setFrameOrigin(rect.origin) }
        lastFrame = rect
        let style = model.current
        cat.render(follower.anim, style)
        if style.power != .none || power.showing {
            power.step(dt, style, follower, k: q, alpha: alpha)
        }
    }

    var windowNumber: Int { win.windowNumber }
}

/// A ball of yarn that lives on the screen. Drag it, throw it, or let the cat bump into it.
final class Yarn: NSObject {
    private var win: NSWindow?, view: YarnView?
    private var c = CGPoint.zero, v = CGVector.zero, spin: CGFloat = 0, grabbed = false, lastP = CGPoint.zero
    private let r: CGFloat = 17
    var moving: Bool { win != nil && (grabbed || hypot(v.dx, v.dy) > 3) }
    var present: Bool { win != nil }

    func toss(from p: CGPoint) {
        if win == nil {
            let w = overlayWindow(CGSize(width: 64, height: 64), level: 2000); w.ignoresMouseEvents = false
            let y = YarnView(frame: CGRect(x: 0, y: 0, width: 64, height: 64)); y.owner = self
            w.contentView = y; win = w; view = y
        }
        c = CGPoint(x: p.x, y: p.y); v = CGVector(dx: .random(in: 380...620) * (Bool.random() ? 1 : -1), dy: .random(in: -300...300))
        win?.orderFrontRegardless(); place()
    }
    func remove() { win?.orderOut(nil); win = nil; view = nil }
    func recolor() { view?.needsDisplay = true }
    func grab() { grabbed = true; v = .zero }
    private func place() { win?.setFrameOrigin(CGPoint(x: c.x - 32, y: c.y - 32)) }

    func step(_ dt: Double, pointer p: CGPoint, held: Bool, catDrag: Bool) {
        guard win != nil else { return }
        let d = CGFloat(dt), pv = CGVector(dx: (p.x - lastP.x) / d, dy: (p.y - lastP.y) / d); lastP = p
        if grabbed {
            if held {
                v.dx += (pv.dx - v.dx) * 0.35; v.dy += (pv.dy - v.dy) * 0.35
                spin -= (p.x - c.x) / r; c = p
            } else { grabbed = false; let s = hypot(v.dx, v.dy); if s > 1600 { v.dx *= 1600 / s; v.dy *= 1600 / s } }
        } else {
            let ox = c.x - p.x, oy = c.y - p.y, dd = hypot(ox, oy), sp = hypot(pv.dx, pv.dy)
            if !held, dd < r + 4, sp > 420 { let n = max(dd, 1), push = min(700, sp * 0.45); v = CGVector(dx: ox / n * push * 0.4 + pv.dx / sp * push, dy: oy / n * push * 0.4 + pv.dy / sp * push) }
            c.x += v.dx * d; c.y += v.dy * d; spin -= v.dx * d / r
            let f = CGFloat(exp(-1.5 * dt)); v.dx *= f; v.dy *= f
            if hypot(v.dx, v.dy) < 3 { v = .zero }
            let scr = (NSScreen.screens.first { $0.frame.contains(c) } ?? NSScreen.screens.min { a, b in hypot(a.frame.midX - c.x, a.frame.midY - c.y) < hypot(b.frame.midX - c.x, b.frame.midY - c.y) })?.visibleFrame ?? .zero
            let b = scr.insetBy(dx: r, dy: r)
            if c.x < b.minX { c.x = b.minX; v.dx = abs(v.dx) * 0.7 }; if c.x > b.maxX { c.x = b.maxX; v.dx = -abs(v.dx) * 0.7 }
            if c.y < b.minY { c.y = b.minY; v.dy = abs(v.dy) * 0.7 }; if c.y > b.maxY { c.y = b.maxY; v.dy = -abs(v.dy) * 0.7 }
        }
        if moving { place(); view?.spin = spin; view?.needsDisplay = true }
    }
}

final class YarnView: NSView {
    weak var owner: Yarn?
    var spin: CGFloat = 0
    override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
    override func hitTest(_ p: NSPoint) -> NSView? { hypot(p.x - 32, p.y - 32) < 20 ? self : nil }
    override func mouseDown(with e: NSEvent) { owner?.grab() }
    override func rightMouseDown(with e: NSEvent) { owner?.remove() }
    override func draw(_ d: NSRect) {
        let c = NSGraphicsContext.current!.cgContext, r: CGFloat = 16, gold = NSColor(hex: Look.now.accentHex).cgColor, dark = NSColor(hex: Look.now == .yarn ? "8E2239" : "B98A1E").cgColor
        c.setFillColor(NSColor(white: 0, alpha: 0.14).cgColor); c.fillEllipse(in: CGRect(x: 20, y: 11, width: 34, height: 11))
        let tail = CGMutablePath(); tail.move(to: CGPoint(x: 38, y: 18)); tail.addCurve(to: CGPoint(x: 61, y: 15), control1: CGPoint(x: 48, y: 8), control2: CGPoint(x: 52, y: 22))
        c.setLineCap(.round)
        c.addPath(tail); c.setStrokeColor(.white); c.setLineWidth(4.6); c.strokePath()
        c.setFillColor(.white); c.fillEllipse(in: CGRect(x: 32 - r - 1.8, y: 32 - r - 1.8, width: 2 * r + 3.6, height: 2 * r + 3.6))
        c.addPath(tail); c.setStrokeColor(gold); c.setLineWidth(2); c.strokePath()
        c.translateBy(x: 32, y: 32); c.rotate(by: spin)
        c.addEllipse(in: CGRect(x: -r, y: -r, width: 2 * r, height: 2 * r)); c.clip(); c.setFillColor(gold); c.fill(CGRect(x: -r, y: -r, width: 2 * r, height: 2 * r))
        c.setStrokeColor(dark); c.setLineWidth(1.1)
        for (g, n) in [(0.5, 5), (-1.0, 4), (2.2, 4)] as [(CGFloat, Int)] {
            c.saveGState(); c.rotate(by: g)
            for i in 0..<n { let y = 3 + CGFloat(i) * 3.2; c.move(to: CGPoint(x: -r, y: y - 5)); c.addQuadCurve(to: CGPoint(x: r * 0.7, y: y - 3), control: CGPoint(x: 0, y: y + 7)); c.strokePath() }
            c.restoreGState()
        }
    }
}

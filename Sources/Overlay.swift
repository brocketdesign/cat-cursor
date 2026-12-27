import AppKit
import CoreAudio
import IOKit.pwr_mgt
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

/// Video players and browsers ask macOS to keep the screen on while something is playing.
enum VideoPlayback {
    /// Tools that keep the screen on by themselves, with nothing playing.
    private static let keepAwake: Set = ["caffeinate", "Amphetamine", "KeepingYouAwake", "Lungo", "Theine"]
    static var active: Bool { !players.isEmpty }
    /// The programs that are keeping the screen on for something to watch.
    static var players: [String] {
        var out: Unmanaged<CFDictionary>?
        guard IOPMCopyAssertionsByProcess(&out) == kIOReturnSuccess, let all = out?.takeRetainedValue() as? [NSNumber: [[String: Any]]] else { return [] }
        return all.compactMap { pid, held in
            var buffer = [CChar](repeating: 0, count: 256)
            let name = proc_name(pid.int32Value, &buffer, 256) > 0 ? String(cString: buffer) : ""
            return held.contains { counts($0["AssertType"] as? String ?? "", from: name) } ? name : nil
        }
    }
    static func counts(_ type: String, from program: String) -> Bool {
        (type == "PreventUserIdleDisplaySleep" || type == "NoDisplaySleepAssertion") && !keepAwake.contains(program)
    }
}

/// Is there a window filling the screen the pointer is on?
enum FullScreen {
    static func underPointer(_ list: [[String: Any]]) -> Bool {
        guard let at = CGEvent(source: nil)?.location else { return false }
        var id = CGDirectDisplayID(), found: UInt32 = 0
        guard CGGetDisplaysWithPoint(at, 1, &id, &found) == .success, found > 0 else { return false }
        let screen = CGDisplayBounds(id)
        let notch = NSScreen.screens.first { ($0.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value == id }?.safeAreaInsets.top ?? 0
        func bounds(_ w: [String: Any]) -> CGRect { (w[kCGWindowBounds as String] as? NSDictionary).flatMap { CGRect(dictionaryRepresentation: $0) } ?? .zero }
        func layer(_ w: [String: Any]) -> Int { w[kCGWindowLayer as String] as? Int ?? -1 }
        // On a screen with a notch a full-screen window starts below it, like a zoomed one, but without the menu bar.
        let menuBar = list.contains { layer($0) == 24 && screen.contains(bounds($0).origin) }
        return list.contains { w in
            guard layer(w) == 0, (w[kCGWindowAlpha as String] as? Double ?? 1) > 0, (w[kCGWindowOwnerPID as String] as? Int32) != getpid() else { return false }
            return fills(bounds(w), screen: screen, notch: notch, menuBar: menuBar)
        }
    }
    static func fills(_ window: CGRect, screen: CGRect, notch: CGFloat, menuBar: Bool) -> Bool {
        guard abs(window.minX - screen.minX) < 2, abs(window.width - screen.width) < 2, abs(window.maxY - screen.maxY) < 2 else { return false }
        return abs(window.minY - screen.minY) < 2 || notch > 0 && !menuBar && window.minY - screen.minY <= notch + 8
    }
}

/// A puff of little stars where the sleeping character was.
final class Sparkles {
    private let side: CGFloat = 260
    private lazy var win: NSWindow = { let w = overlayWindow(CGSize(width: side, height: side), level: 2001); let v = NSView(); v.wantsLayer = true; w.contentView = v; return w }()
    private var gone: DispatchWorkItem?
    var windowNumber: Int { win.windowNumber }

    func burst(at p: CGPoint, scale k: CGFloat) {
        hide()
        guard let root = win.contentView?.layer else { return }
        win.setFrameOrigin(CGPoint(x: p.x - side / 2, y: p.y - side / 2)); win.orderFrontRegardless()
        let mid = CGPoint(x: side / 2, y: side / 2), now = CACurrentMediaTime()
        let colors: [NSColor] = [NSColor(red: 1, green: 0.82, blue: 0.30, alpha: 1), NSColor(red: 1, green: 0.62, blue: 0.75, alpha: 1), NSColor(red: 0.66, green: 0.80, blue: 1, alpha: 1), .white]
        func move(_ key: String, _ from: Any, _ to: Any) -> CABasicAnimation { let a = CABasicAnimation(keyPath: key); a.fromValue = from; a.toValue = to; return a }
        func run(_ l: CALayer, _ parts: [CAAnimation], delay: Double, time: Double) {
            let g = CAAnimationGroup(); g.animations = parts; g.beginTime = now + delay; g.duration = time; g.timingFunction = CAMediaTimingFunction(name: .easeOut)
            l.opacity = 0; l.add(g, forKey: "puff"); root.addSublayer(l)
        }
        let ring = CAShapeLayer(); ring.frame = root.bounds; ring.fillColor = nil; ring.strokeColor = colors[0].cgColor; ring.lineWidth = 3
        ring.path = CGPath(ellipseIn: CGRect(x: mid.x - 46 * k, y: mid.y - 46 * k, width: 92 * k, height: 92 * k), transform: nil)
        ring.shadowColor = colors[0].cgColor; ring.shadowOpacity = 1; ring.shadowRadius = 8; ring.shadowOffset = .zero
        run(ring, [move("transform.scale", 0.2, 1.5), move("opacity", 0.9, 0)], delay: 0, time: 0.9)
        for i in 0..<28 {
            let r = CGFloat.random(in: 5...12) * max(0.7, k), path = CGMutablePath()
            path.move(to: CGPoint(x: 0, y: r))
            for (x, y) in [(r, 0), (0, -r), (-r, 0), (0, r)] as [(CGFloat, CGFloat)] { path.addQuadCurve(to: CGPoint(x: x, y: y), control: .zero) }
            let star = CAShapeLayer(), c = colors[i % colors.count]; star.path = path; star.fillColor = c.cgColor; star.position = mid
            star.shadowColor = c.cgColor; star.shadowOpacity = 0.9; star.shadowRadius = 5; star.shadowOffset = .zero
            let a = CGFloat(i) / 28 * 2 * .pi + .random(in: -0.2...0.2), d = CGFloat.random(in: 35...85) * max(0.8, k)
            let end = CGPoint(x: mid.x + cos(a) * d, y: mid.y + sin(a) * d * 0.7 + .random(in: 15...55))
            run(star, [move("position", NSValue(point: mid), NSValue(point: end)), move("transform.scale", 1.2, 0.1), move("transform.rotation.z", 0, CGFloat.random(in: -3...3)), move("opacity", 1, 0)], delay: .random(in: 0...0.45), time: .random(in: 0.9...1.4))
        }
        let w = DispatchWorkItem { [weak self] in self?.hide() }; gone = w
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.1, execute: w)
    }
    func hide() {
        gone?.cancel(); gone = nil
        win.contentView?.layer?.sublayers?.forEach { $0.removeFromSuperlayer() }; win.orderOut(nil)
    }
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
    private var link: CADisplayLink?, before: CFTimeInterval = 0, slow: Double = 0, tick = 0
    private var counts: [UInt32] = [0, 0, 0], keys: UInt32 = 0, typingHidden = false, cinema: Double = 0, fade: CGFloat = 1
    private var scroll: CGFloat = 0, monitors: [Any] = [], volume: Float?, volumeEvent: Float?, busyUntil: CFTimeInterval = 0, menuOpen = false, observers: [NSObjectProtocol] = []
    private var arrowSig = "", glyphSig = ""
    let yarn = Yarn(), power = PowerLayer(), sparkles = Sparkles()
    /// A full-screen video is playing where the pointer is. The test sets it by hand.
    var filmOn = false
    private let dozeFor = 6.0, vanishFor = 1.4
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
        running = true; before = 0
        counts = readCounts(); keys = CGEventSource.counterForEventType(.combinedSessionState, eventType: .keyDown)
        volume = SystemVolume.read(); arrowSig = Self.signature(NSCursor.arrow)
        follower.jump(to: CGPoint(x: NSEvent.mouseLocation.x + 60, y: NSEvent.mouseLocation.y + 30))
        win.orderFrontRegardless(); dotWin.orderFrontRegardless()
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
        running = false; link?.invalidate(); link = nil
        monitors.forEach(NSEvent.removeMonitor); monitors = []
        observers.forEach(NSWorkspace.shared.notificationCenter.removeObserver); observers = []
        win.orderOut(nil); dotWin.orderOut(nil); power.hide(); yarn.remove(); sparkles.hide(); cinema = 0; filmOn = false; SystemPointer.show()
    }
    private func makeLink() {
        link?.invalidate()
        link = win.displayLink(target: self, selector: #selector(frame(_:)))
        link?.add(to: .main, forMode: .common)       // .common keeps the cat alive while menus are open
    }

    private func readCounts() -> [UInt32] {
        [.leftMouseDown, .rightMouseDown, .otherMouseDown].map { CGEventSource.counterForEventType(.combinedSessionState, eventType: $0) }
    }
    private static func signature(_ c: NSCursor) -> String { "\(c.image.size)\(c.hotSpot)" }

    private func sample() -> MouseSample {
        var m = MouseSample(); m.p = NSEvent.mouseLocation
        let b = NSEvent.pressedMouseButtons; m.left = b & 1 != 0; m.right = b & 2 != 0; m.other = b & 4 != 0
        let c = readCounts()
        m.leftClicks = Int(c[0] &- counts[0]); m.rightClicks = Int(c[1] &- counts[1]); m.otherClicks = Int(c[2] &- counts[2]); counts = c
        m.scroll = scroll; scroll = 0; m.volume = volumeEvent; volumeEvent = nil
        m.busy = CACurrentMediaTime() < busyUntil; m.small = menuOpen
        let kc = CGEventSource.counterForEventType(.combinedSessionState, eventType: .keyDown)
        m.typed = kc != keys; keys = kc
        return m
    }

    /// Things that only need checking a few times a second.
    private func slowPoll() {
        if let v = SystemVolume.read() { if let o = volume, abs(o - v) > 0.004 { volumeEvent = v }; volume = v }
        let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
        filmOn = model.hideVideo && FullScreen.underPointer(list) && VideoPlayback.active
        menuOpen = list.contains { ($0[kCGWindowLayer as String] as? Int) == 101 }
        // Only the arrow is replaced. Text, hand and resize pointers carry meaning, so show those as they are.
        if model.showDot, let c = NSCursor.currentSystem {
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

    @objc private func frame(_ l: CADisplayLink) {
        let now = l.timestamp, dt = before == 0 ? 1 / 60.0 : min(0.05, now - before); before = now
        tick += 1; slow += dt
        if slow > 0.2 { slow = 0; if script == nil { slowPoll() } }
        var m: MouseSample
        if let s = script { scriptT += dt; guard let x = s(scriptT) else { NSApp.terminate(nil); return }; m = x } else { m = sample() }

        if model.hidePointer, script == nil { if tick % 6 == 0 { SystemPointer.hide() } } else { SystemPointer.show() }
        let want = step(dt, m)
        if l.preferredFrameRateRange.preferred != want { l.preferredFrameRateRange = CAFrameRateRange(minimum: min(15, want), maximum: want == 60 ? 120 : want, preferred: want) }
    }

    /// Moves everything on by one frame and returns the frame rate it needs now. The test calls it with its own mouse.
    @discardableResult
    func step(_ dt: Double, _ m: MouseSample, draw: ((Animator, Style) -> Void)? = nil) -> Float {
        let k = CGFloat(model.size) / 100
        follower.size = k; follower.allowSleep = model.naps; follower.toy = model.toy
        let wasP = follower.pos
        follower.step(dt, m)
        // A full-screen film and a resting mouse: lie down when the player's controls go, sleep a little, then vanish in stars.
        let watching = filmOn && model.hideVideo && follower.idle > 3
        let was = cinema; cinema = watching ? cinema + dt : 0
        follower.bedtime = watching
        let v = CGFloat(max(0, min(1, (cinema - dozeFor) / vanishFor))), leaving = v * v * (3 - 2 * v)
        if watching, yarn.present { yarn.remove() }
        if was <= dozeFor, cinema > dozeFor { sparkles.burst(at: CGPoint(x: follower.pos.x, y: follower.pos.y + 28 * k), scale: k) }
        if cinema == 0, was > 0 { sparkles.hide() }
        if script == nil, draw == nil, !watching, let c = follower.cue { model.sound(c) }

        // Step aside while typing, like the normal pointer does.
        if m.typed, model.hideTyping, script == nil, follower.idle > 0.3 { typingHidden = true }
        if follower.idle < 0.05 || follower.calm > 30 && follower.anim.act == .play { typingHidden = false }      // the typing is long over: come back and play
        if watching { typingHidden = false }         // the key that started the film must not hide the bedtime
        let away = typingHidden
        fade += ((away ? 0 : 1) - fade) * CGFloat(1 - exp(-10 * dt))
        if v >= 1 { fade = 0 }                        // so that it fades back in when the mouse moves
        win.alphaValue = fade * CGFloat(model.opacity) * (1 - leaving)

        let r = follower.shrink * (1 - 0.6 * leaving), q = k * r, lift = 34 * k * leaving
        let sz = CGSize(width: CGFloat(canvasW) * k, height: CGFloat(canvasH) * k)
        let o = CGPoint(x: follower.pos.x - CGFloat(originU.x) * k, y: follower.pos.y - CGFloat(originU.y) * k)
        let vanished = v >= 1                         // nothing to see, so nothing to move or draw
        if !vanished {
            if q < k * 0.995 {     // smaller over menus: shrink the whole canvas around the feet
                win.setFrame(CGRect(x: follower.pos.x - CGFloat(originU.x) * q, y: follower.pos.y + lift - CGFloat(originU.y) * q, width: sz.width * r, height: sz.height * r), display: false)
            } else if win.frame.size != sz { win.setFrame(CGRect(origin: o, size: sz), display: false) }
            else if o != win.frame.origin { win.setFrameOrigin(o) }
            if let draw { draw(follower.anim, model.current) } else { cat.render(follower.anim, model.current) }
        }
        power.step(dt, model.current, follower, k: q, alpha: win.alphaValue)

        let showDot = model.showDot && model.hidePointer && !away && !watching
        dotWin.alphaValue = showDot ? 1 : 0
        dotWin.setFrameOrigin(CGPoint(x: m.p.x - 48, y: m.p.y - 48))
        yarn.step(dt, pointer: m.p, held: m.left, catDrag: false)

        // Napping costs next to nothing: drop the frame rate when little is happening.
        let quiet = follower.idle > 1.5 && hypot(follower.pos.x - wasP.x, follower.pos.y - wasP.y) < 0.05 && !yarn.moving && !power.showing && follower.anim.act != .play && !(v > 0 && v < 1)
        if vanished, !yarn.moving, !power.showing { return 15 }
        return follower.anim.act == .sleep && follower.idle > 45 ? 15 : (quiet ? 30 : 60)
    }

    var windowNumber: Int { win.windowNumber }
    var opacityNow: (cat: CGFloat, dot: CGFloat) { (win.alphaValue, dotWin.alphaValue) }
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

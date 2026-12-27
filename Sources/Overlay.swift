import AppKit
import CoreAudio
import QuartzCore

/// Replaces the system hardware arrow cursor with a dot or blank image (zero lag, native display refresh rate),
/// and restores the backed-up system arrow on stop/exit.
enum SystemPointer {
    enum Mode: Equatable { case arrow, dot, hidden }

    private typealias ConnFn = @convention(c) () -> Int32
    private typealias SetPropFn = @convention(c) (Int32, Int32, CFString, CFTypeRef) -> Int32
    private typealias CopyImagesFn = @convention(c) (
        Int32, UnsafePointer<CChar>,
        UnsafeMutablePointer<CGSize>, UnsafeMutablePointer<CGPoint>,
        UnsafeMutablePointer<UInt>, UnsafeMutablePointer<CGFloat>,
        UnsafeMutablePointer<Unmanaged<CFArray>?>
    ) -> CGError
    private typealias RegisterImagesFn = @convention(c) (
        Int32, UnsafePointer<CChar>,
        Bool, Bool,
        CGSize, CGPoint,
        UInt, CGFloat,
        CFArray,
        UnsafeMutablePointer<Int32>
    ) -> CGError
    private typealias RemoveFn = @convention(c) (Int32, UnsafePointer<CChar>, Bool) -> CGError
    private typealias VisibleFn = @convention(c) () -> UInt32
    private typealias NameForIDFn = @convention(c) (Int32) -> UnsafePointer<CChar>?

    private struct Snapshot {
        let size: CGSize
        let hotSpot: CGPoint
        let frames: UInt
        let duration: CGFloat
        let images: [CGImage]
    }

    private static let handle = dlopen(nil, RTLD_NOW)
    private static let conn: Int32 = {
        guard let sym = dlsym(handle, "CGSMainConnectionID") ?? dlsym(handle, "_CGSDefaultConnection") else { return 0 }
        return unsafeBitCast(sym, to: ConnFn.self)()
    }()
    private static let copyImages: CopyImagesFn? = dlsym(handle, "CGSCopyRegisteredCursorImages").map { unsafeBitCast($0, to: CopyImagesFn.self) }
    private static let registerImages: RegisterImagesFn? = dlsym(handle, "CGSRegisterCursorWithImages").map { unsafeBitCast($0, to: RegisterImagesFn.self) }
    private static let removeCursor: RemoveFn? = dlsym(handle, "CGSRemoveRegisteredCursor").map { unsafeBitCast($0, to: RemoveFn.self) }
    private static let isVisible: VisibleFn? = dlsym(handle, "CGCursorIsVisible").map { unsafeBitCast($0, to: VisibleFn.self) }
    private static let backgroundReady: Bool = {
        guard conn != 0, let sym = dlsym(handle, "CGSSetConnectionProperty") else { return false }
        return unsafeBitCast(sym, to: SetPropFn.self)(conn, conn, "SetsCursorInBackground" as CFString, kCFBooleanTrue) == 0
    }()

    /// Target system arrow keys: Arrow (macOS 14/15) + ArrowS (macOS 26+, where Arrow aliases ArrowS).
    private static let targets: [String] = {
        var keys = ["com.apple.coregraphics.Arrow", "com.apple.coregraphics.ArrowS"]
        if let sym = dlsym(handle, "CGSCursorNameForSystemCursor") {
            let nameFor = unsafeBitCast(sym, to: NameForIDFn.self)
            for id: Int32 in 0..<64 {
                guard let p = nameFor(id) else { continue }
                let s = String(cString: p)
                if s.hasSuffix(".Arrow") || s.hasSuffix(".ArrowS"), !keys.contains(s) { keys.append(s) }
            }
        }
        return keys
    }()

    private static let backupPrefix = "local.catcursor.backup."
    private static let cursorSize = CGSize(width: 16, height: 16)
    private static let cursorHotSpot = CGPoint(x: 8, y: 8)
    private static let dotImages: [CGImage] = [1, 2, 5, 10].compactMap { makeDot(scale: $0) }
    private static let blankImages: [CGImage] = [1, 2].compactMap { makeBlank(scale: $0) }
    private static var currentMode: Mode = .arrow
    private static var fallbackHidden = false

    static var visible: Bool { (isVisible?() ?? 1) != 0 && currentMode != .hidden }
    static var hardwareSupported: Bool { conn != 0 && copyImages != nil && registerImages != nil && !dotImages.isEmpty }

    private static func read(_ name: String) -> Snapshot? {
        guard let copyImages, conn != 0 else { return nil }
        var sz = CGSize.zero, hs = CGPoint.zero, fc: UInt = 0, fd: CGFloat = 0
        var arr: Unmanaged<CFArray>?
        let err = name.withCString { copyImages(conn, $0, &sz, &hs, &fc, &fd, &arr) }
        guard err == .success, let cfArr = arr?.takeRetainedValue() else { return nil }
        let count = CFArrayGetCount(cfArr)
        guard count > 0 else { return nil }
        var imgs: [CGImage] = []
        imgs.reserveCapacity(count)
        for i in 0..<count {
            if let ptr = CFArrayGetValueAtIndex(cfArr, i) {
                imgs.append(Unmanaged<CGImage>.fromOpaque(ptr).takeUnretainedValue())
            }
        }
        return imgs.isEmpty ? nil : Snapshot(size: sz, hotSpot: hs, frames: fc, duration: fd, images: imgs)
    }

    @discardableResult
    private static func write(_ name: String, _ snap: Snapshot, instantly: Bool) -> Bool {
        guard let registerImages, conn != 0 else { return false }
        var seed: Int32 = 0
        return name.withCString {
            registerImages(conn, $0, true, instantly, snap.size, snap.hotSpot, snap.frames, snap.duration, snap.images as CFArray, &seed) == .success
        }
    }

    /// Back up every existing target key in WindowServer before modifying any of them.
    /// Storing the backup in WindowServer ensures it survives crashes or SIGKILL.
    private static func ensureBackup() -> Bool {
        var backedAny = false
        var pending: [(String, Snapshot)] = []
        for key in targets {
            let bkey = backupPrefix + key
            if read(bkey) != nil { backedAny = true; continue }
            if let orig = read(key) { pending.append((bkey, orig)) }
        }
        for (bkey, orig) in pending {
            if write(bkey, orig, instantly: false) { backedAny = true }
        }
        return backedAny
    }

    static func apply(_ mode: Mode, force: Bool = false) {
        guard force || mode != currentMode else { return }
        if mode == .arrow { restore(); return }
        guard hardwareSupported, ensureBackup() else {
            if backgroundReady {
                if !fallbackHidden { if CGDisplayHideCursor(CGMainDisplayID()) == .success { fallbackHidden = true } }
                else if (isVisible?() ?? 1) != 0 { CGDisplayShowCursor(CGMainDisplayID()); CGDisplayHideCursor(CGMainDisplayID()) }
            }
            currentMode = mode
            return
        }
        let snap = Snapshot(size: cursorSize, hotSpot: cursorHotSpot, frames: 1, duration: 0, images: mode == .dot ? dotImages : blankImages)
        var ok = false
        for key in targets where read(backupPrefix + key) != nil {
            if write(key, snap, instantly: true) { ok = true }
        }
        if ok { currentMode = mode }
    }

    /// Re-applies the active custom cursor if macOS reset it (e.g. display wake or accessibility theme change).
    static func refreshIfReset() {
        guard currentMode != .arrow, hardwareSupported else { return }
        for key in targets where read(backupPrefix + key) != nil {
            if let cur = read(key), cur.size != cursorSize {
                apply(currentMode, force: true)
                return
            }
        }
    }

    static func restore() {
        if fallbackHidden { CGDisplayShowCursor(CGMainDisplayID()); fallbackHidden = false }
        if hardwareSupported {
            // Pass 1: write all backed-up cursors back (handles Arrow -> ArrowS aliasing on macOS 26+).
            var restored: [(key: String, bkey: String, size: CGSize)] = []
            for key in targets {
                let bkey = backupPrefix + key
                guard let bk = read(bkey) else { continue }
                if write(key, bk, instantly: true) { restored.append((key, bkey, bk.size)) }
            }
            // Pass 2: verify readback before removing global backups from WindowServer.
            for item in restored {
                if let check = read(item.key), check.size == item.size {
                    _ = item.bkey.withCString { removeCursor?(conn, $0, true) }
                }
            }
        }
        currentMode = .arrow
    }

    private static func makeDot(scale: Int) -> CGImage? {
        let pt = 16, px = pt * scale
        guard let cs = CGColorSpace(name: CGColorSpace.sRGB),
              let ctx = CGContext(data: nil, width: px, height: px, bitsPerComponent: 8, bytesPerRow: px * 4, space: cs, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        let s = CGFloat(scale)
        ctx.scaleBy(x: s, y: s)
        ctx.saveGState()
        ctx.setShadow(offset: .zero, blur: 3.0 * s, color: CGColor(srgbRed: 0, green: 0, blue: 0, alpha: 0.30))
        ctx.setFillColor(CGColor(srgbRed: 0.25, green: 0.25, blue: 0.25, alpha: 0.95))
        ctx.fillEllipse(in: CGRect(x: 3.5, y: 3.5, width: 9, height: 9))
        ctx.restoreGState()
        ctx.setStrokeColor(CGColor(srgbRed: 1, green: 1, blue: 1, alpha: 1))
        ctx.setLineWidth(1.5)
        ctx.strokeEllipse(in: CGRect(x: 4.25, y: 4.25, width: 7.5, height: 7.5))
        return ctx.makeImage()
    }

    private static func makeBlank(scale: Int) -> CGImage? {
        let px = 16 * scale
        guard let cs = CGColorSpace(name: CGColorSpace.sRGB),
              let ctx = CGContext(data: nil, width: px, height: px, bitsPerComponent: 8, bytesPerRow: px * 4, space: cs, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        return ctx.makeImage()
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
    private var link: CADisplayLink?, linkMaxFPS = 0, before: CFTimeInterval = 0, slow: Double = 0, pollTick = 0
    private var counts: [UInt32] = [0, 0, 0], keys: UInt32 = 0, typingHidden = false, fade: CGFloat = 1
    private var scroll: CGFloat = 0, monitors: [Any] = [], volume: Float?, volumeEvent: Float?, busyUntil: CFTimeInterval = 0, menuOpen = false
    private var workspaceObservers: [NSObjectProtocol] = [], appObservers: [NSObjectProtocol] = []
    private let pollQueue = DispatchQueue(label: "local.catcursor.poll", qos: .utility)
    private var polling = false
    let yarn = Yarn(), power = PowerLayer()
    /// Self-test only: replaces the real mouse.
    var script: ((Double) -> MouseSample?)?
    private var scriptT = 0.0
    private(set) var running = false
    var model: Model!

    override init() {
        super.init()
        win.contentView = cat
    }

    func start() {
        guard !running else { return }
        running = true; before = 0; pollTick = 0
        counts = readCounts(); keys = CGEventSource.counterForEventType(.combinedSessionState, eventType: .keyDown)
        volume = SystemVolume.read()
        follower.jump(to: CGPoint(x: NSEvent.mouseLocation.x + 60, y: NSEvent.mouseLocation.y + 30))
        win.orderFrontRegardless()
        if script == nil, model.hidePointer {
            SystemPointer.apply(model.showDot ? .dot : .hidden, force: true)
        }
        let onScroll: (NSEvent) -> Void = { [weak self] e in self?.scroll += e.scrollingDeltaY == 0 ? e.scrollingDeltaX : e.scrollingDeltaY }
        if let g = NSEvent.addGlobalMonitorForEvents(matching: .scrollWheel, handler: onScroll) { monitors.append(g) }
        if let l = NSEvent.addLocalMonitorForEvents(matching: .scrollWheel, handler: { onScroll($0); return $0 }) { monitors.append(l) }
        let nc = NSWorkspace.shared.notificationCenter
        workspaceObservers = [
            nc.addObserver(forName: NSWorkspace.willLaunchApplicationNotification, object: nil, queue: .main) { [weak self] _ in self?.busyUntil = CACurrentMediaTime() + 12 },
            nc.addObserver(forName: NSWorkspace.didLaunchApplicationNotification, object: nil, queue: .main) { [weak self] _ in self?.busyUntil = min(self?.busyUntil ?? 0, CACurrentMediaTime() + 0.8) },
            nc.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { _ in SystemPointer.refreshIfReset() }
        ]
        appObservers = [
            NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
                SystemPointer.refreshIfReset()
                self?.makeLink()
            }
        ]
        makeLink()
    }
    func stop() {
        guard running else { return }
        running = false; link?.invalidate(); link = nil
        monitors.forEach(NSEvent.removeMonitor); monitors = []
        workspaceObservers.forEach(NSWorkspace.shared.notificationCenter.removeObserver); workspaceObservers = []
        appObservers.forEach(NotificationCenter.default.removeObserver); appObservers = []
        win.orderOut(nil); power.hide(); yarn.remove(); SystemPointer.restore()
    }
    private func makeLink() {
        link?.invalidate()
        linkMaxFPS = currentMaxFPS()
        link = win.displayLink(target: self, selector: #selector(frame(_:)))
        link?.add(to: .main, forMode: .common)       // .common keeps the cat alive while menus are open
    }
    private func currentMaxFPS() -> Int {
        max(60, min(120, win.screen?.maximumFramesPerSecond ?? NSScreen.main?.maximumFramesPerSecond ?? 60))
    }

    private func readCounts() -> [UInt32] {
        [.leftMouseDown, .rightMouseDown, .otherMouseDown].map { CGEventSource.counterForEventType(.combinedSessionState, eventType: $0) }
    }

    private func sample() -> MouseSample {
        var m = MouseSample(); m.p = NSEvent.mouseLocation
        let b = NSEvent.pressedMouseButtons; m.left = b & 1 != 0; m.right = b & 2 != 0; m.other = b & 4 != 0
        let c = readCounts()
        m.leftClicks = Int(c[0] &- counts[0]); m.rightClicks = Int(c[1] &- counts[1]); m.otherClicks = Int(c[2] &- counts[2]); counts = c
        m.scroll = scroll; scroll = 0; m.volume = volumeEvent; volumeEvent = nil
        m.busy = CACurrentMediaTime() < busyUntil; m.small = menuOpen
        m.typed = CGEventSource.counterForEventType(.combinedSessionState, eventType: .keyDown) != keys
        return m
    }

    /// Things that only need checking a few times a second, run off the main thread so the animation never stutters.
    private func slowPoll() {
        pollTick += 1
        if pollTick % 10 == 0 { SystemPointer.refreshIfReset() }
        guard !polling else { return }
        polling = true
        let prevVolume = volume
        pollQueue.async { [weak self] in
            let v = SystemVolume.read()
            let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
            let hasMenu = list.contains { ($0[kCGWindowLayer as String] as? Int) == 101 }
            DispatchQueue.main.async {
                guard let self else { return }
                self.polling = false
                guard self.running else { return }
                if let v {
                    if let o = prevVolume, abs(o - v) > 0.004 { self.volumeEvent = v }
                    self.volume = v
                }
                self.menuOpen = hasMenu
            }
        }
    }

    @objc private func frame(_ l: CADisplayLink) {
        let now = l.timestamp, dt = before == 0 ? 1 / 60.0 : min(0.05, now - before); before = now
        slow += dt
        if slow > 0.2 { slow = 0; if script == nil { slowPoll() } }
        var m: MouseSample
        if let s = script { scriptT += dt; guard let x = s(scriptT) else { NSApp.terminate(nil); return }; m = x } else { m = sample() }

        let k = CGFloat(model.size) / 100
        follower.size = k; follower.allowSleep = model.naps; follower.toy = model.toy
        let wasP = follower.pos
        follower.step(dt, m)
        if script == nil, let c = follower.cue { model.sound(c) }

        // Step aside while typing, like the normal pointer does.
        let kc = CGEventSource.counterForEventType(.combinedSessionState, eventType: .keyDown)
        if kc != keys { keys = kc; if model.hideTyping, script == nil, follower.idle > 0.3 { typingHidden = true } }
        if follower.idle < 0.05 || follower.calm > 30 && follower.anim.act == .play { typingHidden = false }      // the typing is long over: come back and play
        fade += ((typingHidden ? 0 : 1) - fade) * CGFloat(1 - exp(-10 * dt))
        win.alphaValue = fade * CGFloat(model.opacity)

        // Hardware cursor replacement: zero lag, native display refresh rate; non-arrow system cursors remain native.
        let pointerMode: SystemPointer.Mode = (script != nil || !model.hidePointer)
            ? .arrow
            : (model.showDot && !typingHidden ? .dot : .hidden)
        SystemPointer.apply(pointerMode)

        let q = k * follower.shrink
        let sz = CGSize(width: CGFloat(canvasW) * k, height: CGFloat(canvasH) * k)
        let o = CGPoint(x: follower.pos.x - CGFloat(originU.x) * k, y: follower.pos.y - CGFloat(originU.y) * k)
        if q < k * 0.995 {     // smaller over menus: shrink the whole canvas around the feet
            let r = follower.shrink
            win.setFrame(CGRect(x: follower.pos.x - CGFloat(originU.x) * q, y: follower.pos.y - CGFloat(originU.y) * q, width: sz.width * r, height: sz.height * r), display: false)
        } else if win.frame.size != sz { win.setFrame(CGRect(origin: o, size: sz), display: false) }
        else if o != win.frame.origin { win.setFrameOrigin(o) }
        cat.render(follower.anim, model.current)
        power.step(dt, model.current, follower, k: q, alpha: win.alphaValue)
        yarn.step(dt, pointer: m.p, held: m.left, catDrag: false)

        // Rebuild display link if the cat moved onto a display with a different refresh rate.
        let screenFPS = currentMaxFPS()
        if screenFPS != linkMaxFPS { makeLink(); return }

        // Napping costs next to nothing: drop the cat's frame rate when little is happening.
        // The dot cursor runs in WindowServer's hardware plane and stays at full native refresh rate regardless.
        let maxFPS = Float(screenFPS)
        let quiet = follower.idle > 1.5 && hypot(follower.pos.x - wasP.x, follower.pos.y - wasP.y) < 0.05 && !yarn.moving && !power.showing && follower.anim.act != .play
        let want: Float = follower.anim.act == .sleep && follower.idle > 45 ? 15 : (quiet ? 30 : maxFPS)
        if l.preferredFrameRateRange.preferred != want {
            l.preferredFrameRateRange = CAFrameRateRange(minimum: min(15, want), maximum: want == maxFPS ? maxFPS : want, preferred: want)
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

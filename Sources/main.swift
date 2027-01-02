import AppKit
import Carbon.HIToolbox
import SwiftUI

final class App: NSObject, NSApplicationDelegate, NSWindowDelegate {
    let model = Model()
    var overlay: Overlay!, item: NSStatusItem!, window: NSWindow?, panel: MenuPanel?
    private var hotKey: EventHotKeyRef?, iconWork: DispatchWorkItem?, signalSources: [DispatchSourceSignal] = []

    func applicationDidFinishLaunching(_ n: Notification) {
        let me = Bundle.main.bundleIdentifier ?? ""
        if !me.isEmpty, NSRunningApplication.runningApplications(withBundleIdentifier: me).count > 1 { NSApp.terminate(nil); return }
        overlay = Overlay(); overlay.model = model
        installSignalHandlers()
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item.button?.target = self; item.button?.action = #selector(openMenu); item.button?.sendAction(on: [.leftMouseDown, .rightMouseDown])
        model.onToggle = { [weak self] on in on ? self?.overlay.start() : self?.overlay.stop() }
        model.onStyle = { [weak self] in self?.refreshIcons() }
        model.onLook = { [weak self] in guard let self else { return }; self.refreshIcons(); self.window?.backgroundColor = NSColor(hex: self.model.look.pageHex); self.overlay.yarn.recolor() }
        model.onLanguage = { [weak self] in self?.buildMainMenu() }
        refreshIcons(); registerHotKey(); buildMainMenu()
        if CommandLine.arguments.contains("--selftest") { SelfTest.run(overlay, model) ; return }
        if let i = CommandLine.arguments.firstIndex(of: "--film") { openStudio(); SelfTest.film(self, CommandLine.arguments[i + 1]); return }
        if model.enabled { overlay.start() }
        let login = NSAppleEventManager.shared().currentAppleEvent?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
        if !login, !CommandLine.arguments.contains("--background") { openStudio() }
        if let i = CommandLine.arguments.firstIndex(of: "--snapstudio"), CommandLine.arguments.count > i + 1 {
            let p = CommandLine.arguments[i + 1]
            DispatchQueue.main.asyncAfter(deadline: .now() + 2.5) { SelfTest.snap(self.window!.windowNumber, p); print("arrow visible:", SystemPointer.visible); NSApp.terminate(nil) }
        }
        if let i = CommandLine.arguments.firstIndex(of: "--menutest"), CommandLine.arguments.count > i + 1 {
            let p = CommandLine.arguments[i + 1], b = item.button!; var ok = true
            func check(_ n: String, _ v: Bool, _ more: Any = "") { ok = ok && v; print(v ? "PASS" : "FAIL", n, more) }
            func after(_ t: Double, _ f: @escaping () -> Void) { DispatchQueue.main.asyncAfter(deadline: .now() + t, execute: f) }
            after(1.2) { b.performClick(nil); after(0.8) {
                let f = self.panel?.frame ?? .zero, s = MenuPanel.screen(f); check("a click opens the menu", self.panel?.isVisible == true && self.panel?.isKeyWindow == true)
                check("it is on the screen, under the menu bar", f.minX >= s.minX - 18 && f.maxX <= s.maxX + 18 && f.minY >= s.minY && f.maxY <= s.maxY + 18, "\(f) in \(s)")
                if let w = self.panel { SelfTest.snap(w.windowNumber, p) }
                b.performClick(nil); check("a second click closes it", self.panel == nil)
                b.performClick(nil); self.panel?.cancelOperation(nil); check("Escape closes it", self.panel == nil); exit(ok ? 0 : 1)
            } }
        }
    }
    func applicationWillTerminate(_ n: Notification) { model.save(); overlay?.stop() }
    func applicationShouldHandleReopen(_ a: NSApplication, hasVisibleWindows f: Bool) -> Bool { openStudio(); return true }

    /// The menu bar and Dock icons follow the chosen style.
    private func refreshIcons() {
        iconWork?.cancel()
        let w = DispatchWorkItem { [weak self] in
            guard let self else { return }
            let s = self.model.current
            if let i = Still.head(s, px: 66) { let g = NSImage(cgImage: i, size: NSSize(width: 22, height: 22)); g.accessibilityDescription = "Cat Cursor"; self.item.button?.image = g }
            if let i = Still.appIcon(s, px: 512) { NSApp.applicationIconImage = NSImage(cgImage: i, size: NSSize(width: 256, height: 256)) }
        }
        iconWork = w; DispatchQueue.main.asyncAfter(deadline: .now() + 0.1, execute: w)
    }

    /// Our own menu, drawn in Play.swift.
    @objc func openMenu() {
        if let p = panel { p.close(); return }
        guard let b = item.button else { return }
        let v = CatMenu(model: model, yarnOut: overlay.yarn.present, throwYarn: { [weak self] in self?.panel?.close(); self?.yarn() }, customize: { [weak self] in self?.panel?.close(); self?.openStudio() }, quit: { NSApp.terminate(nil) })
        let p = MenuPanel(v, under: b) { [weak self] in self?.panel = nil; self?.item.button?.highlight(false) }
        panel = p; p.makeKeyAndOrderFront(nil); DispatchQueue.main.async { p.makeFirstResponder(nil); b.highlight(self.panel != nil) }      // no ring around the first slider until Tab is pressed
    }
    @objc func toggle() { model.enabled.toggle() }
    @objc func yarn() { overlay.yarn.present ? overlay.yarn.remove() : overlay.yarn.toss(from: NSEvent.mouseLocation) }

    @objc func openStudio() {
        if window == nil {
            let w = NSWindow(contentRect: CGRect(x: 0, y: 0, width: 940, height: 730), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
            w.title = "Cat Cursor"; w.titlebarAppearsTransparent = true; w.titleVisibility = .hidden; w.isReleasedWhenClosed = false; w.delegate = self
            w.backgroundColor = NSColor(hex: model.look.pageHex); w.contentView = NSHostingView(rootView: Studio(model: model)); w.center(); window = w
        }
        NSApp.setActivationPolicy(.regular); window?.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true)
    }
    func windowWillClose(_ n: Notification) { model.save(); window?.contentView = nil; window = nil; NSApp.setActivationPolicy(.accessory) }

    private func buildMainMenu() {     // gives text fields copy/paste and the usual shortcuts
        let main = NSMenu(), a = NSMenuItem(), e = NSMenuItem(), w = NSMenuItem(); main.items = [a, e, w]
        let am = NSMenu(); am.addItem(withTitle: L("menu.hide"), action: #selector(NSApplication.hide(_:)), keyEquivalent: "h"); am.addItem(withTitle: L("menu.quit"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"); a.submenu = am
        let em = NSMenu(title: L("menu.edit")); for (t, s, k) in [("menu.undo", "undo:", "z"), ("menu.cut", "cut:", "x"), ("menu.copy", "copy:", "c"), ("menu.paste", "paste:", "v"), ("menu.selectAll", "selectAll:", "a")] { em.addItem(withTitle: L(t), action: Selector(s), keyEquivalent: k) }; e.submenu = em
        let wm = NSMenu(title: L("menu.window")); wm.addItem(withTitle: L("menu.close"), action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w"); wm.addItem(withTitle: L("menu.minimize"), action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m"); w.submenu = wm
        NSApp.mainMenu = main
    }
    private func registerHotKey() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, _, p in Unmanaged<App>.fromOpaque(p!).takeUnretainedValue().toggle(); return noErr }, 1, &spec, Unmanaged.passUnretained(self).toOpaque(), nil)
        RegisterEventHotKey(UInt32(kVK_ANSI_C), UInt32(controlKey | optionKey | cmdKey), EventHotKeyID(signature: 0x43415443, id: 1), GetApplicationEventTarget(), 0, &hotKey)
    }
    private func installSignalHandlers() {
        for sig in [SIGTERM, SIGINT] {
            signal(sig, SIG_IGN)
            let src = DispatchSource.makeSignalSource(signal: sig, queue: .main)
            src.setEventHandler { [weak self] in
                self?.model.save()
                self?.overlay?.stop()
                exit(0)
            }
            src.resume()
            signalSources.append(src)
        }
    }
}

let args = CommandLine.arguments
if args.contains("--restore-cursor") { SystemPointer.restore(); exit(0) }
if let i = args.firstIndex(of: "--sheet"), args.count > i + 1 { Still.sheet(args[i + 1]); exit(0) }
if let i = args.firstIndex(of: "--heroes"), args.count > i + 1 { Still.heroes(args[i + 1]); exit(0) }
if let i = args.firstIndex(of: "--toys"), args.count > i + 1 { Still.toys(args[i + 1]); exit(0) }
if let i = args.firstIndex(of: "--icon"), args.count > i + 2 { if let g = Still.appIcon(Style.builtins[0], px: Int(args[i + 1])!) { Still.png(g, args[i + 2]) }; exit(0) }
if let i = args.firstIndex(of: "--badges"), args.count > i + 1 { for s in Style.builtins { if let g = Still.badge(s, px: 144) { Still.png(g, "\(args[i + 1])/badge-\(s.id).png") }; for k in Look.allCases { if let g = Still.appIcon(s, px: 256, look: k) { Still.png(g, "\(args[i + 1])/icon-\(k.rawValue)-\(s.id).png") } }; if let g = Still.image(s, heading: -2.2, scale: 3) { Still.png(g, "\(args[i + 1])/\(s.id).png") } }; exit(0) }
if args.contains("--logictest") { exit(SelfTest.logic() ? 0 : 1) }
let app = NSApplication.shared, delegate = App()
app.delegate = delegate
if let i = args.firstIndex(of: "--langsheet"), args.count > i + 1 { SelfTest.langSheet(args[i + 1]); exit(0) }
app.setActivationPolicy(.accessory)
app.run()

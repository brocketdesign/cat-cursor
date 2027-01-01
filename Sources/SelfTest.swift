import AppKit
import QuartzCore
import SwiftUI
import simd

/// Tests that use a scripted mouse, so the real pointer is never moved.
enum SelfTest {
    /// Runs the follower without any window and checks each reaction.
    static func logic() -> Bool {
        var ok = true
        func check(_ n: String, _ b: Bool, _ note: String = "") { print(b ? "PASS" : "FAIL", n, note); ok = ok && b }
        func run(_ secs: Double, _ f: Follower, _ g: (Double, Int) -> MouseSample) -> Set<Act> { var s = Set<Act>(); for i in 0..<Int(secs * 60) { f.step(1 / 60, g(Double(i) / 60, i)); s.insert(f.anim.act) }; return s }
        func at(_ x: CGFloat, _ y: CGFloat) -> MouseSample { var m = MouseSample(); m.p = CGPoint(x: x, y: y); return m }
        func fresh() -> Follower { let f = Follower(); f.size = 0.72; f.jump(to: CGPoint(x: 500, y: 500)); _ = run(1.5, f) { _, _ in at(500, 500) }; return f }

        var f = fresh(); check("settles to idle", f.anim.act == .idle, f.anim.act.rawValue)
        let paw = projectGround(cos(f.anim.heading) * 33, sin(f.anim.heading) * 33)
        check("paws rest on the pointer", hypot(f.pos.x + CGFloat(paw.x) * 0.72 - 500, f.pos.y + CGFloat(paw.y) * 0.72 - 501) < 2)
        for (n, x, y) in [("right", 900.0, 500.0), ("left", 100, 500), ("up", 500, 900), ("down", 500, 100)] {
            f = fresh(); let s = run(0.6, f) { _, _ in at(x, y) }
            check("runs \(n)", s.contains(.run)); check("catches up \(n)", hypot(f.pos.x - x, f.pos.y - y) < 45, "gap \(Int(f.gap))")
        }
        for (n, a) in [("right", Float(0)), ("left", .pi), ("up", .pi / 2), ("down", -.pi / 2)] { for v in [60.0, 150, 400] {
            f = fresh(); _ = run(1, f) { t, _ in at(500 + CGFloat(cos(a)) * v * t, 500 + CGFloat(sin(a)) * v * t) }
            check("faces \(n) when going \(n) at \(Int(v))", abs(wrapAngle(f.anim.heading - a)) < 0.3, "\(f.anim.heading)")
        } }
        f = fresh(); var worst: Float = 0; _ = run(20, f) { t, i in   // frantic use: the springs must never fly apart
            var m = at(500 + 380 * CGFloat(sin(t * 3.1) * cos(t * 1.7)), 500 + 300 * CGFloat(sin(t * 2.3))); m.leftClicks = i % 47 == 0 ? 1 : 0; m.scroll = i % 200 < 30 ? 6 : 0
            let p = f.anim.pose; worst = max(worst, simd_length(p.head), simd_length(p.hip), simd_length(p.chest), simd_length(p.fl)); if worst.isNaN { worst = 999 }; return m }
        check("body holds together", worst < 95, "\(worst)")
        f = fresh(); for _ in 0..<40 { var m = at(900, 500); m.leftClicks = 1; f.step(0.5, m) }
        check("survives a slow computer", simd_length(f.anim.pose.head) < 95)
        f = fresh(); check("slow move walks", run(1, f) { t, _ in at(500 + 90 * t, 500) }.contains(.walk))
        f = fresh(); check("left click", run(0.1, f) { _, i in var m = at(500, 500); m.leftClicks = i == 2 ? 1 : 0; return m }.contains(.leftPaw))
        f = fresh(); check("right click", run(0.1, f) { _, i in var m = at(500, 500); m.rightClicks = i == 2 ? 1 : 0; return m }.contains(.rightPaw))
        f = fresh(); check("middle click", run(0.1, f) { _, i in var m = at(500, 500); m.otherClicks = i == 2 ? 1 : 0; return m }.contains(.bothPaws))
        f = fresh(); check("drag", run(0.5, f) { t, i in var m = at(500 + 100 * t, 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m }.contains(.drag))
        _ = run(1, f) { _, _ in at(550, 500) }; check("drag ends", f.anim.act == .idle, f.anim.act.rawValue)
        f = fresh(); check("scroll rolls", run(0.4, f) { _, _ in var m = at(500, 500); m.scroll = 4; return m }.contains(.roll))
        _ = run(1, f) { _, _ in at(500, 500) }; check("roll ends", f.anim.act == .idle, f.anim.act.rawValue)
        f = fresh(); check("volume talks", run(0.1, f) { _, i in var m = at(500, 500); m.volume = i == 1 ? 0.5 : nil; return m }.contains(.meow))
        f = fresh(); check("busy waits", run(0.2, f) { _, _ in var m = at(500, 500); m.busy = true; return m }.contains(.loading))
        f = fresh(); var s = run(1.6, f) { t, _ in at(500 + 35 * CGFloat(sin(t * 2 * .pi * 3)), 500) }; check("gentle shake purrs", s.contains(.purr) && !s.contains(.fall))
        f = fresh(); s = run(1.6, f) { t, _ in at(500 + 150 * CGFloat(sin(t * 2 * .pi * 4)), 500) }; check("hard shake falls", s.contains(.fall) && !s.contains(.purr))
        for (n, wide, fast, a) in [("spinning", 150.0, 4.0, Act.fall), ("purring", 35.0, 3.0, Act.purr)] {
            f = fresh()
            for i in 0..<200 where f.anim.act != a { f.step(1 / 60.0, at(500 + CGFloat(wide * sin(Double(i) / 60 * 2 * .pi * fast)), 500)) }
            var stalls = 0, busy = 0, far: CGFloat = 0
            for i in 0..<100 {
                let q = Double(i) / 60 * 2.2, p = f.pos
                f.step(1 / 60.0, at(500 + CGFloat(400 * sin(q)), 900 - CGFloat(400 * cos(q))))
                if f.anim.act == a { busy += 1 }
                if i > 30 { far = max(far, f.gap); if hypot(f.pos.x - p.x, f.pos.y - p.y) < 2 { stalls += 1 } }
            }
            check("glides along while \(n)", stalls == 0 && busy == 100 && far < 260)
        }
        f = fresh(); s = run(60, f) { _, _ in at(500, 500) }; check("sits, then sleeps", s.contains(.sit) && f.anim.act == .sleep)
        check("wakes", run(0.3, f) { _, _ in at(530, 500) }.contains(.wake))
        f = fresh(); f.allowSleep = false; check("no nap when off", !run(60, f) { _, _ in at(500, 500) }.contains(.sleep))
        func left(_ toy: Plaything) -> Follower { let f = fresh(); f.toy = toy; return f }
        f = left(.yarn); check("does not play too soon", !run(8, f) { _, _ in at(500, 500) }.contains(.play)); s = run(40, f) { _, _ in at(500, 500) }
        check("plays when left alone, with breaks", s.contains(.play) && s.contains(.sit) && !s.contains(.sleep)); _ = run(40, f) { _, _ in at(500, 500) }; check("sleeps after playing", f.anim.act == .sleep)
        f = left(.fish); check("plays nothing while you type", !run(60, f) { _, i in var m = at(500, 500); m.typed = i % 60 == 0; return m }.contains(.play))
        for toy in Plaything.real {
            f = left(toy); _ = run(18, f) { _, _ in at(500, 500) }; check("plays with \(toy.rawValue)", f.anim.act == .play && f.anim.toy == toy && f.anim.toyShow > 0.95)
            var jump: Float = 0, body: Float = 0, was = toy.spot(0).p; for i in 1..<3000 { let p = toy.spot(Float(i) / 120).p; jump = max(jump, simd_length(p - was)); was = p }
            let a = Animator(); a.toys = toy; a.play(.play); for _ in 0..<1500 { a.step(1 / 60); body = max(body, simd_length(a.pose.head), simd_length(a.pose.fl), simd_length(a.pose.hl)) }
            check("\(toy.rawValue) moves smoothly", jump < 5 && body < 95, "\(jump) \(body)")
            _ = run(0.1, f) { _, _ in at(560, 500) }; check("drops the \(toy.rawValue) when the mouse moves", f.anim.act != .play); _ = run(0.4, f) { _, _ in at(560, 500) }; check("and it is gone", f.anim.toyShow < 0.02)
        }
        f = left(.fish); f.anim.kin = Rodent(); _ = run(18, f) { _, _ in at(500, 500) }; check("a rodent runs in its wheel", f.anim.act == .play && f.anim.toy == .wheel)
        do { let a = Animator(); a.kin = Rodent(); var seen: [Plaything] = [], body: Float = 0, full: Float = 0
            for _ in 0..<4 { a.play(.play, restart: true); seen.append(a.toy); if a.toy == .walnut { for _ in 0..<1500 { a.step(1 / 60); body = max(body, simd_length(a.pose.head), simd_length(a.pose.fl), simd_length(a.pose.hl)); full = max(full, min(a.pose.cheekL, a.pose.cheekR)) } } }
            let r = Animator(); r.kin = Rodent(length: 1, snout: 1, tail: 1); r.play(.play); r.play(.play, restart: true); var bulge: Float = 0, far: Float = 0; for _ in 0..<1500 { r.step(1 / 60); bulge = max(bulge, r.pose.cheekL, r.pose.cheekR); far = max(far, simd_length(r.pose.head), simd_length(r.pose.fl)) }
            check("a rat eats its walnut and keeps nothing", r.toy == .walnut && bulge < 0.01 && far < 95 && Plaything.walnut(9.3, pouches: false).size < 0.5 && Plaything.walnut(10, pouches: false).u == nil, "\(bulge) \(far)")
            check("wheel and walnut take turns", seen == [.wheel, .walnut, .wheel, .walnut]); check("walnuts end up in both cheeks", full > 0.9 && full < 1.4 && body < 95, "\(full) \(body)")
            a.play(.idle); for _ in 0..<40 { a.step(1 / 60) }; check("cheeks empty when it stops", abs(a.pose.cheekL) + abs(a.pose.cheekR) < 0.1) }
        f.anim.kin = nil; _ = run(0.1, f) { _, _ in at(500, 500) }; check("a cat gets its own toy back", f.anim.toy == .fish)
        do { let every = Animator.flipEvery; defer { Animator.flipEvery = every }; Animator.flipEvery = 1
            let a = Animator(); a.kin = Rodent(length: 1, snout: 1, tail: 1); a.play(.play); var top = false, jump: Float = 0, was = a.pose.rollY, turn: Float = 0, body: Float = 0, dizzy = false
            for _ in 0..<720 { a.step(1 / 60); let d = wrapAngle(a.pose.rollY - was); was = a.pose.rollY; jump = max(jump, abs(d)); turn += d; top = top || cos(a.pose.rollY) < -0.9; dizzy = dizzy || a.eyes == .dizzy; body = max(body, simd_length(a.pose.head)) }
            check("the wheel takes it over the top once", top && dizzy && abs(turn - 2 * .pi) < 0.4 && jump < 0.2 && body < 95, "\(turn) \(jump) \(body)")
            var spokes: Float = 0, at = Plaything.wheel(0, flip: true).turn; for i in 1..<2400 { let x = Plaything.wheel(Float(i) / 120, flip: true).turn; spokes = max(spokes, abs(wrapAngle(x - at))); at = x }; check("the wheel never jumps", spokes < 0.1, "\(spokes)")
            Animator.flipEvery = 10; var n = 0; for _ in 0..<2000 { a.play(.play, restart: true); if a.flips { n += 1 } }; check("over the top is rare", n > 50 && n < 160, "\(n)") }
        f = left(.none); f.anim.kin = Rodent(); s = run(41.5, f) { _, _ in at(500, 500) }; check("a rodent makes its bed first", f.anim.act == .sleep && f.anim.nap < 0 && f.anim.eyes == .open && f.anim.bedShow > 0.9)
        _ = run(4, f) { _, _ in at(500, 500) }; check("then it sleeps in it", f.anim.nap > 0.8 && f.anim.eyes == .closed); check("a rodent wakes", run(0.3, f) { _, _ in at(530, 500) }.contains(.wake)); _ = run(1, f) { _, _ in at(530, 500) }; check("the bed is gone", f.anim.bedShow < 0.02)
        do { var jump: Float = 0, body: Float = 0, was = Plaything.wheel(0).turn; for i in 1..<3600 { let x = Plaything.wheel(Float(i) / 120).turn; jump = max(jump, abs(x - was)); was = x }
            let a = Animator(); a.kin = Rodent(length: 1, snout: 1, tail: 1); a.play(.play); for _ in 0..<1500 { a.step(1 / 60); body = max(body, simd_length(a.pose.head), simd_length(a.pose.fl), simd_length(a.pose.hl)) }
            check("wheel moves smoothly", jump < 0.1 && body < 95, "\(jump) \(body)") }
        f = left(.none); check("no toy, no play", !run(39, f) { _, _ in at(500, 500) }.contains(.play)); f = left(.any); _ = run(18, f) { _, _ in at(500, 500) }; check("surprise picks a real toy", Plaything.real.contains(f.anim.toy) && f.anim.act == .play)
        func cues(_ secs: Double, _ g: (Double, Int) -> MouseSample) -> [Act] { let f = fresh(); var l: [Act] = []; for i in 0..<Int(secs * 60) { f.step(1 / 60, g(Double(i) / 60, i)); if let c = f.cue { l.append(c) } }; return l }
        check("one sound per click", cues(1) { _, i in var m = at(500, 500); m.leftClicks = i == 2 ? 1 : 0; return m } == [.leftPaw])
        check("one sound per scroll", cues(1) { _, _ in var m = at(500, 500); m.scroll = 4; return m } == [.roll])
        check("one sound per volume change", cues(1) { _, i in var m = at(500, 500); m.volume = i == 1 ? 0.5 : nil; return m } == [.meow])
        check("hard shake sounds once", cues(1.6) { t, _ in at(500 + 150 * CGFloat(sin(t * 2 * .pi * 4)), 500) } == [.fall])
        check("moving and resting are silent", cues(60) { t, _ in at(500 + min(400, 300 * t), 500) }.isEmpty)
        let broken = Sounds.shared.broken(); check("every sound file plays", broken.isEmpty, broken.joined(separator: " "))
        for _ in 0..<200 { let r = Style.random(); if (try? JSONDecoder().decode(Style.self, from: JSONEncoder().encode(r))) != r { check("style round trip", false) } }
        f = fresh(); _ = run(0.6, f) { _, _ in at(900, 500) }; _ = run(1.5, f) { _, _ in at(900, 500) }
        check("turns back to face you", abs(wrapAngle(f.anim.heading + 0.8)) < 0.1, "\(f.anim.heading)")
        if ProcessInfo.processInfo.environment["CATCURSOR_DIR"] != nil {
            let q = Model(), was = (q.sounds, q.soundVolume); q.sounds = false; q.soundVolume = 0.3
            check("sound settings are remembered", { let r = Model(); return !r.sounds && r.soundVolume == 0.3 }()); (q.sounds, q.soundVolume) = was
            let a = Model(); a.selected = "marmalade"; a.edit { $0.fur = "3366FF" }; a.edit { $0.name = "Blue" }
            check("editing a built-in makes one copy", a.custom.count == 1 && a.current.name == "Blue" && Style.builtins[1].fur == "F08C2E")
            a.save(); let b = Model(); check("custom style survives a restart", b.custom == a.custom && b.current == a.current)
            b.remove(b.current); check("delete falls back to Midnight", b.custom.isEmpty && b.current.id == "midnight")
        }
        if let en = Lang.english {     // only inside the finished app, where the language files are
            let ids = Lang.all.filter { $0.file == nil }.map(\.id); check("ships five languages", Set(ids).isSuperset(of: ["en", "zh-Hans", "fr", "ja", "es"]), "\(ids)")
            for l in Lang.all where l.file == nil && l.id != "en" { let gone = en.texts.keys.filter { Language.base($0) == $0 && l.texts[$0] == nil }; check("\(l.name) is complete", gone.isEmpty, gone.joined(separator: " ")) }
            var missing: [String] = []; func need(_ k: String) { if en.texts[k] == nil { missing.append(k) } }
            Act.allCases.forEach { need("move.\($0.rawValue)") }; (Plaything.choices(rodent: false) + Plaything.choices(rodent: true)).forEach { need("toy.\($0.rawValue)") }; Animal.allCases.forEach { need("animal.\($0.rawValue)") }; Pattern.allCases.forEach { need("pattern.\($0)") }; Accessory.allCases.forEach { need("wear.\($0.rawValue)") }; Power.allCases.forEach { need("power.\($0.rawValue)") }; Style.builtins.forEach { need("style.\($0.id)") }
            check("every move and style has a text", missing.isEmpty, missing.joined(separator: " "))
            Lang.use("en"); check("English stays as it was", Style.builtins.allSatisfy { $0.title == $0.name && $0.says == $0.word } && Animal.cat.label == "Cat" && L("menu.off") == "Turn Off" && L("cursor.login") == "Open when I log in")
            func finds(_ w: [String]) -> String? { Lang.match(w)?.id }
            check("follows the computer", finds(["fr-CA"]) == "fr" && finds(["zh-CN"]) == "zh-Hans" && finds(["zh-Hans-SG"]) == "zh-Hans" && finds(["es_MX"]) == "es" && finds(["ja"]) == "ja" && finds(["xx", "ja-JP"]) == "ja" && finds(["en-GB", "fr"]) == "en")
            check("Traditional Chinese readers don't get Simplified", finds(["zh-Hant-TW"]) == nil && finds(["zh-HK"]) == nil)
            Lang.use("fr"); var mine = Style.builtins[8]; let shown = mine.title; mine.id = "X"; mine.name = "Bear"; mine.word = "Hello"
            check("built-in styles are translated, own names and words are not", shown == "Ours" && mine.title == "Bear" && mine.says == "Hello" && Style.builtins[8].says == "GROAR !")
            check("a copy of a copy keeps its name", Model.copyName("Ours") == "Ours à moi" && Model.copyName("Ours à moi") == "Ours à moi")
            check("fills in words", L("delete.ask", ["name": "{name} $1"]) == "Supprimer « {name} $1 » ?")
            func read(_ s: String) -> Language? { try? Language(Data(s.utf8), id: "t", english: en.texts) }
            let bits = read(#"{"language":"Test","code":"xx","texts":{"tab.style":"Look","delete.ask":"Gone?","nonsense":"x","tab.cursor":5,"edit.nose":" ","menu.off.mac":"Uit"}}"#)
            check("keeps only the good lines of a file", bits?.texts == ["tab.style": "Look", "menu.off.mac": "Uit"], "\(bits?.texts ?? [:])")
            check("refuses broken files", read("{") == nil && read("[]") == nil && read(#"{"texts":{"tab.style":"x"}}"#) == nil && read(#"{"language":"A","texts":{}}"#) == nil)
            check("the file to translate opens again", read(Lang.template())?.texts.count == en.texts.count && Lang.template().contains("My language"))
            if ProcessInfo.processInfo.environment["CATCURSOR_DIR"] != nil {
                let u = Store.folder.appendingPathComponent("in.json"); try? #"{"language":"Nederlands","code":"nl","author":"../../An na","texts":{"tab.style":"Stijl"}}"#.write(to: u, atomically: true, encoding: .utf8)
                let l = try? Lang.add(u), m = Model(); m.language = l?.id ?? ""
                check("somebody's own language works", L("tab.style") == "Stijl" && L("tab.cursor") == "Cursor" && finds(["nl-BE"]) == l?.id, l?.id ?? "")
                check("its file stays in its folder", l?.file?.deletingLastPathComponent().resolvingSymlinksInPath().path == Lang.folder.resolvingSymlinksInPath().path)
                check("the language is remembered", { _ = Model(); return Lang.now?.id == l?.id }()); let had = Lang.all.count; _ = try? Lang.add(u); check("adding it again replaces it", Lang.all.count == had)
                try? FileManager.default.removeItem(at: Lang.folder); m.language = ""
                check("yarn is the first design", m.look == .yarn); m.look = .parts; check("the chosen design is remembered", Model().look == .parts); m.look = .yarn
                var gone = 0; let bar = NSStatusBar.system.statusItem(withLength: 24); var p: MenuPanel? = bar.button.map { MenuPanel(CatMenu(model: m, yarnOut: false, throwYarn: {}, customize: {}, quit: {}), under: $0) { gone += 1 } }
                let z = p?.frame.size ?? .zero; check("the menu has a size and can take keys", z.width == 336 && z.height > 400 && z.height < 620 && p?.canBecomeKey == true, "\(z)")
                p?.close(); p?.close(); check("the menu closes once", gone == 1, "\(gone)"); p = nil; NSStatusBar.system.removeStatusItem(bar)
            }
            Lang.use("en")
        }
        // Heroes
        check("six heroes", Style.builtins.filter { $0.power != .none }.count == 6)
        let old = #"{"pattern":1,"name":"Old","accent":"E5B437","accessory":"collar","fluff":1,"outline":"FAFAF7","ears":1,"word":"MEOW!","head":1,"emoji":"🐸","pupil":"15181C","eye":"F2D24B","accessoryColor":"D8392F","animal":"cat","eyeSize":1,"outlineWidth":1,"fur2":"59626F","pupilSize":0.8,"inner":"C8A3A6","nose":true,"chub":1,"tail":1,"id":"OLD","fur":"8E97A3"}"#
        check("styles saved before heroes still open", (try? JSONDecoder().decode(Style.self, from: Data(old.utf8)))?.power == Power.none)
        for s in Style.builtins {
            let p = Powers(), hero = s.power != .none; f = fresh(); var most = 0, slow = 0.0
            func go(_ secs: Double, _ g: (Double, Int) -> MouseSample) { for i in 0..<Int(secs * 60) { f.step(1 / 60, g(Double(i) / 60, i)); let t = CACurrentMediaTime(); p.step(1 / 60, s.power, style: s, feet: f.pos, k: 0.72, act: f.anim.act, cue: f.cue, paw: f.pos); most = max(most, p.sparks(s, k: 0.72).count); slow = max(slow, CACurrentMediaTime() - t) } }
            go(3) { t, _ in at(500 + 700 * sin(t * 4), 500 + 300 * cos(t * 5)) }; let trail = most
            most = 0; go(3) { _, _ in at(500, 500) }; most = 0; go(0.4) { _, i in var m = at(500, 500); m.leftClicks = i == 2 ? 1 : 0; return m }
            check("\(s.name): trail and tap", hero ? trail > 15 && most > 3 : trail == 0 && most == 0, "trail \(trail), tap \(most), slowest \(String(format: "%.2f", slow * 1000)) ms")
            go(45) { _, _ in at(500, 500) }; check("\(s.name): nothing left while asleep", p.empty)
            _ = trail
        }
        return ok
    }

    /// Plays every reaction on screen with a scripted pointer, saving pictures of the overlay window only.
    static func run(_ o: Overlay, _ m: Model) {
        let s = NSScreen.main!.frame, c = CGPoint(x: s.midX, y: s.midY)
        o.script = { t in
            var x = MouseSample(); x.p = c
            switch t {
            case ..<1.5: x.p = CGPoint(x: c.x + 300 * cos(t * 3), y: c.y + 160 * sin(t * 3))
            case ..<3: x.leftClicks = 0; if abs(t - 2.2) < 0.009 { x.leftClicks = 1 }
            case ..<4: x.scroll = 5
            case ..<5.5: if abs(t - 4.4) < 0.009 { x.volume = 0.8 }
            case ..<7: x.p = CGPoint(x: c.x + 160 * sin(t * 25), y: c.y)
            case ..<(CommandLine.arguments.contains("--long") ? 25 : 10): break       // "--long" also waits for the toy
            default: return nil
            }
            return x
        }
        o.start()
        guard let i = CommandLine.arguments.firstIndex(of: "--selftest"), CommandLine.arguments.count > i + 1 else { return }
        let dir = CommandLine.arguments[i + 1]; var n = 0
        Timer.scheduledTimer(withTimeInterval: 0.31, repeats: true) { _ in n += 1; snap(o.windowNumber, "\(dir)/f\(n).png"); if o.power.showing { snap(o.power.windowNumber, "\(dir)/p\(n).png") } }
    }

    /// Films the real window for the promo while styles are picked in it: 30 pictures a second, 8 seconds.
    static func film(_ a: App, _ dir: String) {
        a.model.selected = "midnight"; a.model.sounds = false
        var todo: [(Double, () -> Void)] = [(1.55, { a.model.selected = "voltpaw" }), (2.4, { Stage.shown?.play(.run) }), (4.4, { a.model.selected = "emberfox" }), (4.95, { a.model.selected = "frostbun" }), (5.5, { a.model.selected = "bouldor" }), (6.05, { a.model.selected = "duskclaw" }), (6.6, { a.model.selected = "novahound" })]
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) {
            typealias Fn = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
            let f = unsafeBitCast(dlsym(dlopen(nil, RTLD_NOW), "CGWindowListCreateImage"), to: Fn.self), id = UInt32(a.window!.windowNumber), t0 = CACurrentMediaTime(); var shots: [CGImage] = []
            Timer.scheduledTimer(withTimeInterval: 1 / 120, repeats: true) { tm in
                let t = CACurrentMediaTime() - t0
                while let n = todo.first, t >= n.0 { n.1(); todo.removeFirst() }
                while Double(shots.count) / 30 <= t, shots.count < 240 { if let i = f(.null, CGWindowListOption.optionIncludingWindow.rawValue, id, CGWindowImageOption.boundsIgnoreFraming.rawValue)?.takeRetainedValue() { shots.append(i) } else { break } }
                if shots.count >= 240 { tm.invalidate(); a.window?.orderOut(nil); DispatchQueue.concurrentPerform(iterations: shots.count) { n in autoreleasepool { try? NSBitmapImageRep(cgImage: shots[n]).representation(using: .png, properties: [.compressionFactor: 0.2])?.write(to: URL(fileURLWithPath: String(format: "%@/ui%03d.png", dir, n))) } }; NSApp.terminate(nil) }
            }
        }
    }

    /// Pictures of the settings, the language picker and the menu in every language, drawn without showing a window. "--quick" does English only.
    static func langSheet(_ dir: String) {
        let m = Model(), was = (m.language, m.selected, m.look), quick = CommandLine.arguments.contains("--quick")
        func shot<V: View>(_ v: V, _ name: String, _ size: CGSize? = nil, then: () -> Void = {}) {
            let h = NSHostingView(rootView: v), z = size ?? h.fittingSize, w = NSWindow(contentRect: CGRect(origin: .zero, size: z), styleMask: size == nil ? [.borderless] : [.titled, .fullSizeContentView], backing: .buffered, defer: false)
            w.isReleasedWhenClosed = false; w.contentView = h; h.layoutSubtreeIfNeeded(); RunLoop.main.run(until: Date() + 0.12); then(); RunLoop.main.run(until: Date() + 0.3)
            if let r = h.bitmapImageRepForCachingDisplay(in: h.bounds) { h.cacheDisplay(in: h.bounds, to: r); try? r.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(dir)/\(name).png")) }
            w.contentView = nil
        }
        for l in Lang.all where !quick || l.id == "en" {
            for k in Look.allCases { for tab in 0..<6 where l.id == "en" || (k == .yarn) == (tab % 2 == 0) || tab == 5 {
                m.look = k; m.selected = ["bear", "fox", "marmalade", "voltpaw", "midnight", "smoke"][tab]; m.language = l.id == "en" ? "fr" : "en"
                shot(Studio(model: m, tab: tab), "\(l.id)-\(k.rawValue)-\(tab)", CGSize(width: 940, height: 730)) { m.language = l.id }       // switched while open
            } }
            m.selected = "frog"; shot(Studio(model: m, tab: 2), "\(l.id)-emoji", CGSize(width: 940, height: 730))
            for (k, id) in [(Look.yarn, "marmalade"), (.parts, "midnight")] { m.look = k; m.selected = id; shot(LanguagePicker(model: m) {}, "\(l.id)-picker-\(k.rawValue)"); shot(CatMenu(model: m, yarnOut: false, throwYarn: {}, customize: {}, quit: {}), "\(l.id)-menu-\(k.rawValue)") }
            for s in Style.builtins.filter({ ["midnight", "syrian", "voltpaw", "novahound"].contains($0.id) }) { if let i = Still.image(s, act: .meow, t: 0.5, scale: 2) { Still.png(i, "\(dir)/\(l.id)-says-\(s.id).png") } }
        }
        (m.language, m.selected, m.look) = was
    }

    /// Picture of one of this app's own windows (needs no Screen Recording permission).
    static func snap(_ id: Int, _ path: String) {
        typealias Fn = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
        guard let f = dlsym(dlopen(nil, RTLD_NOW), "CGWindowListCreateImage") else { return }
        if let i = unsafeBitCast(f, to: Fn.self)(.null, CGWindowListOption.optionIncludingWindow.rawValue, UInt32(id), CGWindowImageOption.boundsIgnoreFraming.rawValue)?.takeRetainedValue() { Still.png(i, path) }
    }
}

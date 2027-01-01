import AppKit
import simd

enum Animal: String, Codable, CaseIterable, Identifiable {
    case cat, fox, bunny, bear, dog, hamster, picture      // the shader knows them by their place in this row
    var id: String { rawValue }
    var label: String { L("animal.\(rawValue)") }
    var word: String {
        switch self {
        case .cat: return "MEOW!"
        case .fox: return "YIP!"
        case .bunny, .hamster: return "SQUEAK!"
        case .bear: return "ROAR!"
        case .dog: return "WOOF!"
        case .picture: return "HEY!"
        }
    }
}

enum Pattern: Int, Codable, CaseIterable, Identifiable {
    // Styles are saved with these numbers, so they never change. The order is the one people see.
    case solid = 0, tabby, tuxedo, patches, points, spots, belly = 8, stripe = 9, mantle = 10, piebald = 11, brows = 12, suit = 6, hood = 7
    static func made(for a: Animal) -> [Pattern] { allCases.filter { a == .hamster || ($0 != .piebald && $0 != .brows) } }      // these two are drawn on a rodent's body only
    var isSuit: Bool { self == .suit || self == .hood }
    var id: Int { rawValue }
    var label: String { L("pattern.\(self)") }
}

enum Accessory: String, Codable, CaseIterable, Identifiable {
    case none, collar, bow, santa, cape
    var id: String { rawValue }
    var label: String { L("wear.\(rawValue)") }
}

/// What tells one pet rodent from another, all from 0 to 1. All zero is a hamster; long, pointed and with a tail is a rat.
struct Rodent: Codable, Equatable {
    var length: Float = 0, snout: Float = 0, tail: Float = 0
    /// Hamsters carry food in their cheeks. Rats and mice, the ones with a long tail, can't.
    var pouches: Bool { tail < 0.2 }
}

/// Everything that makes one character look different from another. Colours are "RRGGBB".
struct Style: Codable, Identifiable, Equatable {
    var id = UUID().uuidString
    var name = "Midnight"
    var animal = Animal.cat
    var pattern = Pattern.solid
    var fur = "050505"
    var fur2 = "2A2A2A"
    var eye = "E5B437"
    var pupil = "050505"
    var pupilSize: Float = 0.68
    var eyeSize: Float = 1
    var outline = "FAFAF7"
    var outlineWidth: Float = 1
    var inner = "161616"
    var nose = false
    var accent = "E5B437"
    var accessory = Accessory.none
    var accessoryColor = "D8392F"
    var chub: Float = 1
    var head: Float = 1
    var ears: Float = 1
    var tail: Float = 1
    var fluff: Float = 1
    var word = "MEOW!"
    var emoji = "🐸"
    var imageFile: String? = nil
    var hero: Power? = nil          // optional, so styles saved before heroes existed still open
    var pinkPaws: Bool? = nil       // hamsters only; nil = as in nature: bare pink feet under a pale belly, furry ones with a hint of pink on dwarf hamsters
    var rodent: Rodent? = nil
    var build: Rodent { get { rodent ?? Rodent() } set { rodent = newValue } }
    mutating func fitPattern() { if !Pattern.made(for: animal).contains(pattern) { pattern = pattern == .piebald ? .patches : .belly } }
    var kin: Rodent? { animal == .hamster ? build : nil }      // for the Animator: who moves like a rodent
    var bareTail: Bool { fluff < 1.3 && (barePaws || build.tail > 0.02) }
    var barePaws: Bool { get { pinkPaws ?? (pattern == .belly || pattern == .mantle || pattern == .piebald) } set { pinkPaws = newValue } }
    var power: Power { get { hero ?? .none } set { hero = newValue == .none ? nil : newValue } }

    static let builtins: [Style] = [
        Style(id: "midnight"),
        Style(id: "marmalade", name: "Marmalade", pattern: .tabby, fur: "F08C2E", fur2: "B9531A", eye: "FFFFFF", pupil: "1A1210", pupilSize: 0.84, inner: "F6B07A", nose: false),
        Style(id: "tuxedo", name: "Tuxedo", pattern: .tuxedo, fur: "17181C", fur2: "FBFAF6", eye: "8CCB5E", pupil: "0B0B0B", pupilSize: 0.7, outline: "D9DCE3", inner: "E9A7A7", nose: true, accessory: .bow),
        Style(id: "calico", name: "Calico", pattern: .patches, fur: "FBF5EA", fur2: "E58A3A", eye: "5B9E6B", pupil: "171310", pupilSize: 0.74, outline: "C9BBA6", inner: "F2B6AC", nose: true),
        Style(id: "siamese", name: "Siamese", pattern: .points, fur: "EFE2CC", fur2: "4A382F", eye: "6FB6E8", pupil: "14202B", pupilSize: 0.62, inner: "6B5145", nose: false),
        Style(id: "smoke", name: "Smoke", pattern: .tabby, fur: "8E97A3", fur2: "59626F", eye: "F2D24B", pupil: "15181C", pupilSize: 0.66, inner: "C8A3A6", nose: true, accessory: .collar, chub: 1.1),
        Style(id: "fox", name: "Fox", animal: .fox, pattern: .tuxedo, fur: "E2642B", fur2: "FFF6EA", eye: "2A1712", pupil: "1A0E0A", pupilSize: 0.9, eyeSize: 0.85, inner: "3A2019", nose: true, ears: 1.05, tail: 1.05, fluff: 2.6, word: "YIP!"),
        Style(id: "bunny", name: "Bunny", animal: .bunny, pattern: .solid, fur: "FFF9F3", fur2: "F3DCD3", eye: "3A2B2B", pupil: "241919", pupilSize: 0.9, outline: "D9C6BF", inner: "F6B8BE", nose: true, accent: "F08CA0", word: "SQUEAK!"),
        Style(id: "bear", name: "Bear", animal: .bear, pattern: .solid, fur: "8A5A3A", fur2: "D9B48C", eye: "20130C", pupil: "160C07", pupilSize: 0.9, eyeSize: 0.8, inner: "D9B48C", nose: true, chub: 1.18, word: "ROAR!"),
        Style(id: "puppy", name: "Puppy", animal: .dog, pattern: .patches, fur: "FFF4E2", fur2: "A86A3D", eye: "2A1B12", pupil: "1B110B", pupilSize: 0.9, outline: "CDB79C", inner: "A86A3D", nose: true, accessory: .collar, accessoryColor: "3E8EDE", word: "WOOF!"),
        // Hamsters: `inner` also colours bare paws and the stub of a tail.
        Style(id: "syrian", name: "Syrian", animal: .hamster, pattern: .belly, fur: "E39A4B", fur2: "FFF8EC", eye: "1C120D", pupil: "120B08", pupilSize: 0.9, outline: "D8C3A5", inner: "F2A9A0", nose: true, accent: "F08CA0", word: "SQUEAK!"),
        Style(id: "djungarian", name: "Djungarian", animal: .hamster, pattern: .stripe, fur: "A39A92", fur2: "3F3835", eye: "17110F", pupil: "0E0A09", pupilSize: 0.9, inner: "EDB3AC", nose: true, accent: "F08CA0", chub: 1.06, word: "SQUEAK!"),
        Style(id: "pudding", name: "Pudding", animal: .hamster, pattern: .solid, fur: "FBD98B", fur2: "FFF6E0", eye: "2A1410", pupil: "1A0C0A", pupilSize: 0.9, outline: "D9BE8C", inner: "F6B0A6", nose: true, accent: "F08CA0", chub: 1.12, word: "SQUEAK!"),
        Style(id: "roborovski", name: "Roborovski", animal: .hamster, pattern: .brows, fur: "D2A878", fur2: "FFFDF8", eye: "17110F", pupil: "0E0A09", pupilSize: 0.9, outline: "D3BFA4", inner: "EDB9AE", nose: true, accent: "F08CA0", chub: 0.94, ears: 1.12, word: "SQUEAK!"),
        Style(id: "piebald", name: "Piebald Syrian", animal: .hamster, pattern: .piebald, fur: "3B3436", fur2: "FFFCF6", eye: "17110F", pupil: "0E0A09", pupilSize: 0.9, outline: "D5CCC4", inner: "EFB0A8", nose: true, accent: "F08CA0", chub: 1.04, word: "SQUEAK!"),
        Style(id: "fancyrat", name: "Fancy Rat", animal: .hamster, pattern: .mantle, fur: "55505A", fur2: "FDFAF5", eye: "17110F", pupil: "0E0A09", pupilSize: 0.9, eyeSize: 0.85, inner: "EFB0A8", nose: true, accent: "F08CA0", head: 0.9, ears: 1.1, word: "SQUEAK!", rodent: Rodent(length: 0.85, snout: 0.75, tail: 0.85)),
        Style(id: "santa", name: "Santa Paws", fur: "050505", accessory: .santa),
        Style(id: "frog", name: "Emoji", animal: .picture, word: "RIBBIT!", emoji: "🐸"),
        // Heroes: fur2 is the suit, accessoryColor the cape and boots, accent the power.
        Style(id: "voltpaw", name: "Voltpaw", animal: .cat, pattern: .hood, fur: "FFD9A0", fur2: "4B2A9B", eye: "FFFFFF", pupil: "1B1036", pupilSize: 0.72, inner: "FFC83D", nose: true, accent: "27C4F5", accessory: .cape, accessoryColor: "FFC21F", word: "ZAP!", hero: .lightning),
        Style(id: "emberfox", name: "Emberfox", animal: .fox, pattern: .suit, fur: "E2642B", fur2: "2C2A33", eye: "FFFFFF", pupil: "1A0E0A", pupilSize: 0.75, eyeSize: 0.95, inner: "3A2019", nose: true, accent: "FF7A1A", accessory: .cape, accessoryColor: "E8352B", ears: 1.05, tail: 1.05, fluff: 2.6, word: "FWOOSH!", hero: .fire),
        Style(id: "frostbun", name: "Frostbun", animal: .bunny, pattern: .suit, fur: "FFFFFF", fur2: "3D8FD1", eye: "FFFFFF", pupil: "123A5E", pupilSize: 0.78, outline: "D3E6F2", inner: "A9DCF5", nose: true, accent: "5BC4F0", accessory: .cape, accessoryColor: "BFEAFB", word: "BRRR!", hero: .ice),
        Style(id: "bouldor", name: "Bouldor", animal: .bear, pattern: .suit, fur: "A8704A", fur2: "1F8A63", eye: "FFFFFF", pupil: "160C07", pupilSize: 0.75, eyeSize: 0.9, inner: "D9B48C", nose: true, accent: "E0A03A", accessory: .cape, accessoryColor: "E8702A", chub: 1.24, word: "BOOM!", hero: .quake),
        Style(id: "duskclaw", name: "Duskclaw", animal: .cat, pattern: .hood, fur: "8D8797", fur2: "1E1B2B", eye: "7CF0B4", pupil: "10131A", pupilSize: 0.5, inner: "4A3F6B", accent: "7A4FE0", accessory: .cape, accessoryColor: "5038B0", word: "POOF!", hero: .shadow),
        Style(id: "novahound", name: "Novahound", animal: .dog, pattern: .suit, fur: "FFF4E2", fur2: "0F8B8D", eye: "FFFFFF", pupil: "1B110B", pupilSize: 0.78, outline: "CDB79C", inner: "A86A3D", nose: true, accent: "FFC933", accessory: .cape, accessoryColor: "F0569A", word: "TA-DA!", hero: .stars),
    ]
    /// What people read. A style is saved with its English words, and words somebody typed are never translated.
    var title: String { let b = Style.builtins.first { $0.id == id }; return b?.name == name ? L("style.\(id)") : name }
    var says: String { Style.words[word].map { L("word.\($0)") } ?? word }
    private static let words = ["MEOW!": "meow", "YIP!": "yip", "SQUEAK!": "squeak", "ROAR!": "roar", "WOOF!": "woof", "HEY!": "hey", "RIBBIT!": "ribbit", "ZAP!": "zap", "FWOOSH!": "fwoosh", "BRRR!": "brrr", "BOOM!": "boom", "POOF!": "poof", "TA-DA!": "tada"]
    var isBuiltin: Bool { Style.builtins.contains { $0.id == id } }

    static func random() -> Style {
        func hex(_ h: CGFloat, _ s: CGFloat, _ b: CGFloat) -> String { NSColor(hue: h.truncatingRemainder(dividingBy: 1), saturation: s, brightness: b, alpha: 1).hex }
        var s = Style()
        s.id = UUID().uuidString
        s.name = L("surprise.names").split { ",，、".contains($0) }.map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.randomElement() ?? "Biscuit"
        s.animal = [.cat, .cat, .cat, .fox, .bunny, .bear, .dog, .hamster].randomElement()!
        s.word = s.animal.word
        if s.animal == .hamster { s.rodent = Rodent(length: .random(in: 0...1), snout: .random(in: 0...1), tail: Bool.random() ? 0 : .random(in: 0.3...1)) }
        s.pattern = Pattern.made(for: s.animal).filter { !$0.isSuit }.randomElement()!
        let h = CGFloat.random(in: 0...1), dark = Bool.random()
        s.fur = hex(h, .random(in: 0.15...0.7), dark ? .random(in: 0.1...0.35) : .random(in: 0.75...1))
        s.fur2 = hex(h + .random(in: -0.08...0.08), .random(in: 0.2...0.7), dark ? .random(in: 0.6...1) : .random(in: 0.3...0.6))
        s.eye = hex(h + 0.5, 0.65, 0.95)
        s.pupil = "101010"
        s.pupilSize = .random(in: 0.6...0.85)
        s.inner = hex(0.98, 0.3, 0.92)
        s.nose = Bool.random()
        s.accent = s.eye
        s.accessory = Accessory.allCases.randomElement()!
        s.accessoryColor = hex(h + 0.35, 0.75, 0.85)
        s.chub = .random(in: 0.88...1.22); s.head = .random(in: 0.9...1.15)
        s.ears = .random(in: 0.8...1.25); s.tail = .random(in: 0.7...1.2)
        s.fluff = s.animal == .fox ? 2.4 : .random(in: 0.9...1.9)
        return s
    }
}

extension NSColor {
    convenience init(hex: String) {
        let v = UInt32(hex, radix: 16) ?? 0
        self.init(srgbRed: CGFloat(v >> 16 & 255) / 255, green: CGFloat(v >> 8 & 255) / 255, blue: CGFloat(v & 255) / 255, alpha: 1)
    }
    var hex: String {
        guard let c = usingColorSpace(.sRGB) else { return "000000" }
        let f = { (x: CGFloat) in Int((min(max(x, 0), 1) * 255).rounded()) }
        return String(format: "%02X%02X%02X", f(c.redComponent), f(c.greenComponent), f(c.blueComponent))
    }
    var rgba: SIMD4<Float> {
        let c = usingColorSpace(.sRGB) ?? .black
        return SIMD4(Float(c.redComponent), Float(c.greenComponent), Float(c.blueComponent), 1)
    }
}

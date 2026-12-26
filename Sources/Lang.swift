import AppKit

/// One language file: Languages/*.json inside the app, or one somebody added themselves. It only ever holds text.
struct Language: Identifiable {
    var id: String, code: String, name: String, author: String, texts: [String: String], file: URL?      // `file` is set for added ones

    enum Problem: Error { case json, empty }
    /// Anyone can write one of these files, so nothing in it is trusted: wrong kinds, huge texts and lost {words} are left out.
    init(_ data: Data, id: String, file: URL? = nil, english: [String: String]? = nil) throws {
        guard data.count < 1_000_000, let j = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] else { throw Problem.json }
        func line(_ k: String) -> String { String(((j[k] as? String) ?? "").components(separatedBy: .controlCharacters).joined().trimmingCharacters(in: .whitespaces).prefix(40)) }
        name = line("language"); code = line("code"); author = line("author"); self.id = id; self.file = file
        texts = ((j["texts"] as? [String: Any]) ?? [:]).compactMapValues { $0 as? String }.filter { k, v in
            guard let e = english else { return true }
            guard let o = e[k] ?? e[Language.base(k)], !v.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty, v.count <= 600 else { return false }
            return Language.slots(o).isSubset(of: Language.slots(v))
        }
        if name.isEmpty || texts.isEmpty { throw Problem.empty }
    }
    static func base(_ k: String) -> String { for s in [".mac", ".windows"] where k.hasSuffix(s) { return String(k.dropLast(s.count)) }; return k }
    static func slots(_ s: String) -> Set<String> { Set(s.matches(of: #/\{[a-z]+\}/#).map { String($0.output) }) }
}

enum Lang {
    static let folder = Store.folder.appendingPathComponent("Languages")
    private static let shipped = Bundle.main.resourceURL?.appendingPathComponent("Languages")
    static let english: Language? = shipped.flatMap { try? Language(Data(contentsOf: $0.appendingPathComponent("en.json")), id: "en") }
    private(set) static var all: [Language] = load()
    private(set) static var now: Language? = english

    private static func files(_ u: URL?) -> [URL] { (u.flatMap { try? FileManager.default.contentsOfDirectory(at: $0, includingPropertiesForKeys: nil) } ?? []).filter { $0.pathExtension == "json" }.sorted { $0.lastPathComponent < $1.lastPathComponent } }
    private static func load() -> [Language] {
        guard let en = english else { return [] }
        let ours = files(shipped).filter { $0.lastPathComponent != "en.json" }.compactMap { u in try? Language(Data(contentsOf: u), id: u.deletingPathExtension().lastPathComponent, english: en.texts) }
        let theirs = files(folder).compactMap { u in try? Language(Data(contentsOf: u), id: "added/" + u.lastPathComponent, file: u, english: en.texts) }
        return [en] + (ours + theirs).sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }
    /// "" follows the computer.
    static func use(_ id: String) { now = all.first { $0.id == id } ?? match(Locale.preferredLanguages) ?? english }

    /// The first of the computer's languages that we have. Simplified and Traditional Chinese are never mixed up.
    static func match(_ wanted: [String]) -> Language? {
        func plain(_ s: String) -> String {
            let l = s.replacingOccurrences(of: "_", with: "-").lowercased(); guard l == "zh" || l.hasPrefix("zh-") else { return l }
            return l.contains("hant") || (!l.contains("hans") && ["-tw", "-hk", "-mo"].contains { l.hasSuffix($0) }) ? "zh-hant" : "zh-hans"
        }
        func root(_ s: String) -> String { s.hasPrefix("zh") ? s : String(s.prefix { $0 != "-" }) }
        for w in wanted.map(plain) { if let l = all.first(where: { plain($0.code) == w }) ?? all.first(where: { !$0.code.isEmpty && root(plain($0.code)) == root(w) }) { return l } }
        return nil
    }

    /// Checks a file, keeps a copy and returns it. Adding a newer file by the same author replaces the old one.
    static func add(_ u: URL) throws -> Language {
        let d = try Data(contentsOf: u), l = try Language(d, id: "", english: english?.texts ?? [:])
        let name = [l.code.isEmpty ? l.name : l.code, l.author].map { String($0.unicodeScalars.filter { CharacterSet.alphanumerics.contains($0) || $0 == "-" }.map(Character.init)) }.filter { !$0.isEmpty }.joined(separator: "-")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try d.write(to: folder.appendingPathComponent((name.isEmpty ? "language" : name) + ".json"), options: .atomic); all = load()
        return all.first { $0.id == "added/" + (name.isEmpty ? "language" : name) + ".json" } ?? l
    }
    static func remove(_ l: Language) throws { if let f = l.file { try FileManager.default.trashItem(at: f, resultingItemURL: nil); all = load() } }
    /// The English file, ready to be translated.
    static func template() -> String {
        let s = shipped.flatMap { try? String(contentsOf: $0.appendingPathComponent("en.json"), encoding: .utf8) } ?? ""
        return s.replacingOccurrences(of: "\"language\": \"English\"", with: "\"language\": \"My language\"").replacingOccurrences(of: "\"code\": \"en\"", with: "\"code\": \"\"").replacingOccurrences(of: "\"author\": \"brocketdesign\"", with: "\"author\": \"\"")
    }
}

/// The text for a key in the chosen language, or in English. "key.mac" wins over "key", for words that differ between Mac and Windows.
func L(_ key: String, _ fill: [String: String] = [:]) -> String {
    let n = Lang.now?.texts ?? [:], e = Lang.english?.texts ?? [:]
    let s = n[key + ".mac"] ?? n[key] ?? e[key + ".mac"] ?? e[key] ?? key
    return fill.isEmpty ? s : s.replacing(#/\{([a-z]+)\}/#) { m in fill[String(m.output.1)] ?? String(m.output.0) }
}

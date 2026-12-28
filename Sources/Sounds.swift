import AVFoundation

enum SoundEffect: String, CaseIterable, Identifiable {
    case click, roll, purr, fall, voice
    var id: String { rawValue }
    var label: String { L("sound.\(rawValue)") }
    var previewAct: Act {
        switch self {
        case .click: return .leftPaw
        case .roll: return .roll
        case .purr: return .purr
        case .fall: return .fall
        case .voice: return .meow
        }
    }
    static func of(_ a: Act) -> SoundEffect? {
        switch a {
        case .leftPaw, .rightPaw, .bothPaws: return .click
        case .roll: return .roll
        case .purr: return .purr
        case .fall: return .fall
        case .meow: return .voice
        default: return nil
        }
    }
}

/// Short sounds for what the cat does. The files are made by promo/sound.py.
final class Sounds {
    static let shared = Sounds()
    static let names = ["tap", "tap2", "roll", "purr", "fall"] + Animal.allCases.map { "voice-\($0.rawValue)" }

    static func name(_ a: Act, _ animal: Animal) -> String? {
        guard let kind = SoundEffect.of(a) else { return nil }
        switch kind {
        case .click: return a == .rightPaw ? "tap2" : "tap"
        case .roll, .purr, .fall: return a.rawValue
        case .voice: return "voice-\(animal.rawValue)"
        }
    }

    private let queue = DispatchQueue(label: "sounds", qos: .userInteractive)   // waking the speakers must never stall the cat
    private var players: [String: [AVAudioPlayer]] = [:]

    func play(_ a: Act, _ animal: Animal, volume: Double) {
        guard let n = Self.name(a, animal) else { return }
        queue.async { _ = self.start(n, Float(volume)) }
    }
    /// For the tests: loads and plays every sound silently, and returns the ones that failed.
    func broken() -> [String] { queue.sync { Self.names.filter { !start($0, 0) } } }

    private func start(_ n: String, _ volume: Float) -> Bool {
        if players[n] == nil {
            guard let u = Bundle.main.url(forResource: n, withExtension: "wav", subdirectory: "Sounds") else { return false }
            players[n] = (0..<(n.hasPrefix("tap") ? 4 : 1)).compactMap { _ in try? AVAudioPlayer(contentsOf: u) }
        }
        guard let l = players[n], let p = l.first(where: { !$0.isPlaying }) ?? l.first else { return false }
        if p.isPlaying { if l.count == 1, p.currentTime < 0.45 { return true }; p.currentTime = 0 }   // holding a volume key must not stutter
        p.volume = volume
        return p.play()
    }
}

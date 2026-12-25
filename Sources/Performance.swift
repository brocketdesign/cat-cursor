import AppKit
import QuartzCore
import Metal
import Darwin

/// Opt-in, aggregate-only diagnostics. No input coordinates, text or event contents are retained.
final class PerformanceMonitor {
    static let shared: PerformanceMonitor? = CommandLine.arguments.contains("--perf-monitor") ? PerformanceMonitor() : nil

    struct Key: Hashable {
        let surface: String
        let act: Act
        let style: String
        let rate: Int
        let pixels: Int
    }

    struct Stats {
        var count = 0
        var total = 0.0
        var maximum = 0.0
        // Fixed logarithmic buckets (microseconds); memory is bounded regardless of run length.
        private var buckets = Array(repeating: 0, count: 25)
        static func upper(_ i: Int) -> Double { pow(2, Double(i)) / 1000 }
        mutating func add(_ seconds: Double) {
            let ms = max(0, seconds * 1000)
            count += 1; total += ms; maximum = max(maximum, ms)
            let i = min(24, max(0, Int(ceil(log2(max(1, ms * 1000))))))
            buckets[i] += 1
        }
        var mean: Double? { count == 0 ? nil : total / Double(count) }
        var summary: String {
            guard count > 0 else { return "n=0" }
            let target = Int(ceil(Double(count) * 0.95))
            var seen = 0, p95 = maximum
            for i in buckets.indices {
                seen += buckets[i]
                if seen >= target { p95 = i == buckets.count - 1 ? maximum : min(maximum, Self.upper(i)); break }
            }
            return String(format: "n=%d mean=%.3f p95<=%.3f max=%.3f", count, total / Double(count), p95, maximum)
        }
    }

    final class Frame {
        private let start = CACurrentMediaTime()
        private var previous: CFTimeInterval
        var stages: [(String, Double)] = []
        var key: Key?
        init() { previous = start }
        func mark(_ stage: String) {
            let now = CACurrentMediaTime()
            stages.append((stage, now - previous)); previous = now
        }
        func finish() {
            guard let key else { return }
            stages.append(("frame-cpu-wall", CACurrentMediaTime() - start))
            PerformanceMonitor.shared?.record(key, stages)
        }
    }

    private let lock = NSLock()
    private var rows: [Key: [String: Stats]] = [:]
    private var last = CACurrentMediaTime()
    private var lastCPU = PerformanceMonitor.cpuSeconds()
    private var timer: Timer?
    private init() {}

    func start() {
        guard timer == nil else { return }
        last = CACurrentMediaTime(); lastCPU = Self.cpuSeconds()
        let t = Timer(timeInterval: 5, repeats: true) { [weak self] _ in self?.report() }
        RunLoop.main.add(t, forMode: .common); timer = t
    }

    func record(_ key: Key, _ values: [(String, Double)]) {
        lock.lock()
        for (name, value) in values { rows[key, default: [:]][name, default: Stats()].add(value) }
        lock.unlock()
    }

    static func cpuSeconds() -> Double {
        var usage = rusage()
        getrusage(RUSAGE_SELF, &usage)
        return Double(usage.ru_utime.tv_sec + usage.ru_stime.tv_sec) + Double(usage.ru_utime.tv_usec + usage.ru_stime.tv_usec) / 1_000_000
    }

    static func footprintMB() -> Double? {
        var info = task_vm_info_data_t()
        var count = mach_msg_type_number_t(MemoryLayout<task_vm_info_data_t>.size / MemoryLayout<integer_t>.size)
        let result = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) { task_info(mach_task_self_, task_flavor_t(TASK_VM_INFO), $0, &count) }
        }
        return result == KERN_SUCCESS ? Double(info.phys_footprint) / 1048576 : nil
    }

    func report() {
        let now = CACurrentMediaTime(), cpu = Self.cpuSeconds(), elapsed = max(0.001, now - last)
        lock.lock(); let snapshot = rows; rows.removeAll(keepingCapacity: true); lock.unlock()
        print(String(format: "[perf] interval=%.2fs processCPU=%.1f%% footprintMiB=%@ (100%%=one core)", elapsed, (cpu - lastCPU) / elapsed * 100, Self.footprintMB().map { String(format: "%.1f", $0) } ?? "unavailable"))
        last = now; lastCPU = cpu
        for (key, metrics) in snapshot.sorted(by: { String(describing: $0.key) < String(describing: $1.key) }) {
            let hz = metrics["callback-gap"]?.mean.flatMap { $0 > 0 ? String(format: "%.1f", 1000 / $0) : nil } ?? "unavailable"
            print("[perf] \(key.surface) \(key.act.rawValue) \(key.style) preferredHz=\(key.rate) pixels=\(key.pixels) callbackHz=\(hz)")
            for (name, s) in metrics.sorted(by: { $0.key < $1.key }) { print("  \(name) ms \(s.summary)") }
        }
        fflush(stdout)
    }
}

/// Repeatable offscreen microbenchmark; uses production rig/shader/effects, without moving or hiding the real pointer.
enum PerformanceBenchmark {
    static func run() -> Bool {
        let renderer = Renderer.shared, style = Style.builtins[0]
        print("Metal device: \(renderer.device.name). Offscreen; elapsed milliseconds, no WindowServer or input polling.")
        for scale: CGFloat in [1.44, 3.0] {
            let w = Int((CGFloat(canvasW) * scale).rounded()), h = Int((CGFloat(canvasH) * scale).rounded())
            let td = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm, width: w, height: h, mipmapped: false)
            td.usage = .renderTarget; td.storageMode = .private
            guard let texture = renderer.device.makeTexture(descriptor: td),
                  let context = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return false }
            context.scaleBy(x: scale, y: scale)
            print("scale=\(scale) texture=\(w)x\(h) style=\(style.name); 20 warmup + 90 measured frames/state")
            let acts = CommandLine.arguments.contains("--reverse") ? Array(Act.allCases.reversed()) : Act.allCases
            for act in acts {
                let a = Animator(); a.play(act); a.gait = act == .run ? 2.6 : 1.5
                var rig = PerformanceMonitor.Stats(), gpu = PerformanceMonitor.Stats(), encode = PerformanceMonitor.Stats(), fx = PerformanceMonitor.Stats()
                for i in 0..<110 {
                    let phase = i < 20 ? Float(i) / 19 : Float(i - 20) / 89
                    let t = phase * (act.duration ?? 3.5)
                    let start = CACurrentMediaTime()
                    a.seek(t)
                    let f = buildRig(a.pose, style: style, heading: a.heading + a.spin, eyes: a.eyes, spinner: act == .loading ? frac(a.time * 1.1) : -1, time: a.time)
                    let rigTime = CACurrentMediaTime() - start
                    let before = CACurrentMediaTime()
                    guard let cb = renderer.encode(f, to: texture, scale: Float(scale)) else { return false }
                    let elapsed = CACurrentMediaTime() - before
                    cb.commit(); cb.waitUntilCompleted()
                    guard cb.status == .completed, cb.gpuEndTime > cb.gpuStartTime, cb.gpuStartTime > 0 else { return false }
                    let startFX = CACurrentMediaTime()
                    if Effects.active(a) {
                        context.clear(CGRect(x: 0, y: 0, width: CGFloat(canvasW), height: CGFloat(canvasH)))
                        Effects.draw(context, a, f, style)
                    }
                    if i >= 20 {
                        rig.add(rigTime); encode.add(elapsed); gpu.add(cb.gpuEndTime - cb.gpuStartTime)
                        if Effects.active(a) { fx.add(CACurrentMediaTime() - startFX) }
                    }
                }
                print("[bench] \(act.rawValue) rig(\(rig.summary)) encode(\(encode.summary)) GPU(\(gpu.summary)) FX(\(fx.summary))")
            }
        }
        return true
    }
}

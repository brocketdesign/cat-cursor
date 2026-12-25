import SwiftUI
import QuartzCore

enum PerformanceInterval: Double, CaseIterable, Identifiable {
    case halfSecond = 0.5, oneSecond = 1, fiveSeconds = 5
    var id: Double { rawValue }
    var label: String { self == .halfSecond ? "0.5s" : (self == .oneSecond ? "1s" : "5s") }
}

/// The most recent minute stays in memory while the app runs, including when Studio is closed.
struct DashboardSample {
    let time: Double
    let fps: Double
    let cpu: Double
    let memoryMiB: Double?

    static func measure(time: Double, elapsed: Double, renders: Int, cpuDelta: Double, memoryMiB: Double?) -> DashboardSample? {
        guard elapsed > 0 else { return nil }
        return .init(time: time, fps: Double(renders) / elapsed,
                     cpu: max(0, cpuDelta) / elapsed * 100, memoryMiB: memoryMiB)
    }

    static func append(_ sample: DashboardSample, to history: inout [DashboardSample]) {
        history.append(sample)
        history.removeAll { sample.time - $0.time > 60 }
        // At the fastest supported cadence there are at most 121 points in a minute.
        if history.count > 121 { history.removeFirst(history.count - 121) }
    }
}

/// Main-run-loop counters, a single timer, and a bounded in-memory history.
/// Only the visible Performance panel subscribes; sampling is independent of its lifetime.
final class DashboardSampler: ObservableObject {
    static let shared = DashboardSampler()
    private let defaults = ProcessInfo.processInfo.environment["CATCURSOR_DIR"] == nil ? UserDefaults.standard : UserDefaults(suiteName: "local.catcursor.test")!
    @Published private(set) var samples: [DashboardSample] = []
    @Published private(set) var interval: PerformanceInterval
    private var timer: Timer?
    private var renders = 0
    private var last = 0.0, lastCPU = 0.0

    private init() {
        interval = PerformanceInterval(rawValue: defaults.double(forKey: "performanceInterval")) ?? .oneSecond
    }

    static func noteOverlayRender() { shared.renders += 1 }

    func start() {
        guard timer == nil else { return }
        renders = 0; last = CACurrentMediaTime(); lastCPU = PerformanceMonitor.cpuSeconds()
        let t = Timer(timeInterval: interval.rawValue, repeats: true) { [weak self] _ in self?.sample() }
        // Coalesce background wakeups without creating a high-frequency animation timer.
        t.tolerance = interval.rawValue * 0.1
        RunLoop.main.add(t, forMode: .common); timer = t
    }

    func stop() {
        timer?.invalidate(); timer = nil
    }

    func setInterval(_ value: PerformanceInterval) {
        guard interval != value else { return }
        let running = timer != nil
        stop()
        interval = value; defaults.set(value.rawValue, forKey: "performanceInterval")
        // Keep completed history, reset partial-period counters at the new boundary.
        if running { start() }
    }

    deinit { timer?.invalidate() }

    private func sample() {
        let now = CACurrentMediaTime(), cpu = PerformanceMonitor.cpuSeconds()
        guard let s = DashboardSample.measure(time: now, elapsed: now - last, renders: renders,
                                               cpuDelta: cpu - lastCPU, memoryMiB: PerformanceMonitor.footprintMB()) else { return }
        last = now; lastCPU = cpu; renders = 0
        var history = samples
        DashboardSample.append(s, to: &history)
        samples = history
    }
}

struct PerformancePanel: View {
    @ObservedObject private var sampler = DashboardSampler.shared
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var visible = true
    private var transition: Animation? {
        // Fast ease-out, like GSAP power/expo-out, without a web runtime.
        visible && !reduceMotion ? .timingCurve(0.22, 1, 0.36, 1, duration: min(0.32, sampler.interval.rawValue * 0.65)) : nil
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 8) {
                Text("Refresh").font(.system(size: 12, weight: .medium))
                Spacer(minLength: 0)
                Picker("Refresh interval", selection: Binding(get: { sampler.interval }, set: { sampler.setInterval($0) })) {
                    ForEach(PerformanceInterval.allCases) { Text($0.label).tag($0) }
                }.pickerStyle(.segmented).labelsHidden().frame(width: 156)
            }
            Divider()
            chart("Frame rate", detail: "Cursor render submissions", unit: "FPS",
                  color: Color(nsColor: NSColor(hex: "B58A19")), minimumScale: 60, step: 30,
                  values: sampler.samples.map { ($0.time, Optional($0.fps)) })
            Divider()
            chart("CPU", detail: "Process · 100% = one core", unit: "%",
                  color: Color(nsColor: NSColor(hex: "49789A")), minimumScale: 25, step: 25,
                  values: sampler.samples.map { ($0.time, Optional($0.cpu)) })
            Divider()
            chart("Memory", detail: "Physical footprint", unit: "MiB",
                  color: Color(nsColor: NSColor(hex: "64866B")), minimumScale: 32, step: 32, zeroBased: false,
                  values: sampler.samples.map { ($0.time, $0.memoryMiB) })
            HStack(spacing: 4) {
                Circle().fill(Color(nsColor: NSColor(hex: "638666"))).frame(width: 5, height: 5)
                Text("Last 60s · Background")
                Spacer(minLength: 0)
                Text("Now")
            }.font(.system(size: 10)).foregroundStyle(.secondary)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        // Continue collecting when obscured, but do not animate an invisible dashboard.
        .onReceive(NotificationCenter.default.publisher(for: NSWindow.didChangeOcclusionStateNotification)) { note in
            if let w = note.object as? NSWindow, w.title == "Cat Cursor" {
                visible = w.occlusionState.contains(.visible) && !w.isMiniaturized
            }
        }
    }

    private func chart(_ title: String, detail: String, unit: String, color: Color, minimumScale: Double,
                       step: Double, zeroBased: Bool = true, values: [(Double, Double?)]) -> some View {
        let measured = values.compactMap { $0.1 }
        let recentMax = measured.max() ?? 0
        let lower = zeroBased ? 0 : max(0, floor((measured.min() ?? 0) / step) * step)
        let upper = max(lower + minimumScale, ceil(recentMax / step) * step)
        let latest = values.last?.1 ?? nil, end = values.last?.0 ?? 0
        let label = latest.map { String(format: "%.1f", $0) } ?? "—"
        return VStack(alignment: .leading, spacing: 5) {
            HStack(alignment: .firstTextBaseline, spacing: 4) {
                Text(title).font(.system(size: 12, weight: .semibold))
                Spacer(minLength: 4)
                Text(label)
                    .font(.system(size: 20, weight: .semibold, design: .monospaced))
                    .monospacedDigit().foregroundStyle(color)
                    .contentTransition(.numericText(value: latest ?? 0))
                    .animation(transition, value: latest)
                Text(unit).font(.system(size: 10)).foregroundStyle(.secondary)
            }
            Text(detail).font(.system(size: 10)).foregroundStyle(.secondary)
            HStack(spacing: 5) {
                ZStack {
                    Canvas { context, size in
                        var grid = Path()
                        for k in 0...2 {
                            let y = min(size.height - 0.5, max(0.5, size.height * CGFloat(k) / 2))
                            grid.move(to: CGPoint(x: 0, y: y)); grid.addLine(to: CGPoint(x: size.width, y: y))
                        }
                        context.stroke(grid, with: .color(.black.opacity(0.09)), lineWidth: 1)
                    }
                    CurvePath(values: values, end: end, lower: lower, upper: upper)
                        .stroke(color, style: StrokeStyle(lineWidth: 1.7, lineCap: .round, lineJoin: .round))
                        .animation(transition, value: end)
                }
                .clipped()
                .accessibilityHidden(true)
                VStack(alignment: .trailing) {
                    Text(String(format: "%.0f", upper))
                    Spacer()
                    Text(String(format: "%.0f", lower))
                }.font(.system(size: 9).monospacedDigit()).foregroundStyle(.secondary)
                    .frame(width: 30, alignment: .trailing)
            }.frame(height: 56)
        }
        .accessibilityElement(children: .combine)
        .accessibilityLabel("\(title), \(detail)")
        .accessibilityValue("\(label) \(unit)")
    }
}

/// Interpolates the viewport and scale, not the recorded data. Each cubic uses
/// control points within its segment's endpoint values, so smoothing cannot invent
/// overshoots or negative spikes. Missing metrics break the path.
private struct CurvePath: Shape {
    let values: [(Double, Double?)]
    var end: Double
    var lower: Double
    var upper: Double

    var animatableData: AnimatablePair<Double, AnimatablePair<Double, Double>> {
        get { .init(end, .init(lower, upper)) }
        set { end = newValue.first; lower = newValue.second.first; upper = newValue.second.second }
    }

    func path(in rect: CGRect) -> Path {
        var line = Path(), previous: CGPoint?
        let span = max(0.001, upper - lower)
        for (time, value) in values {
            guard let value else { previous = nil; continue }
            let p = CGPoint(x: rect.minX + CGFloat((time - (end - 60)) / 60) * max(0, rect.width - 2),
                            y: rect.minY + max(1, min(rect.height - 1, rect.height * (1 - CGFloat((value - lower) / span)))))
            if let q = previous {
                let dx = (p.x - q.x) / 3
                line.addCurve(to: p, control1: CGPoint(x: q.x + dx, y: q.y), control2: CGPoint(x: p.x - dx, y: p.y))
            } else { line.move(to: p) }
            previous = p
        }
        if let p = previous { line.addEllipse(in: CGRect(x: p.x - 1.5, y: p.y - 1.5, width: 3, height: 3)) }
        return line
    }
}

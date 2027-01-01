// Appended to Renderer.swift in a test-only target to access its private encoder.
// Uses a fixed simulated run cycle, no desktop captures or real input.
import CryptoKit
extension Renderer {
    func benchmark() {
        var calico = Style.builtins[3]
        calico.accessory = .santa
        let a = Animator()
        a.play(.run)
        for w in [452, 872] {
            let scale = Float(w) / canvasW, h = Int((scale * canvasH).rounded())
            let td = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm, width: w, height: h, mipmapped: false)
            td.usage = .renderTarget
            let tex = device.makeTexture(descriptor: td)!
            var times = [Double]()
            for i in -12..<90 {
                autoreleasepool {
                    let t = Float(i + 12) / 30
                    a.seek(t)
                    let f = buildRig(a.pose, style: calico, heading: t * 2, eyes: a.eyes, spinner: -1, time: t, wind: a.wind)
                    let cb = encode(f, to: tex, scale: scale)!
                    cb.commit(); cb.waitUntilCompleted()
                    precondition(cb.status == .completed)
                    if i >= 0 { times.append((cb.gpuEndTime - cb.gpuStartTime) * 1000) }
                }
            }
            times.sort()
            let median = (times[44] + times[45]) * 0.5
            print("\(w)x\(h) GPU ms median \(median) p95 \(times[85])")
        }
        // Render a range of poses for byte-level comparisons.
        let crop = CGRect(x: 0, y: 0, width: 240, height: 220)
        let tests = Style.builtins.filter { $0.animal != .picture } + [calico]
        var images = Data()
        for (i, style) in tests.enumerated() {
            for (j, act) in [Act.idle, .run, .sleep, .roll, .stretch, .play].enumerated() {
                let a = Animator()
                a.play(act)
                a.seek(0.31)
                let f = buildRig(a.pose, style: style, heading: Float(i + 2*j) * 1.31, eyes: a.eyes, spinner: -1, time: 0.31, wind: a.wind)
                func fingerprint(_ frame: RigFrame, _ area: CGRect, _ scale: CGFloat) {
                    let pic = image(frame, crop: area, scale: scale)!
                    images.append(contentsOf: SHA256.hash(data: pic.dataProvider!.data! as Data))
                }
                fingerprint(f, crop, 1)
                fingerprint(f, crop, 452.0 / 240)
                var icon = f
                icon.u.p3.x = 0
                fingerprint(icon, CGRect(x: 72, y: 80, width: 96, height: 96), 0.75)
            }
        }
        try! images.write(to: URL(fileURLWithPath: CommandLine.arguments[1]))
        print("frames", images.count / 32)
    }
}
Renderer.shared.benchmark()

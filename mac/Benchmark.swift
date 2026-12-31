import AppKit

// Render the same synthetic 120 Hz timeline with two complete builds.
// CPU time per displayed frame is not wall-clock FPS or system CPU usage.
@main
struct Benchmark {
    @MainActor static func main() throws {
        _ = NSApplication.shared
        NSApp.setActivationPolicy(.accessory)
        NSApp.finishLaunching()
        let bank = try MotionBank(directory: URL(fileURLWithPath:"outputs/mac-build"))
        let threads = (0..<12).map { PetThread(id: UUID().uuidString, title: String($0)) }
        let view = PetView(bank: bank)
        let panel = NSPanel(contentRect: PetView.canvas, styleMask: [.borderless,.nonactivatingPanel],
                            backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.contentView = view
        panel.orderFrontRegardless()
        let data = Snapshot(stars: threads, five: 76, week: 51, available: true)
        view.apply(data, at: 0)
        var times = [Double]()
        for pass in 0...3 {
            var count = 0
            let start = clock()
            for k in 0..<600 {
                autoreleasepool {
                    let i = pass*600+k
                    let t = Double(i)/120
                    if i%102 == 0 { view.apply(data, at:t) }
                    view.tick(at:t, interactive:false)
                    if view.needsDisplay {
                        view.displayIfNeeded()
                        count += 1
                    }
                }
            }
            let elapsed = Double(clock()-start) * 1000000 / Double(CLOCKS_PER_SEC)
            precondition(count >= 580)
            let sample = elapsed/Double(count)
            if pass > 0 { times.append(sample) }
            print("nap sample \(pass), \(count) frames, \(sample) us CPU/frame")
        }
        print("median \(times.sorted()[1])")
        panel.orderOut(nil)
    }
}

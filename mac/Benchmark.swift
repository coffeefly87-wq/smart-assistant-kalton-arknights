import AppKit

// Render the same synthetic 120 Hz timeline with two complete builds.
// Force a complete raster each time. displayIfNeeded() alone can defer the
// actual drawing until a future run loop pass on layer-backed windows.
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
        guard let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds) else {
            throw MotionError.pixels
        }
        // Ensure this test genuinely renders different frames before timing it.
        var first = Data()
        for step in 0...1 {
            view.tick(at: Double(step)*0.6, interactive:false)
            view.cacheDisplay(in:view.bounds,to:bitmap)
            guard let png = bitmap.representation(using:.png,properties:[:]),
                  png.count > 4000 && png != first else { throw MotionError.pixels }
            first = png
        }
        var times = [Double]()
        for pass in 0...3 {
            var count = 0
            let start = clock()
            for k in 0..<600 {
                autoreleasepool {
                    let i = pass*600+k
                    let t = 0.61+Double(i)/120
                    if i%102 == 0 { view.apply(data, at:t) }
                    view.tick(at:t, interactive:false)
                    view.cacheDisplay(in:view.bounds, to:bitmap)
                    count += 1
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

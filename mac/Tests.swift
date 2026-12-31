import AppKit

@main
struct KaltonTests {
    static func main() throws {
        let bank = try MotionBank(directory: URL(fileURLWithPath: "outputs/mac-build"))
        var count = 0
        for (id, clip) in bank.clips.enumerated() {
            for frame in clip {
                let raw = try bank.decode(frame)
                precondition(raw.count == MotionBank.byteCount)
                if !frame.award.isEmpty {
                    precondition([4,20,21,25,26].contains(id))
                    precondition(frame.hitsAward(CGPoint(x: frame.award.midX, y: frame.award.midY)))
                }
                count += 1
            }
            precondition(bank.pose(id, 0, fast: false).offset == clip.first!.offset)
            precondition(bank.pose(id, 1, fast: false).offset == clip.last!.offset)
        }
        precondition(count == 6124)
        for (a,b) in [(bank.clips[21][94],bank.clips[26][0]),
                      (bank.clips[26].last!,bank.clips[2][0]),
                      (bank.clips[18][96],bank.clips[19].last!)] {
            let first = try bank.decode(a), second = try bank.decode(b)
            precondition(first == second)
        }
        precondition(bank.pose(21,94.0/197,fast:false).offset == bank.clips[21][94].offset)
        precondition(abs(bank.floorAt(0) - bank.floorAt(1)) < 0.001)
        precondition(abs(bank.floorAt(0.5)-178) < 0.001)
        print("PASS all \(count) frames, hit targets, loop and landing seams")
        for size in [0.65,0.8,1,1.25,1.5] { checkLayout(bank, scale:size) }
        try testMeter()
        print("PASS activity, quota and notice fixtures")
        try testFollow()
        print("PASS Codex lifecycle simulation")
        try testAnimator()
        print("PASS animation and interaction timelines")
    }
}


private func checkLayout(_ bank: MotionBank, scale: Double) {
    var layout = Overlay()
    layout.resize(scale)
    precondition(layout.target*scale >= 24 && layout.font*scale >= 10)
    var minGap = 1000.0
    var time = 0.0
    for frames in bank.clips {
        for f in frames {
            time += 1/120.0
            let top = Overlay.base + Double(f.top)
            layout.advance(head: top, at: time)
            for n in [1,2,6,7,10,11,12] {
                let box = layout.badge(n, width: 136)
                precondition(Overlay.canvas.contains(box))
                var hit = [CGRect]()
                for i in 0..<n {
                    let p = layout.star(i,count:n,at:time)
                    let r = layout.target/2
                    let target = CGRect(x:p.x-r, y:p.y-r, width:r*2, height:r*2)
                    precondition(Overlay.canvas.contains(target))
                    precondition(!hit.contains { $0.intersects(target) })
                    hit.append(target)
                    minGap = min(minGap, top-p.y-14)
                    precondition((p.y-14-box.maxY)*scale >= 8)
                }
            }
        }
    }
    precondition(minGap * scale >= 14)
    precondition(layout.panel(1).maxY == layout.panel(2).maxY)
    print("PASS 6124 overlay poses, 1/2/6/7/10/11/12 stars at \(scale); minimum head gap \(minGap)")
}

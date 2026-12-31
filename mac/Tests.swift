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
        try testMeter()
        print("PASS activity, quota and notice fixtures")
        try testFollow()
        print("PASS Codex lifecycle simulation")
        try testAnimator()
        print("PASS animation and interaction timelines")
    }
}

import Foundation

// The transparent area grows away from the feet. The pet and its animation
// data keep their original scale, even for two rows plus an approval badge.
struct Overlay {
    static let center = 124.0
    static let base = 205.0
    static let bottom = 514.0
    static let canvas = CGRect(x: 0, y: 0, width: 248, height: 520)
    var step = 33.0
    var font = 13.0
    var target = 30.0
    var gap = 16.0
    var inset = 10.0
    private(set) var line = 240.0
    private var previous: Double?

    mutating func resize(_ scale: Double) {
        let factor = max(0.65, min(1,scale))
        font = max(13,ceil(10.1/factor))
        target = max(30,ceil(24/factor))
        step = target + 3
        gap = ceil(16/factor)
        inset = ceil(10/factor)
    }
    private var pitch: Double { step+4 }

    mutating func advance(head: Double, at time: Double) {
        let dt = max(0, time - (previous ?? time))
        let ceiling = head - 20 - gap
        let wanted = min(233, ceiling - 10)
        if previous == nil || dt > 0.3 {
            line = wanted
        } else {
            // Move ahead of the silhouette on the way up. Settle more gently
            // as the character comes down. The safety limit always wins.
            let k = wanted < line ? 23.0 : 9.0
            line += (wanted - line) * (1 - exp(-k * dt))
            line = min(ceiling, line)
            if abs(line-wanted) < 0.12 { line = wanted }
        }
        previous = time
    }

    func star(_ i: Int, count: Int, at t: Double) -> CGPoint {
        let row = i/6
        let x = Double(i%6) - Double(min(6,count-row*6)-1)/2
        return CGPoint(x: Self.center + step*x,
                       y: line - pitch*Double(row) + 0.55*x*x + sin(t*3.6 + Double(i)*1.67))
    }
    func badge(_ count: Int, width: Double) -> CGRect {
        let h = ceil(font + 17)
        let w = min(Self.canvas.width-8, max(106, ceil(width)+32))
        let upper = count == 0 ? line + 10 : line - (count > 6 ? pitch : 0) - 16 - inset
        return CGRect(x: Self.center-w/2, y: upper-h, width: w, height: h)
    }
    func panel(_ rows: Int) -> CGRect {
        let h = Double(rows*25 + 10)
        return CGRect(x: 17, y: Self.bottom-h, width: 214, height: h)
    }
}

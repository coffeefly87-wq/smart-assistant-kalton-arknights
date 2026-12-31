import AppKit

private let navy = NSColor(srgbRed: 0.09, green: 0.105, blue: 0.17, alpha: 0.92)
private let mint = NSColor(srgbRed: 0.49, green: 0.91, blue: 0.81, alpha: 1)
private let gold = NSColor(srgbRed: 1, green: 0.81, blue: 0.39, alpha: 1)
private let rose = NSColor(srgbRed: 1, green: 0.48, blue: 0.52, alpha: 1)
private let violet = NSColor(srgbRed: 0.74, green: 0.71, blue: 1, alpha: 1)

private func pill(_ rect: CGRect, _ color: NSColor) {
    color.setFill()
    let r = min(rect.width, rect.height) / 2
    NSBezierPath(roundedRect: rect, xRadius: r, yRadius: r).fill()
}

private func label(_ text: String, _ center: CGPoint, _ color: NSColor, size: CGFloat = 13) {
    let style: [NSAttributedString.Key: Any] = [
        .font: NSFont.monospacedDigitSystemFont(ofSize: size, weight: .semibold),
        .foregroundColor: color
    ]
    let s = text as NSString, dim = s.size(withAttributes: style)
    s.draw(at: CGPoint(x: center.x-dim.width/2, y: center.y-dim.height/2), withAttributes: style)
}

private func sparkle(_ p: CGPoint, radius: CGFloat) {
    let r = radius, x = p.x, y = p.y
    let shape = NSBezierPath()
    shape.move(to: CGPoint(x: x, y: y-r))
    for (dx,dy) in [(1.0,0.0),(0.0,1.0),(-1.0,0.0),(0.0,-1.0)] {
        let next = CGPoint(x: x+dx*r*0.8, y: y+dy*r)
        let corner = CGPoint(x: x+(dx+dy)*r*0.21, y: y+(dy-dx)*r*0.26)
        shape.curve(to: next, controlPoint1: corner, controlPoint2: corner)
    }
    shape.close()
    shape.lineJoinStyle = .round
    NSColor.white.withAlphaComponent(0.96).setStroke()
    shape.lineWidth = 6
    shape.stroke()
    gold.setFill()
    shape.fill()
    navy.setStroke()
    shape.lineWidth = 2.4
    shape.stroke()
}

struct QuotaWatch {
    private(set) var until = 0.0
    private var warned: [Int: (TimeInterval,Int)] = [:]
    private(set) var critical = false
    mutating func observe(_ s: Snapshot, at now: Double) {
        critical = false
        var low = false
        for (slot, value, reset) in [(0, s.five, s.resetFive), (1, s.week, s.resetWeek)] {
            guard let v = value else { continue }
            let tier = v <= 10 ? 2 : (v <= 20 ? 1 : 0)
            let old = warned[slot]
            if tier > 0 && (old?.0 != reset || tier > (old?.1 ?? 0)) { until = now + 8 }
            warned[slot] = (reset, tier)
            low = low || tier > 0
            critical = critical || tier == 2
        }
        if !low { until = 0 }
    }
}

final class PetView: NSView {
    static let canvas = NSRect(x: 0, y: 0, width: 224, height: 416)
    override var isFlipped: Bool { true }
    override var isOpaque: Bool { false }
    let animator = Animator()
    let bank: MotionBank
    var fast = true
    var gauges = true
    var hover = true
    var popup: (() -> NSMenu)?
    var moved: (() -> Void)?
    private(set) var snapshot = Snapshot()
    private var stars = [PetThread]()
    private var quota = QuotaWatch()
    private var time = 0.0
    private let start = ProcessInfo.processInfo.systemUptime
    var now: Double { ProcessInfo.processInfo.systemUptime - start }
    private var picture: NSImage?
    private var imageRect = NSRect(x: 16, y: 101, width: 192, height: 244)
    private var barRect = NSRect.zero
    private var targets = [(NSRect,PetThread)]()
    private var press: (mouse: NSPoint, origin: NSPoint, thread: PetThread?)?
    private var dragging = false
    private var pointer = NSPoint.zero
    private var current: PetFrame?
    private var previousPose = -1
    private var nextPulse = 0.0

    init(bank: MotionBank) {
        self.bank = bank
        super.init(frame: Self.canvas)
        animator.floorAt = { bank.floorAt($0) }
        setAccessibilityElement(true)
        setAccessibilityLabel("卡尔顿桌面伙伴")
    }
    required init?(coder: NSCoder) { fatalError() }

    func apply(_ next: Snapshot, at time: Double) {
        snapshot = next
        let visible = Set(next.stars.prefix(12).map(\.id))
        stars.removeAll { !visible.contains($0.id) }
        for item in next.stars.prefix(12) where !stars.contains(where: { $0.id == item.id }) {
            stars.append(item)
        }
        animator.tasks = next.tasks
        quota.observe(next, at: time)
        if let thread = next.completed.last {
            animator.celebrate(count: next.completed.count, thread: thread.id, at: time)
        }
        needsDisplay = true
    }

    private var alert: Int {
        if !snapshot.waiting.isEmpty { return 9 }
        if !snapshot.failures.isEmpty { return 10 }
        return time < quota.until ? 11 : 0
    }

    func tick(at t: Double, interactive: Bool = true) {
        let prior = alert
        time = t
        if interactive, let window = window {
            let mouse = NSEvent.mouseLocation
            let p = convert(window.convertPoint(fromScreen: mouse), from: nil)
            let local = CGPoint(x: (p.x-imageRect.minX)*192/imageRect.width,
                                y: (p.y-imageRect.minY)*244/imageRect.height)
            let free = hover && press == nil && NSEvent.pressedMouseButtons == 0
            animator.gaze = free && CGRect(x: 0, y: 30, width: 192, height: 202).contains(local) ? local : nil
            if free && mouse != pointer { animator.stroke(local, at: t) }
            pointer = mouse
            let pass = press == nil && !interactivePoint(p)
            if window.ignoresMouseEvents != pass { window.ignoresMouseEvents = pass }
        }
        animator.alert = alert
        let f = animator.frame(at: t)
        let pose = bank.pose(f.clip, f.t, fast: fast)
        let last = current
        current = f
        if pose.offset != previousPose || f.dx != last?.dx || f.dy != last?.dy || f.scale != last?.scale ||
           f.thread != last?.thread || prior != alert || (!stars.isEmpty && t >= nextPulse) {
            needsDisplay = true
            previousPose = pose.offset
            nextPulse = t + 1/30.0
        }
    }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.clear.setFill()
        dirtyRect.fill(using: .copy)
        guard let f = current else { return }
        let pose = bank.pose(f.clip, f.t, fast: fast)
        let r = NSRect(x: 112+f.dx-96*f.scale, y: 101+f.dy+Double(pose.foot)*(1-f.scale),
                       width: 192*f.scale, height: 244*f.scale)
        imageRect = r
        picture = try? bank.image(pose, red: f.clip == 11 && quota.critical)
        NSGraphicsContext.current?.imageInterpolation = .high
        picture?.draw(in: r, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
        targets.removeAll(keepingCapacity: true)
        if let id = f.thread, !pose.award.isEmpty {
            let box = pose.award.applying(CGAffineTransform(a: f.scale, b: 0, c: 0, d: f.scale,
                                                           tx: r.minX, ty: r.minY))
            targets.append((box.insetBy(dx: -3, dy: -3), PetThread(id: id, title: "")))
        }
        let top = r.minY + Double(pose.top)*f.scale
        let line = min(136, max(98, top-22))
        for (i, item) in stars.enumerated() {
            let row = i/6, n = min(6,stars.count-row*6)
            let x = Double(i%6) - Double(n-1)/2
            let phase = time*3.6 + Double(i)*1.67
            let p = CGPoint(x: 112+32*x, y: line-Double(row)*31+1.45*x*x+1.4*sin(phase))
            sparkle(p, radius: 9.6+cos(phase)*0.95)
            targets.append((NSRect(x: p.x-15, y: p.y-15, width: 30, height: 30), item))
        }
        if alert > 0 {
            let y = line - Double((stars.count+5)/6)*31
            let box = NSRect(x: 51, y: y-15, width: 122, height: 30)
            pill(box, navy)
            let item = alert == 9 ? snapshot.waiting.first : snapshot.failures.first
            let title = alert == 9 ? "等待授权 · \(snapshot.waiting.count)" :
                (alert == 10 ? "任务失败 · \(snapshot.failures.count)" : "额度不足 \(quota.critical ? "10%" : "20%")")
            label(title, CGPoint(x: 112, y: y), alert == 10 || (alert == 11 && quota.critical) ? rose : gold)
            if let thread = item { targets.append((box,thread)) }
        }
        drawGauges()
    }

    private func drawGauges() {
        barRect = .zero
        guard gauges else { return }
        var rows = [(String,Double,NSColor)]()
        if let v = snapshot.five { rows.append(("5小时",v,mint)) }
        if let v = snapshot.week { rows.append(("本周",v,violet)) }
        guard !rows.isEmpty else { return }
        barRect = NSRect(x: 10, y: 350, width: 204, height: 10+rows.count*25)
        pill(barRect, navy)
        for (i,row) in rows.enumerated() {
            let y = 367.5 + 25*Double(i)
            let v = max(0, min(100,row.1)), ink = v <= 10 ? rose : (v <= 20 ? gold : row.2)
            label(row.0, CGPoint(x: 43, y: y), .white)
            pill(NSRect(x: 68, y: y-4, width: 87, height: 8), .white.withAlphaComponent(0.18))
            if v > 0 { pill(NSRect(x: 68, y: y-4, width: max(2,v*0.87), height: 8), ink) }
            label("\(Int(v.rounded()))%", CGPoint(x: 181, y: y), ink)
        }
    }

    func thread(at p: NSPoint) -> PetThread? { targets.last { $0.0.contains(p) }?.1 }
    func interactivePoint(_ p: NSPoint) -> Bool {
        guard bounds.contains(p) else { return false }
        if thread(at: p) != nil || barRect.contains(p) { return true }
        if !imageRect.contains(p) { return false }
        return picture?.hitTest(NSRect(x: p.x-2, y: p.y-2, width: 4, height: 4),
                                withDestinationRect: imageRect, context: nil, hints: nil, flipped: true) ?? false
    }
    static func open(_ thread: PetThread) {
        guard let url = thread.url, NSWorkspace.shared.open(url) else { NSSound.beep(); return }
    }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func rightMouseDown(with event: NSEvent) {
        if let m = popup?() { NSMenu.popUpContextMenu(m, with: event, for: self) }
    }
    override func mouseDown(with event: NSEvent) {
        guard let window = window else { return }
        let p = convert(event.locationInWindow, from: nil)
        press = (NSEvent.mouseLocation, window.frame.origin, thread(at: p))
    }
    override func mouseDragged(with event: NSEvent) {
        guard let down = press else { return }
        let mouse = NSEvent.mouseLocation
        let dx = mouse.x-down.mouse.x, dy = mouse.y-down.mouse.y
        if !dragging && hypot(dx,dy) >= 3 {
            dragging = true
            animator.beginDrag(at: now)
        }
        if dragging { window?.setFrameOrigin(NSPoint(x: down.origin.x+dx, y: down.origin.y+dy)) }
    }
    override func mouseUp(with event: NSEvent) {
        guard let down = press else { return }
        press = nil
        if dragging {
            dragging = false
            animator.endDrag(at: now)
            moved?()
        } else if let item = down.thread {
            Self.open(item)
        } else {
            animator.tap(double: event.clickCount >= 2, at: now)
        }
    }
}

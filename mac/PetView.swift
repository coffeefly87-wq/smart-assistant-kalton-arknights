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
    static let canvas = Overlay.canvas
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
    private var layout = Overlay()
    private let start = ProcessInfo.processInfo.systemUptime
    var now: Double { ProcessInfo.processInfo.systemUptime - start }
    private var picture: NSImage?
    private var imageRect = NSRect(x: 28, y: 205, width: 192, height: 244)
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
    func setScale(_ scale: Double) {
        layout.resize(scale)
        needsDisplay = true
    }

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

    private let napPixels = NSRect(x: 25, y: 268, width: 198, height: 184)
    private let napStars = NSRect(x: 0, y: 0, width: 248, height: 267)
    func tick(at t: Double, interactive: Bool = true, sample: PetFrame? = nil) {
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
        let f = sample ?? animator.frame(at: t)
        let pose = bank.pose(f.clip, f.t, fast: fast)
        let oldY = layout.line
        let head = Overlay.base + f.dy + Double(pose.foot)*(1-f.scale) + Double(pose.top)*f.scale
        layout.advance(head: head, at: t)
        let last = current
        current = f
        let changed = pose.offset != previousPose || f.dx != last?.dx || f.dy != last?.dy ||
                      f.scale != last?.scale || f.thread != last?.thread
        let header = prior != alert || (oldY != layout.line && (!stars.isEmpty || alert > 0))
        let pulse = !stars.isEmpty && t >= nextPulse
        if pulse { nextPulse = t + 1/30.0 - 1e-7 }
        // All breathing frames are below the star band. Only these stable
        // poses can use the two dirty rectangles; transitions repaint fully.
        if f.clip == 1 && last?.clip == 1 && f.dy == 0 && last?.dy == 0 && !header {
            if changed { setNeedsDisplay(napPixels) }
            if pulse { setNeedsDisplay(napStars) }
        } else if changed || header || pulse {
            needsDisplay = true
        }
        previousPose = pose.offset
    }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.clear.setFill()
        dirtyRect.fill(using: .copy)
        guard let f = current else { return }
        let pose = bank.pose(f.clip, f.t, fast: fast)
        let r = NSRect(x: Overlay.center+f.dx-96*f.scale, y: Overlay.base+f.dy+Double(pose.foot)*(1-f.scale),
                       width: 192*f.scale, height: 244*f.scale)
        if f.clip != 1 || needsToDraw(napPixels) {
            imageRect = r
            picture = try? bank.image(pose, red: f.clip == 11 && quota.critical)
            NSGraphicsContext.current?.imageInterpolation = .high
            picture?.draw(in: r, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
        }
        if needsToDraw(NSRect(x:0,y:453,width:248,height:67)) { drawGauges() }
        if f.clip == 1 && !needsToDraw(napStars) { return }
        targets.removeAll(keepingCapacity: true)
        if let id = f.thread, !pose.award.isEmpty {
            let box = pose.award.applying(CGAffineTransform(a: f.scale, b: 0, c: 0, d: f.scale,
                                                           tx: r.minX, ty: r.minY))
            targets.append((box.insetBy(dx: -3, dy: -3), PetThread(id: id, title: "")))
        }
        for (i, item) in stars.enumerated() {
            let phase = time*3.6 + Double(i)*1.67
            let p = layout.star(i, count: stars.count, at: time)
            sparkle(p, radius: 9.6+cos(phase)*0.95)
            let side = layout.target
            targets.append((NSRect(x: p.x-side/2, y: p.y-side/2, width: side, height: side), item))
        }
        if alert > 0 {
            let item = alert == 9 ? snapshot.waiting.first : snapshot.failures.first
            let title = alert == 9 ? "等待授权 · \(snapshot.waiting.count)" :
                (alert == 10 ? "任务失败 · \(snapshot.failures.count)" : "额度剩余≤\(quota.critical ? 10 : 20)%")
            let font = NSFont.monospacedDigitSystemFont(ofSize: layout.font, weight: .semibold)
            let width = (title as NSString).size(withAttributes: [.font: font]).width
            let box = layout.badge(stars.count, width: width)
            pill(box, navy)
            label(title, CGPoint(x: box.midX, y: box.midY),
                  alert == 10 || (alert == 11 && quota.critical) ? rose : gold, size: layout.font)
            if let thread = item { targets.append((box,thread)) }
        }
    }

    private func drawGauges() {
        barRect = .zero
        guard gauges else { return }
        var rows = [(String,Double,NSColor)]()
        if let v = snapshot.five { rows.append(("5小时",v,mint)) }
        if let v = snapshot.week { rows.append(("本周",v,violet)) }
        guard !rows.isEmpty else { return }
        barRect = layout.panel(rows.count)
        navy.setFill()
        NSBezierPath(roundedRect: barRect, xRadius: 13, yRadius: 13).fill()
        for (i,row) in rows.enumerated() {
            let y = barRect.minY + 17.5 + 25*Double(i)
            let v = max(0, min(100,row.1)), ink = v <= 10 ? rose : (v <= 20 ? gold : row.2)
            label(row.0, CGPoint(x: 52, y: y), .white, size: layout.font)
            pill(NSRect(x: 81, y: y-4, width: 87, height: 8), .white.withAlphaComponent(0.18))
            if v > 0 { pill(NSRect(x: 81, y: y-4, width: max(2,v*0.87), height: 8), ink) }
            label("\(Int(v.rounded()))%", CGPoint(x: 197, y: y), ink, size: layout.font)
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
        let item = thread(at:p)
        press = (NSEvent.mouseLocation, window.frame.origin, item)
        if item == nil { animator.touchDown(at: now) }
    }
    override func mouseDragged(with event: NSEvent) {
        guard let down = press else { return }
        let mouse = NSEvent.mouseLocation
        let dx = mouse.x-down.mouse.x, dy = mouse.y-down.mouse.y
        if !dragging && hypot(dx,dy) >= 3 {
            dragging = true
            animator.beginDrag(at: now)
        }
        if dragging {
            animator.drag(to: mouse, at: now)
            window?.setFrameOrigin(NSPoint(x: down.origin.x+dx, y: down.origin.y+dy))
        }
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

import AppKit
import QuartzCore

private final class MenuAction: NSObject {
    let performAction: () -> Void
    init(_ closure: @escaping () -> Void) { performAction = closure }
    @objc func invoke(_ sender: NSMenuItem) { performAction() }
}

private extension NSMenu {
    @discardableResult func entry(_ title: String, checked: Bool = false,
                                  action: (() -> Void)? = nil) -> NSMenuItem {
        let i = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        if let action = action {
            let a = MenuAction(action)
            i.representedObject = a
            i.target = a
            i.action = #selector(MenuAction.invoke(_:))
        }
        if checked { i.state = .on }
        addItem(i)
        return i
    }
}

private func showMessage(_ title: String, _ details: String) {
    let sheet = NSAlert()
    sheet.messageText = title
    sheet.informativeText = details
    sheet.addButton(withTitle: "好")
    sheet.runModal()
}

@main
private struct Kalton {
    @MainActor static func main() throws {
        if CommandLine.arguments.dropFirst().first == "--notice" { Meter.notice(); return }
        if CommandLine.arguments.dropFirst().first == "--watch" { Follow.watch(); return }
        let verify = CommandLine.arguments.dropFirst().first == "--check"
        if !verify {
            let lock = FileManager.default.temporaryDirectory.appendingPathComponent("io.github.coffeefly87-wq.kalton.lock")
            let fd = Darwin.open(lock.path, O_RDWR | O_CREAT | O_NOFOLLOW | O_CLOEXEC, 0o600)
            guard fd >= 0, flock(fd, LOCK_EX | LOCK_NB) == 0 else { return }
            // This descriptor remains open for the lifetime of the UI process.
        }
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        do {
            let bank = try MotionBank(directory: Bundle.main.resourceURL!)
            let desktop = Desktop(bank: bank)
            if verify {
                app.finishLaunching()
                for size in [1.0, 0.65, 0.8] {
                    let test = size == 1 ? desktop : Desktop(bank: bank)
                    try test.check(scale: size)
                }
                return
            }
            app.delegate = desktop
            withExtendedLifetime(desktop) { app.run() }
        } catch {
            if verify { throw error }
            showMessage("卡尔顿启动失败", error.localizedDescription)
        }
    }
}

// All SQLite and session reads stay off the display thread. Only value
// snapshots cross the actor boundary, never the mutable log cursors.
private actor Feed {
    private let meter = Meter()
    func poll() -> Snapshot { meter.poll() }
}

@MainActor
private final class Desktop: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private let pet: PetView
    private let panel = NSPanel(contentRect: PetView.canvas, styleMask: [.borderless, .nonactivatingPanel],
                                backing: .buffered, defer: false)
    private let prefs = UserDefaults.standard
    private let feed = Feed()
    private var status: NSStatusItem?
    private var timer: Timer?
    private var displayClock: AnyObject?
    private var size = 1.0

    init(bank: MotionBank) {
        pet = PetView(bank: bank)
        super.init()
        panel.isReleasedWhenClosed = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.isOpaque = false
        panel.hidesOnDeactivate = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.contentView = pet
        panel.title = "卡尔顿"
        pet.popup = { [weak self] in
            let m = NSMenu()
            self?.fill(m)
            return m
        }
        pet.moved = { [weak self] in self?.savePosition() }
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        prefs.register(defaults: ["scale": 1.0,"top": true,"gauges": true,"fast": true,"hover": true])
        size = min(1.6,max(0.6,prefs.double(forKey: "scale")))
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        status = item
        item.button?.image = NSImage(systemSymbolName: "sparkles", accessibilityDescription: "卡尔顿")
        item.button?.toolTip = "卡尔顿"
        let m = NSMenu()
        m.delegate = self
        item.menu = m
        place(reset: false)
        applyOptions()
        panel.orderFrontRegardless()
        Follow.onClose { NSApp.terminate(nil) }
        readFeed()
    }

    func applicationDidChangeScreenParameters(_ notification: Notification) {
        place(reset: false)
        startClock()
    }

    private func readFeed() {
        Task { [weak self] in
            guard let self = self else { return }
            let value = await self.feed.poll()
            self.pet.apply(value, at: self.pet.now)
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.85) { [weak self] in self?.readFeed() }
        }
    }

    private func place(reset: Bool) {
        guard let main = NSScreen.main else { return }
        let dim = NSSize(width: ceil(PetView.canvas.width*size), height: ceil(PetView.canvas.height*size))
        var point = CGPoint(x: main.visibleFrame.maxX-dim.width-18, y: main.visibleFrame.minY+14)
        if !reset, let pos = prefs.string(forKey: "position") {
            let old = NSPointFromString(pos)
            if let screen = NSScreen.screens.first(where: { $0.visibleFrame.contains(old) }) {
                let rect = screen.visibleFrame
                point.x = min(rect.maxX-dim.width,max(rect.minX,old.x-dim.width/2))
                point.y = min(rect.maxY-dim.height,max(rect.minY,old.y-dim.height/2))
            }
        }
        panel.setFrame(NSRect(origin: point,size: dim), display: false)
        pet.frame = NSRect(origin: .zero, size: dim)
        pet.bounds = PetView.canvas
        pet.setScale(size)
        savePosition()
    }
    private func savePosition() {
        prefs.set(NSStringFromPoint(NSPoint(x: panel.frame.midX, y: panel.frame.midY)), forKey: "position")
    }

    private func applyOptions() {
        panel.level = prefs.bool(forKey:"top") ? .floating : .normal
        pet.fast = prefs.bool(forKey:"fast")
        pet.gauges = prefs.bool(forKey:"gauges")
        pet.animator.focus = prefs.bool(forKey:"focus")
        pet.hover = prefs.bool(forKey:"hover")
        pet.needsDisplay = true
        startClock()
    }

    private func startClock() {
        timer?.invalidate()
        if #available(macOS 14.0, *) {
            (displayClock as? CADisplayLink)?.invalidate()
            if pet.fast {
                let link = pet.displayLink(target: self, selector: #selector(redraw(_:)))
                link.add(to: .main, forMode: .common)
                displayClock = link
                return
            }
        }
        let hz = pet.fast ? min(144,max(60,panel.screen?.maximumFramesPerSecond ?? 60)) : 24
        let t = Timer(timeInterval: 1.0/Double(hz), target: self, selector: #selector(redraw(_:)),
                      userInfo: nil, repeats: true)
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    @objc private func redraw(_ source: AnyObject) { pet.tick(at: pet.now) }

    func menuNeedsUpdate(_ menu: NSMenu) { fill(menu) }
    private func fill(_ menu: NSMenu) {
        menu.removeAllItems()
        let s = pet.snapshot
        let activity = s.available ? "\(s.tasks)个任务运行中 · \(s.stars.count)个未读" : "等待Codex桌面数据"
        menu.entry("卡尔顿 · \(pet.animator.mood)")
        menu.entry(activity)
        for (group,threads) in [("等待授权",s.waiting),("任务失败",s.failures),("未读会话",s.stars)] where !threads.isEmpty {
            let sub = NSMenu()
            for thread in threads {
                let title = thread.title.isEmpty ? String(thread.id.prefix(8)) : String(thread.title.prefix(42))
                sub.entry(title) { PetView.open(thread) }
            }
            menu.entry("\(group)（\(threads.count)）").submenu = sub
        }
        menu.addItem(.separator())
        let previews = NSMenu()
        for (id, name) in [(0,"旋转"),(1,"打盹"),(2,"点头"),(3,"轻跳"),(4,"任务完成"),(5,"摇摆"),
                           (6,"歪头"),(8,"爱心"),(9,"等待授权"),(10,"任务失败"),(11,"额度预警"),
                           (12,"做梦"),(13,"双人旋转"),(18,"抚摸"),(20,"眨眼"),(21,"连续跳跃"),
                           (22,"打呵欠"),(23,"熟睡"),(24,"专注阅读"),(-1,"恢复实时动作")] {
            previews.entry(name) { [weak self] in
                if let pet = self?.pet { pet.animator.preview(id, at: pet.now) }
            }
        }
        menu.entry("预览动作").submenu = previews
        for (key,name) in [("focus","专注模式"),("hover","视线跟随与抚摸"),("gauges","显示剩余额度"),
                           ("top","保持置顶"),("fast","高帧率")] {
            menu.entry(name, checked: prefs.bool(forKey:key)) { [weak self] in
                guard let self = self else { return }
                self.prefs.set(!self.prefs.bool(forKey:key), forKey:key)
                self.applyOptions()
            }
        }
        let sizes = NSMenu()
        for n in [65,80,100,125,150] {
            sizes.entry("\(n)%", checked: abs(Double(n)-100*size) < 0.1) { [weak self] in
                guard let self = self else { return }
                self.size = Double(n)/100
                self.prefs.set(self.size, forKey: "scale")
                self.place(reset:false)
            }
        }
        menu.entry("显示大小").submenu = sizes
        menu.entry("回到主屏幕右下角") { [weak self] in
            self?.place(reset:true)
            self?.panel.orderFrontRegardless()
        }
        menu.addItem(.separator())
        menu.entry("随Codex启动和退出", checked: Follow.enabled) {
            do {
                try Follow.setEnabled(!Follow.enabled)
                if Follow.requiresApproval {
                    showMessage("等候系统批准","请在系统设置的“通用 → 登录项”中允许卡尔顿在后台运行。")
                }
            } catch {
                showMessage("自动联动设置失败","请先将Kalton.app移到“应用程序”文件夹再试。\n\(error.localizedDescription)")
            }
        }
        menu.entry("退出卡尔顿") { NSApp.terminate(nil) }
    }

    // Exercise the actual AppKit drawing, geometry and menu without reading a
    // user's Codex state, registering a login item or opening any deep links.
    func check(scale: Double) throws {
        let dim = NSSize(width: ceil(PetView.canvas.width*scale), height: ceil(PetView.canvas.height*scale))
        panel.setContentSize(dim)
        pet.frame = NSRect(origin: .zero, size: dim)
        pet.bounds = PetView.canvas
        pet.setScale(scale)
        let suffix = scale == 1 ? "" : "-\(Int(100*scale))"
        panel.orderFrontRegardless()
        let a = PetThread(id: UUID().uuidString, title: "A")
        let b = PetThread(id: UUID().uuidString, title: "B")
        var s = Snapshot(stars: [a,b], five: 76, week: 51, available: true)
        pet.apply(s, at: 0)
        var t = 0.0
        func sample(_ name: String, _ seconds: Double, forced: PetFrame? = nil) throws {
            for _ in 0..<Int(seconds*120) {
                t += 1/120.0
                pet.tick(at: t, interactive: false, sample: forced)
            }
            let rect = pet.bounds
            guard let rep = pet.bitmapImageRepForCachingDisplay(in: rect) else { throw MotionError.pixels }
            pet.cacheDisplay(in: rect, to: rep)
            guard let data = rep.representation(using: .png, properties: [:]), data.count > 4000 else {
                throw MotionError.pixels
            }
            if CommandLine.arguments.count == 3 {
                let dir = URL(fileURLWithPath: CommandLine.arguments[2])
                try data.write(to: dir.appendingPathComponent("\(name)\(suffix).png"))
            }
        }
        try sample("nap", 0.6)
        precondition(pet.interactivePoint(CGPoint(x:124,y:356)))
        precondition((185...255).contains { pet.thread(at: CGPoint(x:108, y:$0)) == a })
        precondition(pet.interactivePoint(CGPoint(x:124,y:470)))
        precondition(!pet.interactivePoint(.zero))
        s.five = nil
        s.waiting = [b]
        pet.apply(s,at:t)
        try sample("notice", 1.06)
        precondition(!pet.interactivePoint(CGPoint(x:124,y:470)))
        precondition((150...214).contains { pet.thread(at: CGPoint(x:124, y:$0)) == b })
        s.waiting = []
        s.tasks = 3
        pet.apply(s,at:t)
        try sample("busy", 1.25)
        pet.animator.preview(8, at:t)
        try sample("heart", 1.15)
        s.stars = (0..<12).map { PetThread(id: UUID().uuidString, title: String($0)) }
        s.waiting = s.stars
        s.five = 100
        s.week = 100
        pet.apply(s,at:t)
        try sample("crowded", 1.8)
        precondition(pet.interactivePoint(CGPoint(x:124, y:505)))
        for id in [0,21] {
            let strip = pet.bank.clips[id]
            let k = strip.indices.min { strip[$0].top < strip[$1].top }!
            let peak = PetFrame(clip:id, t:Double(k)/Double(strip.count), dx:0, dy:0, scale:1, thread:nil)
            try sample("peak\(id)", 0.42, forced: peak)
            let expected = Set(s.stars.map(\.id))
            var reached = Set<String>()
            for y in stride(from: 2, through: 260, by: 5) {
                for x in stride(from: 2, through: 246, by: 5) {
                    if let item = pet.thread(at: CGPoint(x:x,y:y)) { reached.insert(item.id) }
                }
            }
            precondition(expected == reached)
        }
        print("PASS real AppKit size \(dim), 12 clickable stars, 2-digit badge, spin and hop peaks")
        let menu = NSMenu()
        fill(menu)
        precondition(menu.items.count >= 12)
        print("PASS AppKit drawing, star and alert targets, two and one quota rows, menus")
        panel.orderOut(nil)
    }
}

import AppKit
import ServiceManagement

// A session belongs to the GUI process, not a particular window. Tracking the
// host PIDs also distinguishes a full restart from adding a second window.
struct FollowSession {
    enum Action: Equatable { case none, launch, close }
    private var hosts = Set<Int32>()
    private var armed: Bool
    private var missingSince: TimeInterval?

    init(launchedByWatcher: Bool = false) {
        // Codex can quit while Launch Services is still opening Kalton.
        armed = launchedByWatcher
    }

    static func isCodex(id: String?, appName: String?, regular: Bool) -> Bool {
        guard regular, let name = appName, name.lowercased().hasSuffix(".app") else { return false }
        if let id = id, !id.isEmpty { return id.lowercased() == "com.openai.codex" }
        return name.lowercased() == "codex.app"
    }

    mutating func update(enabled: Bool, running: Set<Int32>,
                         petVisible: Bool, time: TimeInterval) -> Action {
        guard enabled else {
            self = FollowSession()
            return .none
        }
        if !running.isEmpty {
            let entering = hosts.isDisjoint(with: running)
            hosts = running
            armed = true
            missingSince = nil
            // A missing pet in an existing session means the user quit it.
            return entering && !petVisible ? .launch : .none
        }
        guard armed else { return .none }
        guard let since = missingSince else {
            missingSince = time
            return .none
        }
        guard time - since >= 1.2 else { return .none }
        self = FollowSession()
        return petVisible ? .close : .none
    }

    var settling: Bool { missingSince != nil }
}

final class Follow {
    private static let service = SMAppService.agent(
        plistName: "io.github.coffeefly87-wq.kalton.watch.plist")
    private static var monitor: Follow?
    static var requiresApproval: Bool { service.status == .requiresApproval }
    static var enabled: Bool { service.status == .enabled || requiresApproval }

    static func setEnabled(_ value: Bool) throws {
        if value && !enabled {
            try service.register()
        } else if !value && enabled {
            try service.unregister()
        }
        monitor?.refresh()
    }

    // Each process observes Codex independently. The foreground pet closes
    // itself, so there is no cross-process quit command or Automation prompt.
    static func onClose(_ action: @escaping () -> Void) {
        monitor = Follow(close: action)
        monitor?.refresh()
    }

    static func watch() {
        // Called before creating NSApplication or taking the UI instance lock.
        monitor = Follow(close: nil)
        monitor?.refresh()
        // Keep the CLI-mode run loop alive even before the first Workspace
        // notification and recheck registration after background approval.
        let heartbeat = Timer(timeInterval: 30, repeats: true) { _ in Follow.monitor?.refresh() }
        heartbeat.tolerance = 5
        RunLoop.main.add(heartbeat, forMode: .common)
        RunLoop.main.run()
    }

    private let close: (() -> Void)?
    private var session: FollowSession
    private var observation: NSKeyValueObservation?
    private var settling = false
    private var launching = false
    private var retryCount = 0

    private init(close: (() -> Void)?) {
        self.close = close
        session = FollowSession(launchedByWatcher:
            close != nil && CommandLine.arguments.contains("--follow-session"))
        observation = NSWorkspace.shared.observe(\.runningApplications, options: [.new]) {
            [weak self] _, _ in
            DispatchQueue.main.async { self?.refresh() }
        }
    }

    private func refresh() {
        guard Thread.isMainThread else {
            DispatchQueue.main.async { [weak self] in self?.refresh() }
            return
        }
        let applications = NSWorkspace.shared.runningApplications
        var running = Set<Int32>()
        var petVisible = close != nil
        for app in applications where !app.isTerminated {
            if FollowSession.isCodex(id: app.bundleIdentifier,
                                      appName: app.bundleURL?.lastPathComponent,
                                      regular: app.activationPolicy == .regular) {
                running.insert(app.processIdentifier)
            }
            if app.processIdentifier != ProcessInfo.processInfo.processIdentifier,
               app.bundleIdentifier == Bundle.main.bundleIdentifier,
               app.bundleURL == Bundle.main.bundleURL {
                petVisible = true
            }
        }
        let action = session.update(enabled: Self.service.status == .enabled,
                                    running: running, petVisible: petVisible,
                                    time: ProcessInfo.processInfo.systemUptime)
        if session.settling && !settling {
            settling = true
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.25) { [weak self] in
                self?.settling = false
                self?.refresh()
            }
        }
        switch action {
        case .close:
            close?()
        case .launch:
            if close == nil && !launching { launch() }
        case .none:
            break
        }
    }

    private func launch() {
        let config = NSWorkspace.OpenConfiguration()
        config.activates = false
        config.addsToRecentItems = false
        config.allowsRunningApplicationSubstitution = false
        config.createsNewApplicationInstance = true
        config.arguments = ["--follow-session"]
        launching = true
        NSWorkspace.shared.openApplication(at: Bundle.main.bundleURL, configuration: config) {
            [weak self] app, error in
            let failed = app == nil || error != nil
            DispatchQueue.main.async {
                guard let self = self else { return }
                self.launching = false
                guard failed && self.retryCount < 2 else {
                    self.retryCount = 0
                    return
                }
                // A failed Launch Services request has no UI instance to quit.
                self.retryCount += 1
                self.session = FollowSession()
                DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [weak self] in
                    self?.refresh()
                }
            }
        }
    }
}

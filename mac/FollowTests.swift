import Foundation

// No SMAppService calls. All process snapshots and clock readings are synthetic.
func testFollow() throws {
    typealias State = FollowSession
    precondition(State.isCodex(id: "com.openai.codex", appName: "Codex.app", regular: true))
    precondition(State.isCodex(id: "com.openai.codex", appName: "Codex 2.app", regular: true))
    precondition(State.isCodex(id: nil, appName: "Codex.app", regular: true))
    precondition(!State.isCodex(id: "com.openai.chat", appName: "ChatGPT.app", regular: true))
    precondition(!State.isCodex(id: "com.openai.chat", appName: "Codex.app", regular: true))
    precondition(!State.isCodex(id: "com.openai.codex.helper", appName: "Codex Helper.app", regular: true))
    precondition(!State.isCodex(id: nil, appName: "codex", regular: true))
    precondition(!State.isCodex(id: "com.openai.codex", appName: "Codex.app", regular: false))

    var state = State()
    func step(_ t: Double, _ pids: Set<Int32>, _ visible: Bool, _ expected: State.Action,
              enabled: Bool = true) {
        let result = state.update(enabled: enabled, running: pids, petVisible: visible, time: t)
        precondition(result == expected, "Follow session at \(t) returned \(result)")
    }
    step(0, [], true, .none)
    step(1, [1], false, .none, enabled: false)
    step(2, [1], false, .launch)
    step(3, [1], true, .none)
    step(4, [1], false, .none) // manual exit
    step(5, [1,2], false, .none)
    step(6, [2], false, .none)
    step(7, [], false, .none)
    precondition(state.settling)
    step(7.6, [2], false, .none)
    precondition(!state.settling)
    step(8, [3], false, .launch) // rapid restart
    step(9, [], true, .none)
    step(9.8, [], true, .none)
    step(10.3, [], true, .close)
    step(12, [], true, .none)
    step(13, [4], true, .none)
    step(14, [], true, .none)
    step(16, [], true, .none, enabled: false)
    step(17, [], true, .none)
    state = State(launchedByWatcher: true)
    step(18, [], true, .none)
    step(19.3, [], true, .close)
    print("PASS follow: GUI identity, start, manual exit, restart, grace period and disable")
}

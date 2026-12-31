import Foundation
import SQLite3

/// Exercises the actual SQLite reader and JSONL cursor without touching a
/// developer's CODEX_HOME, account or notification directory.
func testMeter() throws {
    let fm = FileManager.default
    let root = fm.temporaryDirectory.appendingPathComponent("Kalton-meter-" + UUID().uuidString)
    let sessions = root.appendingPathComponent("sessions")
    let notices = root.appendingPathComponent("Notices")
    try fm.createDirectory(at: sessions, withIntermediateDirectories: true)
    defer { try? fm.removeItem(at: root) }
    let base: TimeInterval = 1_800_000_000
    var now = base
    let meter = Meter(home: root, notices: notices, clock: { now })
    precondition(!meter.poll().available, "missing database")
    let dbURL = root.appendingPathComponent("state_5.sqlite")
    var db: OpaquePointer?
    let opened = sqlite3_open(dbURL.path, &db)
    defer { if let db = db { sqlite3_close(db) } }
    precondition(opened == SQLITE_OK)
    func sql(_ query: String) {
        let rc = sqlite3_exec(db, query, nil, nil, nil)
        precondition(rc == SQLITE_OK, "bad test fixture")
    }
    sql("""
        CREATE TABLE threads(id,rollout_path,updated_at,archived,originator,thread_source,
                             creator_account_id,updated_at_ms,name,title);
        CREATE TABLE thread_read_receipts(thread_id,first_unread_turn);
    """)
    let id = UUID().uuidString.lowercased()
    let turn = UUID().uuidString.lowercased()
    let second = UUID().uuidString.lowercased()
    let secondTurn = UUID().uuidString.lowercased()
    let log = sessions.appendingPathComponent("测试 one.jsonl")
    let other = sessions.appendingPathComponent("second.jsonl")
    func insert(_ uuid: String, _ file: URL, _ seconds: Int, account: String = "current",
                origin: String = "Codex Desktop", source: String = "user", archived: Int = 0) {
        let path = file.path.replacingOccurrences(of: "'", with: "''")
        sql("""
            INSERT INTO threads VALUES ('\(uuid)','\(path)',\(seconds),\(archived),
                '\(origin)','\(source)','\(account)',\(seconds * 1000),'','  Test    会话  ');
            INSERT INTO thread_read_receipts VALUES ('\(uuid)','unread');
        """)
    }
    insert(id, log, Int(base))
    insert(second, other, Int(base-1))
    insert(UUID().uuidString, log, Int(base-2), account: "old")
    insert(UUID().uuidString, log, Int(base-3), source: "subagent")
    insert(UUID().uuidString, log, Int(base-4), archived: 1)
    insert(UUID().uuidString, log, Int(base-5), origin: "cli")
    insert("file:///bad", log, Int(base-6))
    let stamp = ISO8601DateFormatter()
    func event(_ type: String, _ delta: Double, _ values: [String: Any] = [:]) throws -> Data {
        var payload = values
        payload["type"] = type
        let t = stamp.string(from: Date(timeIntervalSince1970: base + delta))
        let message: [String: Any] = ["timestamp": t, "type": "event_msg", "payload": payload]
        var line = try JSONSerialization.data(withJSONObject: message)
        line.append(10)
        return line
    }
    func append(_ bytes: Data, to url: URL) throws {
        let file = try FileHandle(forWritingTo: url)
        defer { try? file.close() }
        try file.seekToEnd()
        try file.write(contentsOf: bytes)
    }
    try event("task_started", -8, ["turn_id": turn]).write(to: log)
    try event("task_started", -9, ["turn_id": secondTurn]).write(to: other)
    try append(event("task_complete", -6), to: other)
    let five: [String: Any] = ["used_percent": 21.5, "window_minutes": 300, "resets_at": base + 60]
    let week: [String: Any] = ["used_percent": 64, "window_minutes": 10080, "resets_at": base + 7200]
    let limits: [String: Any] = ["limit_id": "codex", "primary": five, "secondary": week]
    try append(event("token_count", -5, ["rate_limits": limits]), to: log)
    var shot = meter.poll()
    precondition(shot.available && shot.tasks == 1 && shot.completed.isEmpty, "history cannot earn a new star")
    precondition(shot.stars.map { $0.id } == [id, second], "filter accounts, agents and bad IDs")
    precondition(shot.stars[0].title == "Test 会话")
    precondition(shot.stars[0].url?.absoluteString == "codex://threads/" + id)
    precondition(PetThread(id: "../bad", title: "").url == nil)
    precondition(shot.five == 78.5 && shot.week == 36 && shot.resetFive == base + 60)
    sql("UPDATE thread_read_receipts SET first_unread_turn=NULL WHERE thread_id='\(id)'")
    func notice(_ key: String, _ type: String, _ time: TimeInterval) throws {
        let value: [String: Any] = [
            "hook_event_name": type, "session_id": id, "turn_id": key, "tool_name": "Bash",
            "tool_input": ["command": "PRIVATE"]
        ]
        try Meter.writeNotice(JSONSerialization.data(withJSONObject: value), directory: notices, at: time)
    }
    try notice(turn, "PreToolUse", base)
    precondition(!fm.fileExists(atPath: notices.path))
    try notice(secondTurn, "PermissionRequest", base)
    precondition(meter.poll().waiting.isEmpty)
    try notice(turn, "PermissionRequest", base)
    let marker = try String(contentsOf: notices.appendingPathComponent(id + ".wait"), encoding: .utf8)
    precondition(!marker.contains("PRIVATE") && marker.hasSuffix("|CommandExecution"))
    shot = meter.poll()
    precondition(shot.tasks == 0 && shot.waiting.first?.id == id && shot.stars.count == 1)
    now = base + 10
    try append(event("item_completed", 1, ["item": ["type": "CommandExecution", "status": "failed"]]), to: log)
    shot = meter.poll()
    precondition(shot.tasks == 1 && shot.waiting.isEmpty && shot.failures.isEmpty)
    try append(event("permission_request", 2), to: log)
    precondition(meter.poll().waiting.count == 1)
    try append(event("permission_response", 3), to: log)
    try append(event("task_complete", 4, ["turn_id": secondTurn]), to: log)
    precondition(meter.poll().tasks == 1, "a stale result cannot end the active turn")
    let failure = try event("task_complete", 5, ["error": ["message": "synthetic"]])
    try append(Data(failure.dropLast()), to: log)
    precondition(meter.poll().tasks == 1, "ignore a partial line")
    try append(Data([10]), to: log)
    shot = meter.poll()
    precondition(shot.failures.first?.id == id && shot.tasks == 0 && shot.completed.isEmpty)
    try append(event("task_started", 6), to: log)
    try append(event("turn_aborted", 7), to: log)
    shot = meter.poll()
    precondition(shot.tasks == 0 && shot.completed.isEmpty && shot.failures.isEmpty)
    try append(event("task_started", 8), to: log)
    try append(event("task_started", 8), to: other)
    precondition(meter.poll().tasks == 2)
    try append(event("task_complete", 10, ["error": NSNull()]), to: log)
    try append(event("task_complete", 9), to: other)
    shot = meter.poll()
    precondition(shot.completed.map { $0.id } == [second, id] && shot.tasks == 0)
    precondition(meter.poll().completed.isEmpty, "each completion is delivered once")
    let compacted = try Data(contentsOf: log)
    try compacted.write(to: log, options: .atomic)
    precondition(meter.poll().completed.isEmpty, "a rewritten log must not replay its old reward")
    now = base + 61
    shot = meter.poll()
    precondition(shot.five == nil && shot.week == 36)
    let weekly: [String: Any] = ["limit_id": "codex", "primary": week]
    try append(event("token_count", 60, ["rate_limits": weekly]), to: other)
    shot = meter.poll()
    precondition(shot.five == nil && shot.resetFive == 0 && shot.week == 36)
    try event("task_started", 61).write(to: log, options: .atomic)
    precondition(meter.poll().tasks == 1, "replaced rollout")
    let external = root.appendingPathComponent("outside.jsonl")
    try event("task_started", 61).write(to: external)
    try fm.removeItem(at: log)
    try fm.createSymbolicLink(at: log, withDestinationURL: external)
    precondition(meter.poll().tasks == 0, "ignore paths outside sessions")
    sql("DROP TABLE thread_read_receipts")
    shot = meter.poll()
    precondition(shot.available && shot.stars.isEmpty, "older state without read receipts")
    print("PASS meter: SQLite, JSONL, approval, failures, stars, quotas and path boundaries")
}

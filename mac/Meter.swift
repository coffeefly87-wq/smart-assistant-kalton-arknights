import Foundation
import SQLite3

private typealias MeterObject = [String: Any]

private func meterID(_ text: String) -> String? {
    guard let uuid = UUID(uuidString: text),
          uuid.uuidString.lowercased() == text.lowercased(),
          uuid.uuidString != "00000000-0000-0000-0000-000000000000" else { return nil }
    return uuid.uuidString.lowercased()
}

struct PetThread: Hashable {
    let id: String
    let title: String
    var time: TimeInterval = 0
    var url: URL? {
        guard let value = meterID(id) else { return nil }
        return URL(string: "codex://threads/" + value)
    }
}

struct Snapshot {
    var tasks = 0
    var stars: [PetThread] = []
    var waiting: [PetThread] = []
    var failures: [PetThread] = []
    var completed: [PetThread] = []
    var five: Double?
    var week: Double?
    var resetFive: TimeInterval = 0
    var resetWeek: TimeInterval = 0
    var available = false
}

private struct MeterRow {
    let thread: PetThread
    let path: String
    let updated: TimeInterval
    let unread: Bool
}

private enum MeterStore {
    private static func text(_ stmt: OpaquePointer, _ column: Int32) -> String {
        guard let raw = sqlite3_column_text(stmt, column) else { return "" }
        return String(cString: raw)
    }

    private static func columns(_ db: OpaquePointer, _ table: String) -> Set<String> {
        var query: OpaquePointer?
        guard sqlite3_prepare_v2(db, "PRAGMA table_info(\(table))", -1, &query, nil) == SQLITE_OK,
              let stmt = query else { return [] }
        defer { sqlite3_finalize(stmt) }
        var names: Set<String> = []
        while sqlite3_step(stmt) == SQLITE_ROW { names.insert(text(stmt, 1)) }
        return names
    }

    static func rows(in home: URL) -> [MeterRow]? {
        guard let files = try? FileManager.default.contentsOfDirectory(atPath: home.path) else { return nil }
        let versions = files.compactMap { name -> Int? in
            guard name.hasPrefix("state_"), name.hasSuffix(".sqlite"),
                  let version = Int(name.dropFirst(6).dropLast(7)), version >= 0 else { return nil }
            return version
        }
        guard let version = versions.max() else { return nil }
        let file = home.appendingPathComponent("state_\(version).sqlite")
        var handle: OpaquePointer?
        let status = sqlite3_open_v2(file.path, &handle, SQLITE_OPEN_READONLY, nil)
        defer { if let handle = handle { sqlite3_close(handle) } }
        guard status == SQLITE_OK, let db = handle else { return nil }
        sqlite3_busy_timeout(db, 100)
        let fields = columns(db, "threads")
        guard fields.contains("id"), fields.contains("rollout_path"), fields.contains("originator"),
              fields.contains("updated_at") || fields.contains("updated_at_ms") else { return nil }
        let receipts = columns(db, "thread_read_receipts")
        var filters = ["t.originator='Codex Desktop'"]
        if fields.contains("thread_source") { filters.append("t.thread_source='user'") }
        let desktop = filters.joined(separator: " AND ")
        let clock = fields.contains("updated_at_ms") ? "nullif(t.updated_at_ms, 0) / 1000.0" : "t.updated_at"
        let updated = fields.contains("updated_at") ? "coalesce(\(clock), t.updated_at)" : clock
        if fields.contains("creator_account_id") {
            // Scope to the most recently active desktop account, including a NULL account.
            filters.append("""
            t.creator_account_id IS (SELECT t.creator_account_id FROM threads t
                WHERE \(desktop) ORDER BY \(updated) DESC, t.id LIMIT 1)
            """)
        }
        let name = fields.contains("name") ? "nullif(t.name,'')" : "NULL"
        let title = fields.contains("title") ? "nullif(t.title,'')" : "NULL"
        let unread = receipts.contains("thread_id") && receipts.contains("first_unread_turn")
            ? "EXISTS(SELECT 1 FROM thread_read_receipts r WHERE r.thread_id=t.id AND r.first_unread_turn IS NOT NULL)"
            : "0"
        if fields.contains("archived") { filters.append("t.archived=0") }
        let sql = """
        SELECT t.id, substr(coalesce(\(name), \(title), '未命名会话'),1,72), t.rollout_path, \(updated), \(unread)
        FROM threads t WHERE \(filters.joined(separator: " AND ")) ORDER BY \(updated) DESC, t.id
        """
        var query: OpaquePointer?
        guard sqlite3_prepare_v2(db, sql, -1, &query, nil) == SQLITE_OK, let stmt = query else { return nil }
        defer { sqlite3_finalize(stmt) }
        var result: [MeterRow] = []
        while true {
            switch sqlite3_step(stmt) {
            case SQLITE_ROW:
                guard let id = meterID(text(stmt, 0)) else { continue }
                let title = text(stmt, 1).split(whereSeparator: { $0.isWhitespace }).joined(separator: " ")
                let thread = PetThread(id: id, title: title.isEmpty ? "未命名会话" : title)
                result.append(MeterRow(thread: thread, path: text(stmt, 2),
                                       updated: sqlite3_column_double(stmt, 3),
                                       unread: sqlite3_column_int(stmt, 4) != 0))
            case SQLITE_DONE: return result
            default: return nil
            }
        }
    }
}

private struct MeterQuota {
    let time: TimeInterval
    var five: Double?
    var week: Double?
    var resetFive: TimeInterval = 0
    var resetWeek: TimeInterval = 0

    init?(_ limits: MeterObject, at time: TimeInterval) {
        guard limits["limit_id"] as? String == "codex" else { return nil }
        self.time = time
        for key in ["primary", "secondary"] {
            guard let window = limits[key] as? MeterObject,
                  let minutes = window["window_minutes"] as? Int,
                  let used = window["used_percent"] as? Double, used.isFinite else { continue }
            let left = min(100, max(0, 100 - used))
            let reset = window["resets_at"] as? Double ?? 0
            if minutes == 300 { five = left; resetFive = reset }
            if minutes == 10080 { week = left; resetWeek = reset }
        }
        if five == nil && week == nil { return nil }
    }

    func apply(to snapshot: inout Snapshot, at now: TimeInterval) {
        snapshot.five = resetFive > 0 && resetFive <= now ? nil : five
        snapshot.week = resetWeek > 0 && resetWeek <= now ? nil : week
        snapshot.resetFive = resetFive
        snapshot.resetWeek = resetWeek
    }
}

private final class MeterCursor {
    let path: String
    let inode: UInt64
    var offset: UInt64 = 0
    private var partial = Data()
    private var overflow = false
    private var turn = ""
    private var request: TimeInterval = 0
    private var resolved: [String: TimeInterval] = [:]
    var active = false
    var started: TimeInterval = 0
    var failed: TimeInterval = 0
    var lastCompleted: TimeInterval = 0
    var quota: MeterQuota?
    private static let event = Data("\"event_msg\"".utf8)
    private static let withFraction: ISO8601DateFormatter = {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f
    }()
    private static let wholeSeconds = ISO8601DateFormatter()

    init(path: String, inode: UInt64) {
        self.path = path
        self.inode = inode
    }

    // Only a completed task can produce a celebration. A tool error by itself
    // does not fail the task and a cancelled turn is deliberately silent.
    private func consume(_ line: Data) -> TimeInterval? {
        guard line.range(of: Self.event) != nil,
              let message = (try? JSONSerialization.jsonObject(with: line)) as? MeterObject,
              message["type"] as? String == "event_msg",
              let body = message["payload"] as? MeterObject,
              let kind = body["type"] as? String,
              let stamp = message["timestamp"] as? String,
              let date = Self.withFraction.date(from: stamp) ?? Self.wholeSeconds.date(from: stamp)
        else { return nil }
        let time = date.timeIntervalSince1970
        let id = (body["turn_id"] as? String ?? "").lowercased()
        if kind == "token_count" {
            if let limits = body["rate_limits"] as? MeterObject,
               let next = MeterQuota(limits, at: time) { quota = next }
            return nil
        }
        if kind == "task_started" {
            active = true
            started = time
            turn = id
            request = 0
            failed = 0
            resolved.removeAll()
            return nil
        }
        if !id.isEmpty && !turn.isEmpty && id != turn { return nil }
        switch kind {
        case "item_completed":
            if let item = body["item"] as? MeterObject, let type = item["type"] as? String,
               ["CommandExecution", "FileChange", "McpToolCall"].contains(type) {
                resolved[type] = time
                resolved["Other"] = time
                request = 0
            }
        case "exec_approval_request", "apply_patch_approval_request", "request_permissions",
             "permission_request", "approval_request":
            if active { request = time }
        case "approval_resolved", "approval_response", "permission_response":
            request = 0
            resolved["Resolved"] = time
        case "task_complete", "turn_complete", "task_failed", "turn_failed", "task_aborted",
             "turn_aborted", "task_cancelled", "turn_cancelled", "shutdown_complete":
            let wasActive = active
            active = false
            request = 0
            let complete = kind == "task_complete" || kind == "turn_complete"
            let error = body["error"].map { !($0 is NSNull) } ?? false
            failed = kind == "task_failed" || kind == "turn_failed" || (complete && error) ? time : 0
            if wasActive && complete && !error { return time }
        default: break
        }
        return nil
    }

    // Ignore unfinished JSON lines until the next poll. Bound memory even for
    // an unbroken line containing a large encoded attachment.
    func update(to end: UInt64) throws -> [TimeInterval] {
        guard end > offset else { return [] }
        let handle = try FileHandle(forReadingFrom: URL(fileURLWithPath: path))
        defer { try? handle.close() }
        try handle.seek(toOffset: offset)
        var completions: [TimeInterval] = []
        while offset < end {
            let count = Int(min(end - offset, 65536))
            guard let data = try handle.read(upToCount: count), !data.isEmpty else { break }
            var index = data.startIndex
            while index < data.endIndex {
                let stop = data[index...].firstIndex(of: 10) ?? data.endIndex
                if !overflow {
                    if partial.count + stop - index <= 1_048_576 {
                        partial.append(contentsOf: data[index..<stop])
                    } else {
                        overflow = true
                        partial.removeAll()
                    }
                }
                if stop < data.endIndex {
                    if !overflow, partial.range(of: Self.event) != nil {
                        // Release Foundation JSON objects before scanning the next line.
                        if let event = autoreleasepool(invoking: { consume(partial) }) {
                            completions.append(event)
                        }
                    }
                    partial.removeAll(keepingCapacity: partial.count < 8192)
                    overflow = false
                }
                index = stop + 1
            }
            offset += UInt64(data.count)
        }
        return completions
    }

    func waiting(at now: TimeInterval, marker: URL) -> TimeInterval {
        let fallback = request > now - 7200 && request <= now + 2 ? request : 0
        guard let info = try? FileManager.default.attributesOfItem(atPath: marker.path),
              info[.type] as? FileAttributeType == .typeRegular,
              let size = (info[.size] as? NSNumber)?.intValue, size <= 256,
              let raw = try? String(contentsOf: marker, encoding: .utf8) else { return fallback }
        let fields = raw.components(separatedBy: "|")
        guard fields.count == 3, fields[0] == turn, let at = Double(fields[1]),
              at >= started - 1, at <= now + 2, at > now - 7200,
              at > (resolved[fields[2]] ?? 0), at > (resolved["Resolved"] ?? 0)
        else { return fallback }
        return max(at, fallback)
    }
}

// Use a single serial worker to poll. Session files, commands and message
// content never leave this process. Only presentation data goes to the UI.
final class Meter {
    private let home: URL
    private let notices: URL
    private let launch: TimeInterval
    private let clock: () -> TimeInterval
    private var cursors: [String: MeterCursor] = [:]
    private static var noticeDirectory: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/Kalton/Notices", isDirectory: true)
    }

    init(home: URL? = nil, notices: URL? = nil,
         clock: @escaping () -> TimeInterval = { Date().timeIntervalSince1970 }) {
        let custom = ProcessInfo.processInfo.environment["CODEX_HOME"].flatMap {
            $0.hasPrefix("/") ? URL(fileURLWithPath: $0, isDirectory: true) : nil
        }
        self.home = home ?? custom ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".codex")
        self.notices = notices ?? Self.noticeDirectory
        self.clock = clock
        launch = clock()
    }

    func poll() -> Snapshot {
        var result = Snapshot()
        guard let rows = MeterStore.rows(in: home) else { return result }
        let now = clock()
        result.available = true
        let resolved = home.appendingPathComponent("sessions", isDirectory: true).resolvingSymlinksInPath().path
        let sessions = resolved.hasSuffix("/") ? resolved : resolved + "/"
        var latest: MeterQuota?
        var next: [String: MeterCursor] = [:]
        for row in rows {
            let thread = row.thread
            if row.unread { result.stars.append(thread) }
            guard row.updated >= now - 172800 || cursors[thread.id]?.active == true,
                  row.path.hasPrefix("/"), row.path.hasSuffix(".jsonl") else { continue }
            let path = URL(fileURLWithPath: row.path).standardizedFileURL.resolvingSymlinksInPath().path
            guard path.hasPrefix(sessions), path.hasSuffix(".jsonl"),
                  let info = try? FileManager.default.attributesOfItem(atPath: path),
                  info[.type] as? FileAttributeType == .typeRegular,
                  let size = (info[.size] as? NSNumber)?.uint64Value,
                  let inode = (info[.systemFileNumber] as? NSNumber)?.uint64Value else { continue }
            let cursor: MeterCursor
            if let old = cursors[thread.id], old.path == path, old.inode == inode, old.offset <= size {
                cursor = old
            } else {
                cursor = MeterCursor(path: path, inode: inode)
                cursor.lastCompleted = cursors[thread.id]?.lastCompleted ?? 0
            }
            let known = cursor.offset > 0
            next[thread.id] = cursor
            guard let events = try? cursor.update(to: size) else { continue }
            // A compacted or replaced file can replay its historical prefix.
            let previous = cursor.lastCompleted
            for time in events where known || (time >= launch && time > previous) {
                result.completed.append(PetThread(id: thread.id, title: thread.title, time: time))
                cursor.lastCompleted = max(cursor.lastCompleted, time)
            }
            if let quota = cursor.quota, quota.time > (latest?.time ?? 0) { latest = quota }
            if cursor.active && cursor.started > now - 86400 {
                let marker = notices.appendingPathComponent(thread.id + ".wait")
                let wait = cursor.waiting(at: now, marker: marker)
                if wait > 0 {
                    result.waiting.append(PetThread(id: thread.id, title: thread.title, time: wait))
                } else {
                    result.tasks += 1
                }
            }
            if cursor.failed > now - 900 {
                result.failures.append(PetThread(id: thread.id, title: thread.title, time: cursor.failed))
            }
        }
        cursors = next
        result.waiting.sort { $0.time > $1.time }
        result.failures.sort { $0.time > $1.time }
        result.completed.sort { $0.time < $1.time }
        latest?.apply(to: &result, at: now)
        return result
    }

    static func writeNotice(_ bytes: Data, directory: URL, at time: TimeInterval) throws {
        guard bytes.count <= 4_194_304,
              let input = try JSONSerialization.jsonObject(with: bytes) as? MeterObject,
              input["hook_event_name"] as? String == "PermissionRequest",
              let thread = meterID(input["session_id"] as? String ?? ""),
              let turn = meterID(input["turn_id"] as? String ?? "") else { return }
        let tool = input["tool_name"] as? String ?? ""
        let type: String
        switch tool {
        case "Bash", "shell", "shell_command", "exec_command": type = "CommandExecution"
        case "apply_patch": type = "FileChange"
        default: type = tool.hasPrefix("mcp__") ? "McpToolCall" : "Other"
        }
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true,
                                                attributes: [.posixPermissions: 0o700])
        let file = directory.appendingPathComponent(thread + ".wait")
        try Data("\(turn)|\(time)|\(type)".utf8).write(to: file, options: .atomic)
    }

    // The optional PermissionRequest hook never grants or denies a request,
    // never echoes its input, and does not require an open application window.
    static func notice() {
        do {
            var data = Data()
            while let part = try FileHandle.standardInput.read(upToCount: 65536), !part.isEmpty {
                if data.count + part.count > 4_194_304 { return }
                data.append(part)
            }
            try writeNotice(data, directory: noticeDirectory, at: Date().timeIntervalSince1970)
        } catch { return }
    }
}

import Foundation

// All coordinates are in the 192 × 244 frame, with +y pointing down.
struct PetFrame {
    let clip: Int
    let t: Double
    let dx: Double
    let dy: Double
    let scale: Double
    let thread: String?
}

/// Time-based playback of the shared KLT3 pose banks. A cue begins only once
/// the preceding action reaches a shared drawing, even after a slow frame.
final class Animator {
    var tasks = 0
    var focus = false
    var alert = 0
    var gaze: CGPoint?
    var floorAt: (Double) -> Double = { _ in 220 }

    private enum Mode: Equatable { case rest, background, gesture, automatic, rub, drag, tilt, look }
    private struct Cue: Equatable {
        let clip: Int
        let mode: Mode
        let number: Int
        let thread: String?
        init(_ clip: Int, _ mode: Mode, _ number: Int = 0, _ thread: String? = nil) {
            self.clip = clip
            self.mode = mode
            self.number = number
            self.thread = thread
        }
        var asleep: Bool { clip == 1 || clip == 12 || clip == 22 || clip == 23 }
    }
    private struct Pose {
        let clip: Int
        let t: Double
        var x = 0.0
        var y = 0.0
        init(_ clip: Int, _ t: Double, _ x: Double = 0, _ y: Double = 0) {
            self.clip = clip
            self.t = min(1, max(0, t))
            self.x = x
            self.y = y
        }
    }
    private enum Transition {
        case wake, close, retract, nod, spin, recover
    }
    private struct Bridge {
        let kind: Transition
        let start: Double
        let duration: Double
        let asleep: Bool
        let end: Double
    }

    private static let idle = Cue(1, .rest)
    private static let neutral = Cue(15, .rest)
    private static let touchdown = 94.0 / 197
    private static let shortEnd = 130.0 / 197
    private let rubEntry = 0.245
    private var current = Animator.idle
    private var requested: Cue?
    private var visibleThread: String?
    private var serial = 0
    private var bridge: Bridge?
    private var started = 0.0
    private var previous = 0.0
    private var position = 1.0
    private var awakeAt = 0.0
    private var yawned = false
    private var nextDream = 36.0
    private var lastAlert = 0
    private var alertAt = -10.0
    private var successes: [Double] = []
    private var dragging = false
    private var touched = false
    private var tapReady = 0.0
    private var nodPending = false
    private var nodPhase = 0.0
    private var nodRate = 1.0
    private var dragPoint: CGPoint?
    private var dragAt = -10.0
    private var dragSpeed = 0.0
    private var pressAt = -10.0
    private var pressBase = 0.0
    private var look = 0.0
    private var gazeAmount = 0.0

    private func unit(_ t: Double) -> Double { min(1, max(0, t)) }
    private func ease(_ t: Double) -> Double {
        let x = unit(t)
        return x * x * (3 - 2 * x)
    }
    private func smooth(_ t: Double) -> Double {
        let x = unit(t)
        return x * x * x * (10 + x * (-15 + 6 * x))
    }
    private func wrap(_ t: Double, _ period: Double = 1) -> Double {
        t - floor(t / period) * period
    }
    private func length(_ clip: Int) -> Double {
        switch clip {
        case 0: return 3.5
        case 1: return 2.52
        case 2: return 1.44
        case 3: return 0.75
        case 4: return 0.84
        case 5: return 0.72
        case 6: return 1.20
        case 8: return 1.625
        case 12: return 2.1
        case 13: return 2.5
        case 14: return 4.5
        case 18: return 2.22
        case 20: return 1.1
        case 21: return 1.36
        case 22: return 2.25
        case 23: return 3.4
        case 24: return 2.75
        case 25: return 1
        default: return 1.5
        }
    }

    var mood: String {
        if current.clip == 18 { return "享受抚摸" }
        if tasks > 0 && focus { return "专注" }
        if current.clip == 23 { return "熟睡" }
        if current.clip == 22 || previous - awakeAt >= 90 { return "困倦" }
        let number = successes.filter { previous - $0 <= 120 }.count
        if number >= 3 { return "兴奋" }
        if number == 2 { return "开心" }
        return tasks > 0 ? "忙碌" : "平静"
    }
    private func active(_ now: Double) {
        awakeAt = now
        yawned = false
        nextDream = now + 36
    }
    private func request(_ clip: Int, thread: String?, at now: Double) {
        stopRubbing()
        active(now)
        tapReady = now
        nodPending = false
        serial &+= 1
        requested = Cue(clip, .gesture, serial, thread)
    }
    func celebrate(count: Int, thread: String?, at now: Double) {
        guard count > 0 else { return }
        successes.removeAll { now - $0 > 120 }
        successes.append(contentsOf: repeatElement(now, count: min(count, 3)))
        successes = Array(successes.suffix(3))
        let clip = focus ? 25 : (successes.count == 3 ? 21 : (successes.count == 2 ? 20 : 4))
        // The outgoing star keeps its own ID while the hop is landing.
        request(clip, thread: thread, at: now)
    }
    func preview(_ clip: Int, at now: Double) {
        visibleThread = nil
        requested = nil
        stopRubbing()
        guard (0...14).contains(clip) || clip == 18 || (20...25).contains(clip) else { return }
        request(clip, thread: nil, at: now)
    }
    private func pressure(_ now: Double) -> Double {
        let age = now - pressAt
        let pressed = pressBase + (1 - pressBase) * ease(age / 0.065)
        return pressed * (1 - ease((age - 0.095) / 0.138))
    }
    private func press(_ now: Double) {
        pressBase = pressure(now)
        pressAt = now
        visibleThread = nil
    }
    func touchDown(at now: Double) {
        touched = true
        press(now)
    }
    private func usePress(_ now: Double) {
        if !touched { press(now) }
        touched = false
    }
    func tap(double: Bool, at now: Double) {
        usePress(now)
        let pick = Int.random(in: 0..<4)
        let clip = double ? 5 : (pick == 0 ? 8 : (pick == 1 ? 13 : 3))
        request(clip, thread: nil, at: now)
        // Press and wake immediately, but let a second click select the
        // sway before a single-click jump or duet can take off.
        if !double { tapReady = now + 0.16 }
    }
    func beginDrag(at now: Double) {
        guard !dragging else { return }
        usePress(now)
        dragging = true
        nodPending = true
        dragPoint = nil
        dragSpeed = 0
        dragAt = now
        requested = nil
        active(now)
        stopRubbing()
    }
    func drag(to p: CGPoint, at now: Double) {
        guard dragging else { return }
        let dt = max(1.0/240, now-dragAt)
        if let last = dragPoint {
            let sample = min(1800,hypot(p.x-last.x,p.y-last.y)/dt)
            dragSpeed += (sample-dragSpeed)*(1-exp(-dt*18))
        }
        dragPoint = p
        dragAt = now
    }
    func endDrag(at now: Double) {
        dragging = false
        dragPoint = nil
        active(now)
    }

    // MARK: - Hover and stroking

    private var strokeAt = -10.0, strokeStart = -10.0, lastX = 0.0
    private var anchor = 0.0, extreme = 0.0, direction = 0.0
    private var rubThrough = -10.0, target = 0.0, leanSpeed = 0.0
    private var handX = 0.0, handV = 0.0, rubX = 0.0, rubV = 0.0
    private var blocked: Bool {
        tasks > 0 || focus || dragging || requested != nil || alert == 9
    }
    private func stopRubbing() {
        strokeAt = -10
        rubThrough = -10
        direction = 0
        target = 0
        handX = 0
        handV = 0
        rubX = 0
        rubV = 0
    }
    func stroke(_ p: CGPoint, at now: Double) {
        if blocked { stopRubbing(); return }
        let x = Double(p.x)
        guard x >= 37, x <= 155, p.y >= 65, p.y <= 138 else {
            strokeAt = -10
            return
        }
        if now - strokeAt < 0.48 && abs(x - lastX) < 0.45 { return }
        lastX = x
        if now - strokeAt > 0.48 || now - strokeStart > 1.4 {
            strokeStart = now
            anchor = x
            extreme = x
            direction = 0
        }
        strokeAt = now
        if direction == 0 && abs(x - anchor) >= 19 {
            direction = x > anchor ? 1 : -1
            extreme = x
        }
        if direction * (x - extreme) > 0 { extreme = x }
        let reversed = direction * (extreme - x) >= 15 && now - strokeStart >= 0.085
        if reversed {
            direction = -direction
            anchor = extreme
            extreme = x
            strokeStart = now
        }
        if now > rubThrough + 0.19 {
            guard reversed else { return }
            if current.mode == .rub && bridge == nil && now - rubThrough < 0.5 + rubEntry {
                if position >= 0.75 {
                    // Re-enter the same eyelid bank at the frame currently displayed.
                    started = now - 4 * (1 - position) * rubEntry
                    rubThrough = started + 0.54
                    handX = 0; handV = 0; rubX = 0; rubV = 0
                } else {
                    rubX = (position - 0.5) * 4
                    handX = rubX
                    rubV = leanSpeed * 4
                    handV = rubV
                    rubThrough = now + 0.26
                }
            } else {
                rubThrough = now + 0.54
                handX = 0; handV = 0; rubX = 0; rubV = 0
            }
        }
        active(now)
        rubThrough = max(rubThrough, now)
        target = max(-1, min(1, (x - 96) / 39))
    }
    private func rubPosition(_ age: Double, _ now: Double, _ dt: Double) -> Double {
        if current.mode != .rub {
            let end = length(18) - rubEntry
            if age < rubEntry { return 0.25 * age / rubEntry }
            if age > end { return 0.75 + 0.25 * (age - end) / rubEntry }
            let f = (age - rubEntry) / (end - rubEntry)
            return 0.5 + 0.215 * sin(4 * .pi * f) * ease(f / 0.157) * ease((1 - f) / 0.157)
        }
        let release = now - rubThrough
        if release >= 0.5 { return 0.75 + 0.25 * (release - 0.5) / rubEntry }
        let goal = (target * 0.89 + 0.073 * sin(11 * age)) * (1 - ease((release - 0.028) / 0.206))
        let steps = max(1, Int(ceil(dt * 180)))
        let h = dt / Double(steps)
        for _ in 0..<steps {
            handV += ((goal - handX) * 986 - 56 * handV) * h
            handX += handV * h
            rubV += ((handX + 0.012 * handV - rubX) * 337 - 25 * rubV) * h
            rubV = min(5.54, max(-5.54, rubV))
            rubX += rubV * h
        }
        if age < rubEntry { return 0.25 * age / rubEntry }
        let lean = max(-0.997, min(0.997, rubX)) * ease((age - rubEntry) / 0.153)
        return 0.5 + 0.25 * lean * (1 - ease((release - 0.36) / 0.14))
    }
    private func rubArt(_ p: Double) -> Pose {
        if p <= 0.25 { return Pose(19, p * 4) }
        if p >= 0.75 { return Pose(19, (1 - p) * 4) }
        return Pose(18, (p - 0.25) * 2)
    }
    private func gazeArt(_ amount: Double) -> Pose {
        let radius = Int((amount * 14).rounded())
        if radius <= 0 { return Pose(15, 0) }
        if radius >= 14 { return Pose(7, look) }
        let ray = Int((look * 32).rounded()) % 32
        return Pose(16, (Double(ray * 13 + radius) - 0.5) / 416)
    }

    // MARK: - Spin and forward-only landing

    private var phase = 0.0, speed = 0.0, footHeight = 239.0, footVelocity = 0.0
    private var landingX = 0.0, shiftX = 0.0, arrival = 0.0, destination = 0.0
    private var landingHeight = 239.0, landingVelocity = 0.0, brake = 0.0
    private func spin(_ age: Double, _ dt: Double) -> Pose {
        let count = Double(max(1, tasks))
        let rate = 0.54 + 1.72 * (count - 1) / (count + 3)
        let delta = min(dt, age)
        speed += (rate - speed) * (1 - exp(-14 * delta))
        phase = wrap(phase + delta * speed, 2)
        let launch = smooth(age / 0.315)
        let floor = floorAt(phase * 0.5)
        let height = 239 + (floor - 239) * launch
        if delta > 0 {
            footVelocity += ((height - footHeight) / delta - footVelocity) * (1 - exp(-42 * delta))
        }
        footHeight = height
        shiftX = -1.41 * (1 - launch)
        return Pose(0, phase * 0.5, shiftX, height - floor)
    }
    private func planLanding() -> Double {
        arrival = phase
        let fraction = wrap(phase)
        let distance = fraction < 1.0 / 288 ? 0 : 1 - fraction
        destination = (phase + distance).rounded()
        let raised = destination == 1
        brake = distance == 0 ? 0 : 0.085 + distance * (0.419 - 0.052 * min(2, speed))
        let duration = max(raised ? 0.234 : 0.137, brake + (raised ? 0.118 : 0.012))
        landingHeight = footHeight
        landingX = shiftX
        let low = -min(240, max(0, landingHeight - 173) * 6 / duration)
        let high = min(240, (239 - landingHeight) * 6 / duration)
        landingVelocity = max(low, min(high, footVelocity))
        return duration
    }
    private func rampArea(_ x: Double, _ span: Double) -> Double {
        if x <= 0 { return 0 }
        if x >= span { return x - 0.5 * span }
        let u = x / span
        return span * u * u * u * (1 - 0.5 * u)
    }
    private func landing(_ u: Double, _ duration: Double) -> Pose {
        let age = u * duration
        let progress = smooth(u)
        let carry = landingVelocity * age * (1 - u) * (1 - u) * (1 - u) * (1 + 3 * u)
        let height = landingHeight + (239 - landingHeight) * progress + carry
        let raised = destination == 1
        let x = landingX + ((raised ? 0.0 : -1.41) - landingX) * progress
        if age >= brake {
            if raised { return Pose(17, (age - brake) / (duration - brake), 0, height - 239) }
            return Pose(0, 0, x, height - floorAt(0))
        }
        let f = age / brake
        let d = destination - arrival
        let v = min(brake * speed, 2 * d)
        let cruise = (d - 0.14 * v) / 0.685
        let distance = v * f + (cruise - v) * rampArea(f, 0.28) - cruise * rampArea(f - 0.65, 0.35)
        let t = wrap(arrival + distance, 2) * 0.5
        return Pose(0, t, x, height - floorAt(t))
    }

    // MARK: - Shared rest keys and interrupted gestures

    private func returnKey(_ clip: Int, _ p: Double) -> Double {
        switch clip {
        case 13: return p < 0.151 ? 0 : 1
        case 5: return p < 0.30 ? 0 : 1
        case 8: return p < 0.395 ? 0 : 1
        case 3: return p < 0.163 ? 0 : 1
        case 4: return p < 0.13 ? 0 : 1
        case 20: return p < 0.138 ? 0 : 1
        case 21: return p < 0.112 ? 0 : (p < 0.489 ? Self.shortEnd : 1)
        default: return p < 0.5 ? 0 : 1
        }
    }
    private func airDistance(_ id: Int, _ end: Double) -> Double {
        let key = id == 3 ? 0.717 : (id == 20 ? 0.53 : (end == Self.shortEnd ? Self.touchdown : 0.845))
        return max(0, key - position)
    }
    private func recoveryTime(_ id: Int, _ end: Double) -> Double {
        let d = abs(end - position)
        switch id {
        case 3, 20, 21:
            if end == 0 { return 0.04 + 0.45 * d }
            let air = airDistance(id, end)
            return (air + (d - air) * 0.49) * length(id) + 0.034
        case 4: return 0.04 + 0.42 * d
        case 6, 14: return 0.04 + 0.215 * d
        case 5: return 0.036 + 0.275 * d
        case 8: return 0.05 + 0.57 * d
        case 9...12: return 0.04 + 0.39 * d
        case 13: return 0.046 + 1.4 * d
        case 18: return position < 0.25 || position > 0.75 ? 0.04 + 0.5 * d : 0.307
        case 22, 23: return 0.04 + 0.32 * d
        case 24, 25: return 0.03 + 0.23 * d
        default: return 0
        }
    }
    private func transition(to next: Cue, at now: Double) -> Bridge? {
        func join(_ kind: Transition, _ time: Double, _ asleep: Bool, _ end: Double = 1) -> Bridge {
            Bridge(kind: kind, start: now, duration: time, asleep: asleep, end: end)
        }
        let id = current.clip
        if id == 0 && next.clip != 0 { return join(.spin, planLanding(), false) }
        if id == 7 && gazeAmount > 0 { return join(.retract, 0.116, false) }
        if id == 2 && position > 0.05 && position < 0.99 {
            return join(.nod, min(0.31, 0.59 * (1 - position)/nodRate), false)
        }
        if now - previous <= 0.22 && position > 0.022 && position < 0.978 {
            let end = returnKey(id, position)
            let time = recoveryTime(id, end)
            if time > 0 { return join(.recover, time, current.asleep, end) }
        }
        if current.asleep && !next.asleep { return join(.wake, 0.116, false) }
        if !current.asleep && next.asleep { return join(.close, 0.158, true) }
        return nil
    }
    private func recover(_ b: Bridge, _ u: Double) -> Pose {
        let id = current.clip
        if id == 18 {
            if position <= 0.25 { return rubArt(position * (1 - ease(u))) }
            if position >= 0.75 { return rubArt(position + (1 - position) * ease(u)) }
            if u >= 0.53 { return rubArt(0.75 + 0.25 * (u - 0.53) / 0.47) }
            let v = u / 0.53
            let carry = leanSpeed * b.duration * 0.53 * v * (1 - v) * (1 - v)
            let p = position + (0.5 - position) * ease(v) + carry
            return rubArt(min(0.749, max(0.251, p)))
        }
        if b.end > 0 && (id == 3 || id == 20 || id == 21) {
            // Never rewind a jump. Land at its normal speed, then shorten the tail.
            let air = airDistance(id, b.end)
            let natural = length(id)
            let tail = b.end - position - air
            let remaining = b.duration - air * natural
            let age = b.duration * u
            let v = max(0, (age - air * natural) / remaining)
            let speed = min(1, remaining / (tail * natural))
            let settle = v + (speed - 1) * v * (1 - v) * (1 - v) + 0.43 * v * v * (1 - v)
            let p = position + min(air, age / natural) + tail * settle
            if b.end == Self.shortEnd && p >= Self.touchdown {
                return Pose(26, (p - Self.touchdown) / (Self.shortEnd - Self.touchdown))
            }
            return Pose(id, p)
        }
        let f = b.end == 0 ? ease(u) : u + 0.55 * u * u * (1 - u)
        return Pose(id, position + (b.end - position) * f)
    }
    private func bridgePose(_ b: Bridge, _ u: Double) -> Pose {
        switch b.kind {
        case .spin: return landing(u, b.duration)
        case .recover: return recover(b, u)
        case .close: return Pose(15, u)
        case .wake:
            let fraction = current.clip == 1 && position < 0.999 ? 0.43 : 0
            if u < fraction { return Pose(1, position + (1 - position) * ease(u / fraction)) }
            return Pose(15, (1 - u) / (1 - fraction))
        case .retract: return gazeArt(gazeAmount * (1 - ease(u)))
        case .nod:
            let carry = u * (1 - u) * (1 - u) * b.duration * nodRate / 0.48
            return Pose(2, position + (1 - position) * ease(u) + carry)
        }
    }

    // MARK: - Select the next action and sample once per display callback

    private func desired(_ now: Double) -> Cue {
        if requested == current && now - started >= length(current.clip) { requested = nil }
        if alert != lastAlert {
            lastAlert = alert
            alertAt = now
        }
        if blocked { stopRubbing() }
        if dragging || (nodPending && alert != 9) { return Cue(2, .drag) }
        if alert == 9 { nodPending = false }
        if let action = requested { return now < tapReady ? Self.neutral : action }
        if !focus && (9...11).contains(alert) {
            let age = now - alertAt
            if alert == 9 && tasks == 0 {
                return Cue(wrap(age, 6) < 1.5 ? 9 : 14, .background)
            }
            if age < length(alert) { return Cue(alert, .background) }
        }
        if tasks > 0 { return Cue(focus ? 24 : 0, .background) }
        if focus { return Self.idle }
        if now - rubThrough < 0.5 + rubEntry { return Cue(18, .rub) }
        if let p = gaze {
            let x = Double(p.x) - 96
            let y = Double(p.y) - 140
            if x * x + y * y < (current.mode == .tilt ? 214 : 132) { return Cue(6, .tilt) }
            return Cue(7, .look)
        }
        if current.mode == .automatic && (current.clip == 23 || now - started < length(current.clip)) {
            return current
        }
        if current == Self.idle && position >= 0.963 {
            let idleTime = now - awakeAt
            if idleTime >= 180 { return Cue(23, .automatic) }
            if idleTime >= 90 && !yawned { return Cue(22, .automatic) }
            if idleTime < 89 && now >= nextDream { return Cue(12, .automatic) }
        }
        return Self.idle
    }
    private func begin(_ cue: Cue, at now: Double) {
        current = cue
        started = now
        visibleThread = cue.thread
        position = cue.asleep ? 1 : 0
        if cue.clip == 0 {
            phase = 0; speed = 0; footHeight = 239; footVelocity = 0; shiftX = 0
        }
        if cue.clip == 7 { gazeAmount = 0 }
        if cue.clip == 2 { nodPhase = 0; nodRate = 1 }
        if cue.mode == .rub { rubThrough = max(now + 0.54, rubThrough) }
        if cue.clip == 22 { yawned = true }
        if cue.clip == 12 { nextDream = now + Double.random(in: 38...56) }
    }
    private func play(_ now: Double, _ dt: Double) -> Pose {
        let age = max(0, now - started)
        let id = current.clip
        switch id {
        case 0: return spin(age, dt)
        case 1: position = abs(1 - wrap(age / 1.26, 2))
        case 2 where current.mode == .drag:
            let motion = dragSpeed * exp(-max(0,now-dragAt-0.04)*10)
            let targetRate = 0.84 + 0.56*motion/(motion+410)
            nodRate += (targetRate-nodRate)*(1-exp(-dt*11))
            nodPhase += min(age,dt)*nodRate/0.48
            if nodPhase >= 0.32 { nodPending = false }
            position = wrap(nodPhase)
        case 2: position = wrap(age / 0.48)
        case 7:
            if let p = gaze {
                let direction = wrap(atan2(Double(p.x) - 96, 140 - Double(p.y)) / (2 * .pi))
                let difference = wrap(direction - look + 0.5) - 0.5
                let step = difference * (1 - exp(-16 * dt))
                look = age == 0 ? direction : wrap(look + max(-2.8 * dt, min(2.8 * dt, step)))
            }
            gazeAmount = ease(age / 0.122)
            return gazeArt(gazeAmount)
        case 6 where current.mode == .tilt: position = min(0.425, age / 0.91)
        case 18:
            let old = position
            position = unit(rubPosition(age, now, dt))
            let inside = old > 0.25 && old < 0.75 && position > 0.25 && position < 0.75
            leanSpeed = inside && dt > 0 ? max(-1.6, min(1.6, (position - old) / dt)) : 0
            return rubArt(position)
        case 23, 24: position = wrap(age / length(id))
        default: position = unit(age / length(id))
        }
        return Pose(id, position)
    }
    func frame(at now: Double) -> PetFrame {
        let dt = min(0.1, max(0, now - previous))
        if let b = bridge, now >= b.start + b.duration {
            bridge = nil
            begin(b.asleep ? Self.idle : Self.neutral, at: now)
        }
        let next = desired(now)
        if !next.asleep { active(now) }
        if bridge == nil && current != next {
            bridge = transition(to: next, at: now)
            if bridge == nil { begin(next, at: now) }
        }
        let pose: Pose
        if let b = bridge {
            pose = bridgePose(b, unit((now - b.start) / b.duration))
        } else {
            pose = play(now, dt)
        }
        previous = now
        let isAward = pose.clip == 4 || pose.clip == 20 || pose.clip == 21 || pose.clip == 25 || pose.clip == 26
        return PetFrame(clip: pose.clip, t: pose.t, dx: pose.x, dy: pose.y,
                        scale: 1 - 0.015 * pressure(now), thread: isAward ? visibleThread : nil)
    }
}

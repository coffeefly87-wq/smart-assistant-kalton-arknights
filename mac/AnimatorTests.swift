import Foundation

/// Synthetic monotonic timestamps exercise motion transitions without an event loop.
func testAnimator() throws {
    func frames(_ actor: Animator, from start: Double, seconds: Double, hz: Int = 120) -> [PetFrame] {
        let rate = Double(hz)
        return (0...Int((seconds * rate).rounded())).map { i in
            let frame = actor.frame(at: start + Double(i) / rate)
            precondition((0...26).contains(frame.clip) && (0.0...1.0).contains(frame.t))
            precondition(frame.dx.isFinite && frame.dy.isFinite && (0.984...1.001).contains(frame.scale))
            return frame
        }
    }
    func stroke(_ actor: Animator, at t: Double) {
        actor.stroke(CGPoint(x: 60, y: 100), at: t)
        actor.stroke(CGPoint(x: 115, y: 100), at: t + 0.05)
        actor.stroke(CGPoint(x: 79, y: 100), at: t + 0.10)
    }
    func turns(_ n: Int) -> Double {
        let actor = Animator()
        actor.tasks = n
        let samples = frames(actor, from: 0, seconds: 3, hz: 144).filter { $0.clip == 0 }
        var angle = 0.0
        for (a, b) in zip(samples, samples.dropFirst()) {
            let delta = b.t - a.t
            angle += delta < 0 ? delta + 1 : delta
        }
        return 2 * angle
    }
    let rates = [1, 2, 3, 6, 12].map(turns)
    for (a, b) in zip(rates, rates.dropFirst()) { precondition(a < b) }

    for hz in [24, 60, 120, 144] {
        let actor = Animator()
        actor.tasks = 2
        actor.floorAt = { 199 + 21 * cos(2 * Double.pi * $0) }
        _ = frames(actor, from: 0, seconds: 0.9, hz: hz)
        actor.preview(8, at: 0.91)
        let land = frames(actor, from: 0.91, seconds: 0.90, hz: hz)
        precondition(land.contains { $0.clip == 17 }, "raised-foot landing was skipped")
        precondition(land.last?.clip == 8)
        let turning = land.prefix { $0.clip == 0 }
        for (a, b) in zip(turning, turning.dropFirst()) {
            precondition(b.t + 0.00001 >= a.t, "spin reversed while braking")
        }
        actor.focus = true
        precondition(frames(actor, from: 1.82, seconds: 2.0, hz: hz).last?.clip == 24)
        stroke(actor, at: 3.83)
        precondition(actor.frame(at: 3.94).clip == 24)
        actor.celebrate(count: 3, thread: "quiet", at: 3.95)
        let quiet = frames(actor, from: 3.95, seconds: 0.6, hz: hz)
        precondition(quiet.last?.clip == 25 && quiet.last?.thread == "quiet")
    }
    for startLooking in [false, true] {
        let actor = Animator()
        if startLooking {
            actor.gaze = CGPoint(x: 135, y: 117)
            precondition(frames(actor, from: 0, seconds: 0.4).last?.clip == 7)
        }
        actor.gaze = CGPoint(x: 96, y: 140)
        let lean = frames(actor, from: 0.41, seconds: 1).filter { $0.clip == 6 }
        precondition(lean.first?.t == 0 && lean.last?.t == 0.425)
        for (a, b) in zip(lean, lean.dropFirst()) {
            precondition(b.t >= a.t && b.t - a.t < 0.010, "center hover jumped")
        }
    }
    do {
        let actor = Animator()
        stroke(actor, at: 0.01)
        let rub = frames(actor, from: 0.12, seconds: 0.55)
        precondition(rub.contains { $0.clip == 19 } && rub.last?.clip == 18)
        precondition(actor.mood == "享受抚摸")
        let release = frames(actor, from: 0.68, seconds: 1.3)
        precondition(release.contains { $0.clip == 19 } && release.last?.clip == 1)
        actor.tasks = 1
        stroke(actor, at: 2)
        let work = frames(actor, from: 2.11, seconds: 0.6)
        precondition(work.last?.clip == 0 && !work.contains { $0.clip == 18 })
        actor.beginDrag(at: 2.72)
        precondition(frames(actor, from: 2.72, seconds: 1.0).last?.clip == 2)
        actor.endDrag(at: 3.73)
        precondition(frames(actor, from: 3.73, seconds: 0.65).last?.clip == 0)
    }
    do {
        let actor = Animator()
        actor.celebrate(count: 1, thread: "first", at: 0)
        let first = frames(actor, from: 0, seconds: 0.47)
        precondition(first.last?.clip == 4 && first.last?.thread == "first")
        actor.celebrate(count: 1, thread: "second", at: 0.57)
        let second = frames(actor, from: 0.57, seconds: 0.68)
        precondition(second.first?.thread == "first" && second.last?.thread == "second")
        precondition(second.last?.clip == 20 && actor.mood == "开心")
        actor.preview(21, at: 1.26)
        let preview = frames(actor, from: 1.26, seconds: 1.25)
        precondition(preview.allSatisfy { $0.thread == nil })
        precondition(preview.contains { $0.clip == 21 })
    }
    do {
        let actor = Animator()
        actor.celebrate(count: 3, thread: "old", at: 0)
        let takeoff = frames(actor, from: 0, seconds: 0.48)
        precondition(takeoff.last?.clip == 21)
        actor.tap(double: true, at: 0.49)
        let interrupt = frames(actor, from: 0.49, seconds: 0.72)
        precondition(interrupt.contains { $0.clip == 26 }, "double hop missed the short landing")
        precondition(interrupt.last?.clip == 5 && interrupt.allSatisfy { $0.thread == nil })
    }
    do {
        let actor = Animator()
        let rest = frames(actor, from: 0, seconds: 185, hz: 24)
        for clip in [1, 12, 22, 23] { precondition(rest.contains { $0.clip == clip }) }
        precondition(actor.mood == "熟睡")
        actor.alert = 9
        let waiting = frames(actor, from: 185.01, seconds: 7)
        precondition(waiting.contains { $0.clip == 9 } && waiting.contains { $0.clip == 14 })
        actor.alert = 10
        precondition(frames(actor, from: 192.02, seconds: 0.9).last?.clip == 10)
        actor.alert = 11
        precondition(frames(actor, from: 192.93, seconds: 0.9).last?.clip == 11)
    }
    for clip in [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 18, 20, 21, 22, 23, 24, 25] {
        let actor = Animator()
        actor.preview(clip, at: 0)
        let sample = frames(actor, from: 0, seconds: 5)
        precondition(sample.contains { $0.clip == clip }, "preview missing clip \(clip)")
        precondition(sample.last?.clip == 1 && sample.allSatisfy { $0.thread == nil })
    }
    // A quick drag can finish before the old rotation lands. The drag still
    // warrants one complete nod, and must not look like a single tap.
    for hz in [24, 60, 120, 144] {
        let actor = Animator()
        actor.tasks = 3
        _ = frames(actor, from: 0, seconds: 1.0, hz: hz)
        actor.touchDown(at: 1.01)
        actor.beginDrag(at: 1.02)
        actor.endDrag(at: 1.04)
        let flick = frames(actor, from: 1.05, seconds: 1.6, hz: hz)
        let nod = flick.filter { $0.clip == 2 }
        precondition(!nod.isEmpty && nod.last!.t > 0.85 && flick.last!.clip == 0)
        precondition(zip(nod, nod.dropFirst()).allSatisfy { pair in pair.1.t >= pair.0.t })
        let click = Animator()
        click.touchDown(at: 0)
        precondition(click.frame(at:0.06).scale < 0.999)
        click.tap(double:false,at:0.07)
        let before = frames(click, from:0.07, seconds:0.1, hz:hz)
        click.touchDown(at:0.18)
        click.tap(double:true, at:0.20)
        let after = frames(click, from:0.20, seconds:0.44, hz:hz)
        precondition(!(before+after).contains { [3,8,13].contains($0.clip) })
        precondition(after.last?.clip == 5)
    }
    func pace(_ velocity: Double) -> Double {
        let actor = Animator()
        actor.beginDrag(at:0)
        var previous = 0.0, turns = 0.0
        for i in 0...240 {
            let t = Double(i)/120
            actor.drag(to: CGPoint(x:t*velocity,y:0), at:t)
            let f = actor.frame(at:t)
            if f.clip == 2 {
                let delta = f.t-previous
                turns += delta < -0.5 ? 1+delta : delta
                previous = f.t
            }
        }
        return turns
    }
    let slow = pace(60), fast = pace(1200)
    precondition(fast > slow * 1.2 && fast < slow * 1.6)
    print("PASS drag tempo \(slow) -> \(fast), flick landing, immediate press and double click")
    print("PASS animator: spin, landing, gaze, drag, petting, rewards, focus, notices, sleep and previews")
}

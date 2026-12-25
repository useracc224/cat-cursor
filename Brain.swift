import Foundation

/// Decides where the cat is and what it does. It never touches the screen, so `--selftest` can drive it with a fake clock.
struct Brain {
    private(set) var pos: CGPoint
    private(set) var pose = Pose.sit
    private(set) var facingRight = true
    /// Seconds since the current pose began.
    private(set) var poseTime: CGFloat = 0
    /// Which way it looks: 0 at the viewer, positive to the right, in radians.
    private(set) var heading: CGFloat = -.pi / 4
    /// Ground speed in points per second.
    private(set) var speed: CGFloat = 0
    /// How hard it works a window edge: -1 hauls backwards, +1 shoves forwards, 0 just holds on.
    private(set) var effort: CGFloat = 0
    /// Sideways swing while it hangs or carries, -1...1.
    private(set) var sway: CGFloat = 0

    private var now: CGFloat = 0
    private var cursor: CGPoint
    private var side: CGFloat = 1 // +1: the cat sits to the right of the pointer
    private var lastActive: CGFloat = 0, idleActs = 0, wasIdle = false
    private var moving = false

    private var held = Set<Int>()
    private var tapped: (button: Int, until: CGFloat) = (0, -1)
    private var taps: [CGFloat] = []
    private var scrollUntil: CGFloat = -1
    private var forced: (pose: Pose, until: CGFloat)?

    private var grab: Grab?, gripped = false, worked: CGFloat = 0, edge: CGPoint?

    /// Set: it plays on its own and takes no notice of the pointer.
    var roams = false { didSet { script = []; held = []; lastActive = now; home = nil; toys = []; pressed = nil; lifted = false } }
    /// Sides of the screen it may come and go by.
    var gates = Side.allCases
    private(set) var leaving = false
    private var script: [Act] = [], elapsed: CGFloat = 0, leapFrom = CGPoint.zero
    private(set) var game: Game?
    private var room = CGRect.zero
    var toys: [Toy] = []
    /// Where the user put it down. It stays around there.
    private var home: CGPoint?
    private var pressed: CGPoint?
    private(set) var lifted = false
    /// From the feet to the scruff the user holds it by.
    static let scruffGrip: CGFloat = 62

    private var strokeDir: CGFloat = 0, strokeLen: CGFloat = 0, strokeStart: CGFloat = 0
    private var strokes: [(time: CGFloat, speed: CGFloat)] = []

    /// From the pointer to the feet. A paw strike reaches 40 units at 45 degrees, so it lands on the pointer.
    static let gap = CGSize(width: 22, height: 9)
    static let sideGrip = CGPoint(x: 30, y: 36), hangGrip: CGFloat = 84, perchGrip: CGFloat = 26
    static let acts: [Pose] = [.look, .joy, .groom, .starry, .ponder, .scratch, .shy, .speechless, .sulk, .fired, .love, .melt, .cry]
    static let lieAfter: CGFloat = 10, yawnAfter: CGFloat = 24, sleepAfter: CGFloat = 25.5

    init(cursor: CGPoint) {
        self.cursor = cursor
        pos = CGPoint(x: cursor.x + Brain.gap.width, y: cursor.y + Brain.gap.height)
    }

    mutating func press(_ button: Int) {
        guard !roams else { return }
        held.insert(button); tapped = (button, now + 0.3)
        taps = taps.filter { now - $0 < 2 } + [now]
        touch()
        if taps.count >= 7 { taps = []; force(.annoyed, 1.8) }
    }
    mutating func release(_ button: Int) { held.remove(button) }
    mutating func scroll() { guard !roams else { return }; scrollUntil = now + 0.35; touch() }
    mutating func meow() { force(.meow, 1.1) }

    private mutating func force(_ p: Pose, _ d: CGFloat) {
        if forced?.pose == .dizzy && p != .dizzy { return }
        forced = (p, now + d); touch()
    }

    private mutating func touch() {
        if pose == .sleep && forced == nil { forced = (.stretch, now + 1.3) }
        lastActive = now
    }

    /// `bounds` is where the cat's feet may be on the pointer's screen.
    mutating func tick(_ dt: CGFloat, cursor new: CGPoint, bounds: CGRect, grab newGrab: Grab? = nil) {
        now += dt; poseTime += dt; room = bounds
        let d = CGPoint(x: new.x - cursor.x, y: new.y - cursor.y), jump = hypot(d.x, d.y)
        if leaving || roams || !script.isEmpty {
            cursor = new; lastActive = now
            if let f = forced, now >= f.until { forced = nil }
            grab = nil; gripped = false; worked = 0; edge = nil
            sway += (min(max(-d.x / max(dt, 0.001) / 900, -1), 1) - sway) * min(1, dt * 10)
            for i in toys.indices { toys[i].tick(dt, pointer: new, room: bounds) }
            return pressed == nil ? play(dt) : dangle()
        }
        if jump > 0.5 {
            if jump / max(dt, 0.001) > 2500, [.lie, .look, .groom, .scratch].contains(pose) { forced = (.startled, now + 0.35) }
            touch()
        }
        cursor = new
        sway += (min(max(-d.x / max(dt, 0.001) / 900, -1), 1) - sway) * min(1, dt * 10)
        if let f = forced, now >= f.until { forced = nil }

        if newGrab == nil, let old = grab {
            // Let go: proud of a delivered file, worn out after real work on a window.
            if case .file = old { force(.proud, 1.4) } else if worked > 0.4 { force(.phew, 1.1) }
            pos.y = min(max(pos.y, bounds.minY), bounds.maxY)
        }
        if (grab == nil) != (newGrab == nil) { gripped = false; worked = 0; edge = nil; effort = 0 }
        grab = newGrab
        if let g = newGrab {
            work(g, dt, bounds)
        } else {
            trackShake(d.x)
            follow(dt, bounds)
        }
    }

    fileprivate mutating func set(_ next: Pose) { if next != pose { pose = next; poseTime = 0 } }

    // MARK: acting out a script

    enum Side: CaseIterable { case left, right, bottom, top }
    enum Game: CaseIterable {
        case stroll, zoomies, hunt, tail, yarn, groom, scratch, stretch, loaf, nap, trip
        case butterfly, flip, dance, sharpen, sneeze, slip, peek, belly, meerkat, beg, ponder
        case toyYarn, toyMouse, toyFeather, toyBox, toyBowl
    }
    private enum Act {
        case go(CGPoint, CGFloat) // speed
        case leap(from: CGPoint?, to: CGPoint, height: CGFloat, time: CGFloat, pose: Pose = .jump)
        case hold(Pose, CGFloat) // seconds
        case chase(Toy.Kind, CGFloat) // until it is there, or for so many seconds
        case pounce(Toy.Kind)
        case strike(Toy.Kind, Pose)
    }

    /// Where the feet may be on a screen, so that the whole cat stays visible.
    static func room(_ screen: CGRect) -> CGRect { CGRect(x: screen.minX + 42, y: screen.minY + 6, width: screen.width - 84, height: screen.height - 90) }

    /// The sides with no other screen behind them, or a leap out would land on that one.
    static func gates(of home: CGRect, among screens: [CGRect]) -> [Side] {
        let open = Side.allCases.filter { side in
            let beyond = switch side {
            case .left: CGRect(x: home.minX - 200, y: home.minY, width: 199, height: home.height)
            case .right: CGRect(x: home.maxX + 1, y: home.minY, width: 199, height: home.height)
            case .bottom: CGRect(x: home.minX, y: home.minY - 200, width: home.width, height: 199)
            case .top: CGRect(x: home.minX, y: home.maxY + 1, width: home.width, height: 199)
            }
            return !screens.contains { $0.intersects(beyond) }
        }
        return open.isEmpty ? Side.allCases : open
    }

    /// Leaps in from a side, near the pointer when it is going to follow it.
    mutating func enter(_ bounds: CGRect) {
        room = bounds; leaving = false; forced = nil; elapsed = 0
        script = [arrival(gates.randomElement()!, near: roams ? spot() : cursor)]
        if case let .leap(from?, _, _, _, _) = script[0] { pos = from }
    }
    /// Runs to the nearest side and leaps out. It is `gone` when that is done.
    mutating func leave() {
        leaving = true; forced = nil; elapsed = 0; pressed = nil; lifted = false
        let near = gates.min { hypot(rim($0).x - pos.x, rim($0).y - pos.y) < hypot(rim($1).x - pos.x, rim($1).y - pos.y) }!
        script = room.insetBy(dx: -60, dy: -60).contains(pos) ? departure(near) : []
    }
    mutating func stay() { leaving = false; script = []; lastActive = now }
    var gone: Bool { leaving && script.isEmpty }

    /// The user takes hold of the cat, and lets go of it. A press without a move is a stroke.
    mutating func pick() { if roams, !leaving { pressed = cursor } }
    mutating func putDown() {
        guard pressed != nil else { return }
        pressed = nil
        guard lifted else { return force(.purr, 2.6) }
        lifted = false; home = inside(pos); elapsed = 0
        script = [.leap(from: nil, to: inside(pos), height: 14, time: 0.25), .hold(.shock, 0.6), .hold(.look, 2.4)]
    }
    private mutating func dangle() {
        speed = 0; effort = 0
        if !lifted, hypot(cursor.x - pressed!.x, cursor.y - pressed!.y) > 6 { lifted = true; script = []; forced = nil; game = nil }
        guard lifted else { return }
        pos = CGPoint(x: cursor.x, y: cursor.y - Brain.scruffGrip * catScale)
        heading = facingRight ? 0.5 : -0.5
        set(.scruff)
    }

    /// Puts out a toy, for the cat to notice when the user did it just now.
    mutating func add(_ kind: Toy.Kind, notice: Bool) {
        let c = notice ? pos : CGPoint(x: room.midX, y: room.midY)
        toys.append(Toy(kind, at: inside(CGPoint(x: c.x + .random(in: 120...260) * (c.x < room.midX ? 1 : -1), y: c.y + .random(in: -120...120)))))
        if notice { self.notice(kind) }
    }
    mutating func notice(_ kind: Toy.Kind) {
        guard roams, !leaving, pressed == nil else { return }
        if case let .leap(_, to, _, _, _) = script.first, inside(to) == to { // lands first
            script = [script[0]] + acts(kind.game)
        } else if !airborne, inside(pos) == pos {
            elapsed = 0; script = acts(kind.game)
        } else { return }
        forced = nil; game = kind.game
    }
    fileprivate var airborne: Bool { if case .leap = script.first { true } else { false } }
    private func toy(_ k: Toy.Kind) -> Toy? { toys.first { $0.kind == k } }
    /// Where to stand to reach a toy.
    private func beside(_ t: Toy) -> CGPoint {
        let s: CGFloat = pos.x < t.pos.x ? -1 : 1
        return switch t.kind {
        case .box: t.pos
        case .feather: inside(CGPoint(x: t.pos.x + s * 10, y: t.pos.y - 70))
        default: inside(CGPoint(x: t.pos.x + s * Brain.gap.width, y: t.pos.y + Brain.gap.height))
        }
    }

    private func spot() -> CGPoint { CGPoint(x: .random(in: room.minX...room.maxX), y: .random(in: room.minY...room.maxY)) }
    private func inside(_ p: CGPoint) -> CGPoint { CGPoint(x: min(max(p.x, room.minX), room.maxX), y: min(max(p.y, room.minY), room.maxY)) }
    /// The last place to stand before a side, and the place beyond it where nothing of the cat shows.
    private func rim(_ s: Side) -> CGPoint {
        let p = inside(pos)
        return switch s {
        case .left: CGPoint(x: room.minX, y: p.y)
        case .right: CGPoint(x: room.maxX, y: p.y)
        case .bottom: CGPoint(x: p.x, y: room.minY)
        case .top: CGPoint(x: p.x, y: room.maxY)
        }
    }
    private func outside(_ s: Side, _ p: CGPoint) -> CGPoint {
        switch s {
        case .left: CGPoint(x: room.minX - 155, y: p.y)
        case .right: CGPoint(x: room.maxX + 155, y: p.y)
        case .bottom: CGPoint(x: p.x, y: room.minY - 140)
        case .top: CGPoint(x: p.x, y: room.maxY + 130)
        }
    }

    private func arrival(_ s: Side, near p: CGPoint) -> Act {
        var land = inside(p)
        switch s {
        case .left: land.x = room.minX + 110
        case .right: land.x = room.maxX - 110
        case .bottom: land.y = room.minY + 50
        case .top: land.y = min(land.y, room.maxY - 150)
        }
        let from = outside(s, land)
        // A quarter of the drop as height makes it start level and fall freely.
        return .leap(from: from, to: land, height: s == .top ? (from.y - land.y) / 4 : 90, time: s == .top ? 0.75 : 0.65)
    }
    private func departure(_ s: Side) -> [Act] {
        let edge = rim(s)
        return [.go(edge, max(hypot(edge.x - pos.x, edge.y - pos.y) / 0.9, 600)), .hold(.stalk, 0.25),
                .leap(from: nil, to: outside(s, edge), height: s == .top ? 25 : 55, time: 0.5)]
    }

    private mutating func nextGame() -> [Act] {
        if inside(pos) != pos { return [.go(inside(pos), 600)] } // not `contains`, which leaves out the far edges
        let out = toys.map(\.kind.game).filter { $0 != game }
        let alone = Game.allCases.filter { g in
            switch g {
            case .toyYarn, .toyMouse, .toyFeather, .toyBox, .toyBowl: false
            case .yarn: g != game && toy(.yarn) == nil
            case .peek: g != game && !Set(gates).isDisjoint(with: [.left, .right])
            default: g != game
            }
        }
        game = (out.isEmpty || Bool.random() ? alone : out).randomElement()!
        var back: [Act] = []
        if let h = home {
            let far = hypot(h.x - pos.x, h.y - pos.y)
            if far > 320 { back = [.go(near(120), far > 600 ? 500 : 90)] }
        }
        return back + acts(game!)
    }

    private func near(_ r: CGFloat) -> CGPoint {
        let c = home ?? pos, r = home == nil ? r : min(r, 280)
        return inside(CGPoint(x: c.x + .random(in: -r...r), y: c.y + .random(in: -r...r) / 2))
    }

    private func acts(_ game: Game) -> [Act] {
        let mid: CGFloat = pos.x < room.midX ? 1 : -1, acts: [Act]
        func on(_ dx: CGFloat) -> CGPoint { inside(CGPoint(x: pos.x + dx * mid, y: pos.y)) } // towards the middle, where there is room
        switch game {
        case .stroll: acts = [.go(near(450), 90), .hold(.look, 2.4), .go(near(300), 90)]
        case .zoomies: acts = (0..<4).map { _ in .go(spot(), 900) } + [.hold(.phew, 1.1)]
        case .hunt:
            acts = [.go(on(60), 60), .hold(.stalk, 1.8), .leap(from: nil, to: on(230), height: min(60, room.maxY - pos.y), time: 0.5), .hold(.bothPaws, 0.6), .hold(.proud, 1.4)]
        case .tail: acts = [.hold(.tail, 2.6), .hold(.dizzy, 3.6)]
        case .yarn: acts = [.hold(.yarn, 7)]
        case .groom: acts = [.hold(.groom, 4)]
        case .scratch: acts = [.hold(.scratch, 2)]
        case .stretch: acts = [.hold(.stretch, 1.3)]
        case .loaf: acts = [.hold(.lie, .random(in: 8...16))]
        case .nap: acts = [.hold(.lie, 3), .hold(.yawn, 1.4), .hold(.sleep, .random(in: 20...40)), .hold(.stretch, 1.3)]
        case .trip:
            let out = gates.randomElement()!, back = gates.filter { $0 != out }.randomElement() ?? out
            acts = departure(out) + [.hold(.sit, .random(in: 3...8)), arrival(back, near: spot())]
        case .butterfly: acts = [.hold(.butterfly, 4), .go(on(80), 90), .hold(.butterfly, 4)]
        case .flip: acts = [.leap(from: nil, to: on(100), height: min(70, room.maxY - pos.y), time: 0.7, pose: .flip), .hold(.proud, 1.4)]
        case .dance: acts = [.hold(.dance, 5)]
        case .sharpen: acts = [.hold(.sharpen, 4)]
        case .sneeze: acts = [.hold(.sneeze, 1.8), .hold(.annoyed, 0.8)]
        case .slip: acts = [.go(on(260), 700), .leap(from: nil, to: on(390), height: 0, time: 0.55, pose: .slip), .hold(.slip, 0.9), .hold(.cry, 2.4)]
        case .peek:
            let side = gates.filter { $0 == .left || $0 == .right }.randomElement()!, edge = rim(side), hidden = outside(side, edge)
            let half = CGPoint(x: edge.x + (side == .left ? -34 : 34), y: edge.y)
            acts = departure(side) + [.hold(.sit, 1), .go(half, 110), .hold(.look, 2.4), .go(hidden, 500), .hold(.sit, 1), arrival(side, near: pos)]
        case .belly: acts = [.hold(.belly, .random(in: 6...12))]
        case .meerkat: acts = [.hold(.meerkat, 4)]
        case .beg: acts = [.hold(.beg, 4)]
        case .ponder: acts = [.hold(.ponder, 6)]
        case .toyYarn: acts = (0..<4).flatMap { _ in [.chase(.yarn, 3), .strike(.yarn, Bool.random() ? .leftPaw : .rightPaw)] } + [.hold(.proud, 1.4)]
        case .toyMouse: acts = [.chase(.mouse, 3), .hold(.stalk, 0.9), .chase(.mouse, 0.5), .pounce(.mouse), .strike(.mouse, .bothPaws), .hold(.joy, 2)]
        case .toyFeather: acts = (0..<3).flatMap { _ in [.chase(.feather, 2), .pounce(.feather), .strike(.feather, .reach)] }
        case .toyBox:
            let box = toy(.box)!.pos
            acts = [.chase(.box, 6), .pounce(.box), .hold(.boxed, 9)] + (Bool.random() ? [.hold(.boxNap, 14)] : []) + [.leap(from: nil, to: inside(CGPoint(x: box.x + (box.x < room.midX ? 110 : -110), y: box.y)), height: 45, time: 0.45)]
        case .toyBowl: acts = [.chase(.bowl, 6), .hold(.starry, 1.2), .hold(.eat, 5), .hold(.groom, 2.9), .hold(.love, 2.4)]
        }
        // Between games it often shows how it feels.
        let feelings: [Pose] = [.joy, .starry, .love, .speechless, .melt, .fired, .shy, .sulk, .cry]
        return acts + (Bool.random() ? [.hold(feelings.randomElement()!, 3)] : []) + [.hold(.sit, .random(in: 2...6))]
    }

    private mutating func play(_ dt: CGFloat) {
        speed = 0; effort = 0
        if script.isEmpty { if leaving { return }; script = nextGame(); elapsed = 0 }
        if let f = forced, !leaving, !airborne { return set(f.pose) }
        // A waved feather gets it up from any rest.
        if !leaving, case .hold(.sit, _) = script[0], elapsed > 1, let t = toy(.feather), t.waved > 400 { notice(.feather) }
        let needs: Toy.Kind? = switch script[0] {
        case let .chase(k, _), let .pounce(k), let .strike(k, _): k
        case .hold(.boxed, _), .hold(.boxNap, _): .box
        case .hold(.eat, _): .bowl
        default: nil
        }
        if let k = needs, toy(k) == nil || k == .box && toy(k)!.held != nil { script = []; return } // taken away
        if elapsed == 0 {
            leapFrom = pos
            if case let .pounce(k) = script[0] {
                let to = beside(toy(k)!), far = hypot(to.x - pos.x, to.y - pos.y)
                script[0] = far > 350 ? .chase(k, 2) : .leap(from: nil, to: to, height: min(40, max(room.maxY - pos.y, 0)), time: 0.3 + far / 900)
            }
            if case let .strike(k, _) = script[0], let i = toys.firstIndex(where: { $0.kind == k }) {
                let to = beside(toys[i])
                if hypot(to.x - pos.x, to.y - pos.y) < 60 { facingRight = toys[i].pos.x > pos.x; toys[i].hit(from: pos) }
            }
        }
        elapsed += dt
        let done: Bool
        switch script[0] {
        case let .go(goal, v):
            done = walk(to: goal, v, dt) < 0.5
        case let .chase(k, time):
            let t = toy(k)!, to = beside(t), far = hypot(to.x - pos.x, to.y - pos.y)
            done = walk(to: to, far < 160 && (k == .box || k == .bowl) ? 130 : 520, dt) < 3 || elapsed >= time
            if done { facingRight = t.pos.x > pos.x }
        case .pounce: done = true // became a leap above
        case let .strike(_, p):
            heading = facingRight ? .pi / 4 : -.pi / 4
            set(p)
            done = elapsed >= 0.5
        case let .leap(from, to, height, time, p):
            let a = from ?? leapFrom, u = min(elapsed / time, 1), old = pos
            pos = u == 1 ? to : CGPoint(x: a.x + (to.x - a.x) * u, y: a.y + (to.y - a.y) * u + 4 * height * u * (1 - u))
            speed = hypot(pos.x - old.x, pos.y - old.y) / max(dt, 0.001)
            if abs(to.x - a.x) > 4 { facingRight = to.x > a.x }
            heading = (abs(to.x - a.x) > 4 && p != .slip ? 1.35 : 0.8) * (facingRight ? 1 : -1)
            effort = min(max((to.y - a.y + 4 * height * (1 - 2 * u)) / time / 600, -1), 1)
            set(p)
            done = u >= 1
        case let .hold(p, time):
            if p == .tail { heading += dt * 9; speed = 300 } else { heading = facingRight ? .pi / 4 : -.pi / 4 }
            set(p)
            done = elapsed >= time
        }
        if done { script.removeFirst(); elapsed = 0 }
    }

    /// Takes a step and returns how far there is still to go.
    private mutating func walk(to goal: CGPoint, _ v: CGFloat, _ dt: CGFloat) -> CGFloat {
        let gx = goal.x - pos.x, gy = goal.y - pos.y
        if abs(gx) > 4 { facingRight = gx > 0 }
        if hypot(gx, gy) > 0.5 { heading = atan2(gx, -gy * 1.5) }
        move(to: goal, v, dt)
        set(v > 420 ? .run : .walk)
        return hypot(goal.x - pos.x, goal.y - pos.y)
    }

    // MARK: following the pointer

    private mutating func follow(_ dt: CGFloat, _ bounds: CGRect) {
        // Swap sides only once the pointer is clearly past the cat, or when there is no room.
        if (pos.x - cursor.x) * side < -20 { side = -side }
        if !(bounds.minX...bounds.maxX).contains(cursor.x + side * Brain.gap.width) { side = -side }
        let goal = CGPoint(x: min(max(cursor.x + side * Brain.gap.width, bounds.minX), bounds.maxX),
                           y: min(max(cursor.y + Brain.gap.height, bounds.minY), bounds.maxY))
        let gx = goal.x - pos.x, dist = hypot(gx, goal.y - pos.y)
        moving = dist > (moving ? 3 : 14)
        speed = 0
        if moving, ![.dizzy, .stretch, .startled].contains(forced?.pose) { move(to: goal, min(max(dist * 7, 60), 3200), dt) }
        if speed > 0 && abs(gx) > 4 { facingRight = gx > 0 } else if !moving { facingRight = side < 0 }
        // Up and down count for more than on a flat page, or a level run would never look level.
        heading = speed > 0 ? atan2(gx, -(goal.y - pos.y) * 1.5) : facingRight ? .pi / 4 : -.pi / 4
        set(choose())
    }

    private mutating func move(to goal: CGPoint, _ v: CGFloat, _ dt: CGFloat) {
        let gx = goal.x - pos.x, gy = goal.y - pos.y, dist = hypot(gx, gy)
        guard dist > 0 else { return }
        speed = v
        let step = min(v * dt, dist)
        pos.x += gx / dist * step; pos.y += gy / dist * step
    }

    private mutating func choose() -> Pose {
        let idle = now - lastActive
        if idle < 0.1 { if wasIdle { idleActs += 1 }; wasIdle = false } else if idle > 4 { wasIdle = true }
        if let f = forced { return f.pose }
        if held.contains(2) || held.isSuperset(of: [0, 1]) || (tapped.button == 2 && now < tapped.until) { return .bothPaws }
        if speed > (pose == .run ? 260 : 420) { return .run } // a drag across the screen still has to look like running
        if held.contains(0) || (tapped.button == 0 && now < tapped.until) { return .leftPaw }
        if held.contains(1) || (tapped.button == 1 && now < tapped.until) { return .rightPaw }
        if now < scrollUntil { return .roll }
        if speed > 0 { return .walk }
        if idle > Brain.sleepAfter { return .sleep }
        if idle > Brain.yawnAfter { return .yawn }
        if idle > Brain.lieAfter { return .lie }
        if (3...5.2).contains(idle) { return Brain.acts[idleActs * 2 % Brain.acts.count] }
        if (6.4...8.6).contains(idle) { return Brain.acts[(idleActs * 2 + 1) % Brain.acts.count] }
        return .sit
    }

    // MARK: helping with a drag

    private mutating func work(_ g: Grab, _ dt: CGFloat, _ bounds: CGRect) {
        var goal = CGPoint.zero, next = Pose.carry, along: CGFloat = 0
        switch g {
        case let .side(p, outward):
            let reach = Brain.sideGrip.x * catScale
            // Stand outside the window and haul; with no room there, stand inside and shove.
            let o = (bounds.minX - 12...bounds.maxX + 12).contains(p.x + outward * reach) ? outward : -outward
            goal = CGPoint(x: p.x + o * reach, y: p.y - Brain.sideGrip.y * catScale)
            along = (p.x - (edge?.x ?? p.x)) * -o
            edge = p; next = .tug
            if gripped || abs(goal.x - pos.x) < 30 { facingRight = o < 0 } else { facingRight = goal.x > pos.x }
        case let .bottom(p), let .top(p):
            var hang = p.y - Brain.hangGrip * catScale > bounds.minY - 6
            if case .top = g { hang = p.y > bounds.maxY }
            if !gripped { facingRight = pos.x < cursor.x }
            let dir: CGFloat = facingRight ? 1 : -1
            goal = hang ? CGPoint(x: p.x, y: p.y - Brain.hangGrip * catScale) : CGPoint(x: p.x - dir * Brain.perchGrip * catScale, y: p.y)
            along = p.y - (edge?.y ?? p.y)
            edge = p; next = hang ? .hang : .perch
        case .file:
            goal = CGPoint(x: cursor.x, y: cursor.y - Brain.hangGrip * catScale - 10)
            if abs(sway) > 0.08 { facingRight = sway < 0 }
        }
        let v = min(max(along / max(dt, 0.001) / 160, -1), 1)
        effort += (v - effort) * min(1, dt * 9)
        worked += abs(effort) * dt
        lastActive = now

        let from = pos
        if gripped { pos = goal } else {
            let dist = hypot(goal.x - pos.x, goal.y - pos.y)
            move(to: goal, max(dist * 14, 700), dt)
            gripped = hypot(goal.x - pos.x, goal.y - pos.y) < 4
        }
        speed = hypot(pos.x - from.x, pos.y - from.y) / max(dt, 0.001)
        let turn: CGFloat = switch next { case .tug: 1.2; case .perch: 0.9; case .carry: min(abs(sway) * 2, 0.7); default: 0 }
        heading = gripped ? turn * (facingRight ? 1 : -1) : atan2(goal.x - from.x, -(goal.y - from.y) * 1.5)
        set(gripped ? next : .run)
    }

    /// Four direction changes within a second is a shake: gentle makes it purr, hard makes it dizzy.
    private mutating func trackShake(_ dx: CGFloat) {
        guard abs(dx) > 0.5 else { return }
        let dir: CGFloat = dx > 0 ? 1 : -1
        if dir != strokeDir {
            if strokeLen > 40 { strokes.append((now, strokeLen / max(now - strokeStart, 0.016))) }
            strokeDir = dir; strokeLen = 0; strokeStart = now
        }
        strokeLen += abs(dx)
        strokes.removeAll { now - $0.time > 1 }
        guard strokes.count >= 4 else { return }
        let mean = strokes.reduce(0) { $0 + $1.speed } / CGFloat(strokes.count)
        strokes.removeAll()
        mean > 2200 ? force(.dizzy, 3.6) : force(.purr, 2.6)
    }
}

private extension Brain { mutating func pretend(_ p: Pose) { set(p) } }

func selfTest() {
    setlinebuf(stdout) // keep the passed lines visible when a check traps
    let screen = CGRect(x: 40, y: 10, width: 1400, height: 800)
    var at = CGPoint(x: 600, y: 400)
    func run(_ b: inout Brain, _ seconds: CGFloat, move: ((CGFloat) -> CGPoint)? = nil, grab: ((CGFloat) -> Grab)? = nil) {
        for i in 0..<Int(seconds * 60) {
            let t = CGFloat(i) / 60
            if let p = move?(t) { at = p }
            b.tick(1 / 60, cursor: at, bounds: screen, grab: grab?(t))
        }
    }
    func check(_ ok: Bool, _ what: String) { if !ok { print("FAILED  \(what)"); exit(1) }; print("ok  \(what)") }

    var b = Brain(cursor: at)
    run(&b, 1); check(b.pose == .sit, "sits when idle")
    b.press(0); run(&b, 0.1); check(b.pose == .leftPaw, "left click")
    run(&b, 1); check(b.pose == .leftPaw, "paw stays out while held")
    b.release(0); run(&b, 0.1); check(b.pose == .sit, "paw returns")
    b.press(1); b.release(1); run(&b, 0.1); check(b.pose == .rightPaw, "a quick right click is still visible")
    run(&b, 1); b.press(2); run(&b, 0.1); check(b.pose == .bothPaws, "middle click"); b.release(2)
    run(&b, 1); b.scroll(); run(&b, 0.1); check(b.pose == .roll, "scroll")
    run(&b, 1); b.meow(); run(&b, 0.2); check(b.pose == .meow, "volume"); run(&b, 3)
    for _ in 0..<7 { b.press(0); b.release(0); run(&b, 0.1) }; check(b.pose == .annoyed, "click spam annoys it"); run(&b, 2)
    at = CGPoint(x: 1200, y: 300); run(&b, 0.1); check(b.pose == .run && b.facingRight, "runs right")
    run(&b, 3); check(hypot(b.pos.x - at.x, b.pos.y - at.y) < 90, "catches up")
    at = CGPoint(x: 1439, y: 5); run(&b, 3); check(screen.insetBy(dx: -1, dy: -1).contains(b.pos), "stays on screen in the corner")
    at = CGPoint(x: 600, y: 400); run(&b, 3)
    var seen = Set<Pose>(); for _ in 0..<540 { run(&b, 1 / 60); seen.insert(b.pose) }
    check(seen.intersection(Brain.acts).count == 2, "fidgets twice while waiting")
    run(&b, 2); check(b.pose == .lie, "lies down"); at.x += 400; run(&b, 0.1); check(b.pose == .startled, "a sudden jump startles it"); run(&b, 3)
    run(&b, 21.5); check(b.pose == .yawn, "yawns"); run(&b, 5); check(b.pose == .sleep, "sleeps")
    at.x += 5; run(&b, 0.1); check(b.pose == .stretch, "stretches on waking"); run(&b, 2)
    at = CGPoint(x: 600, y: 400); run(&b, 3)
    run(&b, 1.2, move: { CGPoint(x: 600 + 60 * sin($0 * 20), y: 400) }); check(b.pose == .purr, "gentle shake"); run(&b, 4)
    run(&b, 0.9, move: { CGPoint(x: 600 + 250 * sin($0 * 25), y: 400) }); check(b.pose == .dizzy, "hard shake")
    run(&b, 9.2); check(b.pose == .sit, "recovers")

    // Window edges. The paws must stay on the edge once it has a grip.
    func side(_ x: CGFloat, _ v: CGFloat, _ o: CGFloat) -> (CGFloat) -> Grab { { .side(CGPoint(x: x + v * $0, y: 400), outward: o) } }
    b.press(0)
    run(&b, 1.5, grab: side(620, 200, 1)); check(b.pose == .tug && !b.facingRight && b.effort < -0.5, "hauls the right edge outwards")
    check(abs(b.pos.x - Brain.sideGrip.x * catScale - (620 + 200 * 89 / 60)) < 0.5, "paws are on the edge")
    run(&b, 1, grab: side(917, -200, 1)); check(b.effort > 0.5, "shoves it back in")
    run(&b, 1, grab: side(717, 0, 1)); check(abs(b.effort) < 0.05, "rests while the edge rests")
    b.release(0); run(&b, 0.2); check(b.pose == .phew, "worn out after resizing"); run(&b, 2)
    run(&b, 1, grab: side(1439, 0, 1)); check(b.pose == .tug && b.facingRight, "works from inside at the screen edge"); run(&b, 3)
    run(&b, 1, grab: { _ in .bottom(CGPoint(x: 600, y: 300)) }); check(b.pose == .hang, "hangs from a bottom edge")
    run(&b, 1, grab: { _ in .bottom(CGPoint(x: 600, y: 20)) }); check(b.pose == .perch, "stands on it when there is no room below")
    run(&b, 1, grab: { _ in .top(CGPoint(x: 600, y: 500)) }); check(b.pose == .perch, "stands on a top edge"); run(&b, 3)
    run(&b, 1, grab: { _ in .file }); check(b.pose == .carry, "carries a file"); run(&b, 0.2); check(b.pose == .proud, "proud of the delivery")

    // Coming, going and playing alone.
    func shows(_ p: CGPoint) -> Bool { screen.insetBy(dx: -41, dy: -5).contains(p) }
    for side in Brain.Side.allCases {
        b = Brain(cursor: at); b.gates = [side]; b.enter(screen)
        check(!shows(b.pos), "starts out of sight, \(side)")
        run(&b, 0.3); check(b.pose == .jump, "leaps in, \(side)")
        run(&b, 3); check(b.pose == .sit && hypot(b.pos.x - at.x, b.pos.y - at.y) < 40, "then joins the pointer, \(side)")
        b.leave(); run(&b, 1.8); check(b.gone && !shows(b.pos), "is gone within two seconds, \(side)")
    }
    b.stay(); run(&b, 2); check(!b.gone && b.pose == .sit, "comes back when called while leaving")
    let left = CGRect(x: 0, y: 0, width: 1440, height: 900), right = CGRect(x: 1440, y: 100, width: 1920, height: 1080)
    check(Brain.gates(of: left, among: [left, right]) == [.left, .bottom, .top], "does not leap onto the next screen")

    b = Brain(cursor: at); b.roams = true; b.enter(screen); run(&b, 1)
    var games = Set<Brain.Game>(), rest = 0, out = 0, ticks = 0, strayed = false
    for _ in 0..<(60 * 60 * 20) { // an hour, with the pointer rushing about
        at = CGPoint(x: .random(in: 40...1440), y: .random(in: 10...810)); b.tick(1 / 20, cursor: at, bounds: screen, grab: .file)
        ticks += 1; if let g = b.game { games.insert(g) }
        if b.speed == 0 { rest += 1 }
        if !shows(b.pos) { out += 1; strayed = strayed || ![.trip, .peek].contains(b.game) }
    }
    check(games.count == Brain.Game.allCases.count - Toy.Kind.allCases.count, "plays every game that needs no toy")
    check(!strayed && out > 0, "only leaves the screen on a trip")
    check(rest * 3 > ticks * 2, "rests more than it moves (\(rest * 100 / ticks)%)")
    while b.speed > 0 || !shows(b.pos) || b.pose == .jump { run(&b, 0.1) }
    b.press(0); b.release(0); run(&b, 0.05); check(b.pose != .purr && b.pose != .leftPaw, "ignores clicks elsewhere")
    while b.airborne { run(&b, 0.1) } // it purrs only once it has landed
    b.pick(); b.putDown(); run(&b, 0.05); check(b.pose == .purr, "purrs when clicked"); run(&b, 3)

    // Carried by the user.
    at = b.pos; run(&b, 0.02); b.pick(); run(&b, 0.5, move: { _ in CGPoint(x: 900, y: 500) })
    check(b.pose == .scruff && abs(b.pos.x - 900) < 1, "dangles from the pointer")
    let put = b.pos; b.putDown(); run(&b, 1); check(b.pose == .look && b.pos == put, "stays where it is put")
    var close = 0; for _ in 0..<(20 * 60 * 20) { b.tick(1 / 20, cursor: at, bounds: screen); if hypot(b.pos.x - put.x, b.pos.y - put.y) < 420 { close += 1 } }
    check(close > 20 * 60 * 15, "stays around there (\(close / 240)% of the time)")
    run(&b, 0.02); b.pick(); run(&b, 0.5, move: { _ in CGPoint(x: 5, y: 0) }); b.putDown(); run(&b, 1); check(shows(b.pos), "is put back inside the screen")

    // Toys.
    var ball = Toy(.yarn, at: CGPoint(x: 700, y: 400)), way = CGFloat(0)
    ball.hold(from: CGPoint(x: 700, y: 400))
    for i in 1...10 { ball.tick(1 / 60, pointer: CGPoint(x: 700 + 25 * i, y: 400), room: screen) }
    ball.release(); for _ in 0..<600 { let x = ball.pos.x; ball.tick(1 / 60, pointer: .zero, room: screen); way += abs(ball.pos.x - x); precondition(screen.insetBy(dx: -1, dy: -1).contains(ball.pos)) }
    check(way > 500 && !ball.moving, "a thrown ball rolls, bounces and stops")
    for kind in Toy.Kind.allCases {
        b = Brain(cursor: at); b.roams = true; b.enter(screen); run(&b, 0.3); at = CGPoint(x: 700, y: 400) // on its way in, or it might just be leaving on a trip
        run(&b, 0.02); b.add(kind, notice: true); var seen = Set<Pose>(), hit = false
        for _ in 0..<(60 * 14) { b.tick(1 / 60, cursor: at, bounds: screen); seen.insert(b.pose); hit = hit || (b.toys[0].vel != .zero) || b.toys[0].angle != 0 }
        let want: Pose = switch kind { case .yarn: .run; case .mouse: .bothPaws; case .feather: .reach; case .box: .boxed; case .bowl: .eat }
        check(seen.contains(want) && (hit || kind == .box || kind == .bowl), "plays with the \(kind)")
    }
    b = Brain(cursor: at); b.roams = true; b.enter(screen); run(&b, 0.3); b.add(.box, notice: true)
    for _ in 0..<600 where b.pose != .boxed { run(&b, 1 / 60) }
    check(b.pose == .boxed && b.pos == b.toys[0].pos, "sits in the box"); b.toys = []; run(&b, 0.1); check(b.pose != .boxed, "gets up when the box is taken away")
    b = Brain(cursor: at); b.roams = true; b.enter(screen); run(&b, 0.3); b.add(.bowl, notice: true); run(&b, 8); check(b.pose == .eat || b.pose == .groom, "notices a toy even in mid-leap")
    b = Brain(cursor: at); b.roams = true; b.enter(screen); run(&b, 1); b.add(.feather, notice: false); b.pick(); b.putDown(); var hops = 0
    for i in 0..<(60 * 60) { at = CGPoint(x: 700 + 250 * sin(CGFloat(i) / 12), y: 450); b.tick(1 / 60, cursor: at, bounds: screen); if b.pose == .reach { hops += 1 } }
    check(hops > 60, "leaps at a waved feather"); at = CGPoint(x: 700, y: 400)
    b = Brain(cursor: at); b.roams = true; b.enter(screen); run(&b, 0.3); for k in Toy.Kind.allCases { b.add(k, notice: false) }
    games = []
    let every = Set(Brain.Game.allCases).subtracting([.yarn]) // its own ball stays away when there is a real one
    for _ in 0..<(60 * 60 * 20 * 10) where !every.isSubset(of: games) { b.tick(1 / 20, cursor: at, bounds: screen); if let g = b.game { games.insert(g) } }
    check(games == every, "plays with every toy and still plays alone (missing \(every.symmetricDifference(games)))")
    b.roams = false; at = CGPoint(x: 600, y: 400); run(&b, 5); check(hypot(b.pos.x - at.x, b.pos.y - at.y) < 40, "follows again")

    let cat = try! Cat(scripts: Bundle.main.resourceURL!)
    b = Brain(cursor: at); run(&b, 1)
    func loop() -> [Cat.Picture] { (0..<80).map { _ in cat.picture(0.05, b, scale: 2) } }
    for _ in 0..<20 { _ = cat.picture(0.05, b, scale: 2) } // settle into the pose
    // The system may empty the cache when memory is short, so one clean round out of five is enough.
    let reused = (0..<5).contains { _ in
        let first = loop(), second = loop(), kinds = Set(first.map(ObjectIdentifier.init))
        return kinds.count == 40 && kinds == Set(second.map(ObjectIdentifier.init))
    }
    check(reused, "a sitting cat reuses its pictures")

    var drawn = Set<ObjectIdentifier>(), kept = [Cat.Picture]()
    for p in Pose.allCases {
        b.pretend(p); var picture = cat.picture(0.05, b, scale: 1)
        for _ in 0..<12 { picture = cat.picture(0.05, b, scale: 1) }
        precondition(picture.frame.width > 40 && picture.frame.height > 40, "\(p) is empty")
        drawn.insert(ObjectIdentifier(picture)); kept.append(picture)
    }
    check(drawn.count == Pose.allCases.count, "draws every pose, each with its own pictures")

    let w = CGRect(x: 100, y: 100, width: 400, height: 300)
    func edge(_ to: CGRect, _ x: CGFloat, _ y: CGFloat) -> DragWatcher.Edge? { DragWatcher.edge(from: w, to: to, start: CGPoint(x: x, y: y)) }
    check(edge(CGRect(x: 150, y: 100, width: 400, height: 300), 300, 399) == nil, "a window move is not a resize")
    check(edge(CGRect(x: 100, y: 100, width: 420, height: 300), 501, 250) == .right, "finds the right edge")
    check(edge(CGRect(x: 90, y: 100, width: 410, height: 300), 99, 250) == .left, "finds the left edge")
    check(edge(CGRect(x: 100, y: 80, width: 400, height: 320), 300, 99) == .bottom, "finds the bottom edge")
    check(edge(CGRect(x: 100, y: 100, width: 400, height: 320), 300, 401) == .top, "finds the top edge")
    check(edge(CGRect(x: 100, y: 80, width: 400, height: 320), 499, 101) == .right, "a corner counts as its side")
}

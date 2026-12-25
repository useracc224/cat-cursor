import AppKit
import QuartzCore

final class App: NSObject, NSApplicationDelegate, NSMenuItemValidation {
    var brain = Brain(cursor: NSEvent.mouseLocation)
    private(set) var drag = DragWatcher()
    /// Where the pointer is. Replaceable so the cat can be tried without moving the real mouse.
    var pointer: () -> CGPoint = { NSEvent.mouseLocation }

    private var roams: Bool {
        get { UserDefaults.standard.bool(forKey: "roams") }
        set { UserDefaults.standard.set(newValue, forKey: "roams") }
    }
    private var toysOut: [Toy.Kind] {
        get { (UserDefaults.standard.stringArray(forKey: "toys") ?? []).compactMap(Toy.Kind.init) }
        set { UserDefaults.standard.set(newValue.map(\.rawValue), forKey: "toys") }
    }
    private let cat: Cat, layer = CALayer()
    private var drawn: (time: CFTimeInterval, pose: Pose?) = (0, nil), placed = CGPoint(x: CGFloat.infinity, y: 0)
    let window = overlay(canvas, level: NSWindow.Level.screenSaver.rawValue), view = GrabView()
    private(set) var toys: [Toy.Kind: ToyWindow] = [:]
    private let toyMenu = NSMenu()
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let sound = meowSound()
    private var volume: VolumeWatcher?
    private var monitor: Any?
    private var timer: Timer?
    private var last = CACurrentMediaTime()
    private var screens = NSScreen.screens.map(\.frame) // kept, because asking on every tick cost as much as the drawing
    private var home = CGRect.null // the screen the cat is on
    private var quitting = false
    private var muted = UserDefaults.standard.bool(forKey: "muted")

    init(cat: Cat) { self.cat = cat }

    func applicationDidFinishLaunching(_ n: Notification) {
        window.contentView = view; view.wantsLayer = true
        view.layer!.addSublayer(layer)
        view.down = { [weak self] in self?.brain.pick() }; view.up = { [weak self] in self?.brain.putDown() }
        layer.actions = ["contents": NSNull(), "bounds": NSNull(), "position": NSNull()]

        item.button?.title = "🐱"
        let menu = NSMenu()
        menu.addItem(withTitle: "Hiện mèo", action: #selector(toggleCat), keyEquivalent: "").state = .on
        menu.addItem(.separator())
        for (tag, title) in ["Theo chuột", "Tự đi chơi"].enumerated() {
            let i = menu.addItem(withTitle: title, action: #selector(setMode), keyEquivalent: "")
            i.tag = tag; i.state = roams == (tag == 1) ? .on : .off
        }
        menu.addItem(withTitle: "Đồ chơi", action: nil, keyEquivalent: "").submenu = toyMenu
        for (tag, kind) in Toy.Kind.allCases.enumerated() {
            let i = toyMenu.addItem(withTitle: kind.title, action: #selector(toggleToy), keyEquivalent: "")
            i.tag = tag; i.target = self; i.state = toysOut.contains(kind) ? .on : .off
        }
        menu.addItem(.separator())
        menu.addItem(withTitle: "Tiếng meow", action: #selector(toggleSound), keyEquivalent: "").state = muted ? .off : .on
        menu.addItem(.separator())
        menu.addItem(withTitle: "Mèo của bitan paul (@bitan_builds) trên X", action: #selector(openAuthor), keyEquivalent: "")
        menu.addItem(withTitle: "Thoát", action: #selector(quit), keyEquivalent: "q")
        menu.items.forEach { $0.target = self }
        item.menu = menu

        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            self?.screens = NSScreen.screens.map(\.frame)
        }
        volume = VolumeWatcher { [weak self] in self?.meow() }
        start()
    }

    private func start() {
        // Mouse events, unlike key events, need no Accessibility permission here.
        monitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .leftMouseUp, .rightMouseDown, .rightMouseUp, .otherMouseDown, .otherMouseUp, .scrollWheel]) { [weak self] e in
            guard let self else { return }
            switch e.type {
            case .leftMouseDown: e.modifierFlags.contains(.control) ? self.brain.press(1) : self.leftDown()
            case .leftMouseUp: self.leftUp()
            case .rightMouseDown: self.brain.press(1)
            case .rightMouseUp: self.brain.release(1)
            case .otherMouseDown: self.brain.press(2)
            case .otherMouseUp: self.brain.release(2)
            default: if e.scrollingDeltaY != 0 || e.scrollingDeltaX != 0 { self.brain.scroll() }
            }
        }
        last = CACurrentMediaTime()
        brain = Brain(cursor: pointer()); brain.roams = roams; drag.ended()
        home = .null; findHome(pointer())
        brain.enter(Brain.room(home))
        window.orderFrontRegardless()
        layOutToys()
        tick()
    }

    /// A cat that follows is on the pointer's screen. One that roams stays where it is while that screen exists.
    private func findHome(_ mouse: CGPoint) {
        if brain.roams && !brain.lifted && screens.contains(home) { return }
        guard let f = screens.first(where: { NSMouseInRect(mouse, $0, false) }) ?? screens.first, f != home else { return }
        home = f; brain.gates = Brain.gates(of: f, among: screens)
    }

    func leftDown() { brain.press(0); if !roams { drag.began(at: pointer()) } }
    func leftUp() { brain.release(0); brain.release(1); drag.ended() }

    private func tick() {
        let now = CACurrentMediaTime(), mouse = pointer(), dt = min(now - last, 0.1)
        last = now
        findHome(mouse)
        if !home.isNull { brain.tick(dt, cursor: mouse, bounds: Brain.room(home), grab: roams ? nil : drag.update(at: mouse)) }
        if brain.gone { return hide() }
        if brain.pos != placed { placed = brain.pos; window.setFrameOrigin(CGPoint(x: placed.x - feet.x, y: placed.y - feet.y)) }
        for t in brain.toys { toys[t.kind]?.show(t, mouse: mouse, inUse: t.kind == .box && (brain.pose == .boxed || brain.pose == .boxNap)) }
        window.passes(!(brain.roams && !brain.leaving && (brain.lifted || onCat(mouse))))
        // Redrawing costs far more than moving the window, so the art runs slower than the motion.
        let calm = [.sit, .lie, .sleep].contains(brain.pose), idling = [.look, .groom, .scratch, .yawn, .stalk, .tail, .yarn, .butterfly, .dance, .sharpen, .belly, .meerkat, .beg, .eat, .boxed, .boxNap, .ponder, .joy, .cry, .starry, .love, .shock, .speechless, .melt, .fired, .shy, .sulk].contains(brain.pose)
        let fps: Double = calm ? 10 : idling ? 20 : 30
        if brain.pose != drawn.pose || now - drawn.time >= 1 / fps - 0.004 { render(now) }
        timer = Timer(timeInterval: brain.lifted || brain.toys.contains(where: \.moving) ? 1 / 60 : calm || idling ? 1 / 20 : brain.speed > 150 ? 1 / 60 : 1 / 30, // each window move is costly too
                      repeats: false) { [weak self] _ in self?.tick() }
        RunLoop.main.add(timer!, forMode: .common)
    }

    /// Whether the pointer is on the cat itself, not on the empty part of its window.
    private func onCat(_ p: CGPoint) -> Bool {
        let at = CGPoint(x: p.x - window.frame.minX - layer.frame.minX, y: p.y - window.frame.minY - layer.frame.minY)
        guard layer.bounds.contains(at), let image = layer.contents else { return false }
        var alpha: UInt8 = 0
        let c = CGContext(data: &alpha, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 1, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.alphaOnly.rawValue)!
        c.draw(image as! CGImage, in: CGRect(x: -at.x, y: -at.y, width: layer.bounds.width, height: layer.bounds.height))
        return alpha > 128
    }

    /// Matches the toys on the screen to those ticked in the menu.
    private func layOutToys(noticing: Bool = false) {
        let want = roams && window.isVisible && !brain.leaving ? toysOut : []
        brain.toys.removeAll { !want.contains($0.kind) }
        for kind in toys.keys where !want.contains(kind) { toys.removeValue(forKey: kind)!.window.orderOut(nil) }
        for kind in want where !brain.toys.contains(where: { $0.kind == kind }) {
            brain.add(kind, notice: noticing)
            guard toys[kind] == nil else { continue }
            let w = ToyWindow(kind)
            w.view.down = { [weak self] in self?.change(kind) { $0.hold(from: self!.pointer()) } }
            w.view.up = { [weak self] in self?.change(kind) { $0.release() }; self?.brain.notice(kind) }
            toys[kind] = w
            w.window.orderFrontRegardless()
        }
    }
    private func change(_ kind: Toy.Kind, _ f: (inout Toy) -> Void) {
        if let i = brain.toys.firstIndex(where: { $0.kind == kind }) { f(&brain.toys[i]) }
    }

    private func render(_ now: CFTimeInterval) {
        let p = cat.picture(min(now - drawn.time, 0.1), brain, scale: window.backingScaleFactor)
        layer.frame = p.frame
        layer.contents = p.image
        drawn = (now, brain.pose)
    }

    private func meow() {
        guard window.isVisible, !brain.leaving else { return }
        brain.meow()
        if !muted, sound?.isPlaying == false { sound?.play() }
    }

    private func hide() {
        timer?.invalidate()
        if let monitor { NSEvent.removeMonitor(monitor) }
        window.orderOut(nil)
        layOutToys()
        if quitting { NSApp.terminate(nil) }
    }

    @objc func toggleCat(_ i: NSMenuItem) {
        i.state = i.state == .on ? .off : .on
        if i.state == .off { brain.leave() } else if window.isVisible { brain.stay(); layOutToys() } else { start() }
    }

    @objc func setMode(_ i: NSMenuItem) {
        roams = i.tag == 1
        i.menu!.items.filter { $0.action == i.action }.forEach { $0.state = $0 === i ? .on : .off }
        if !brain.leaving { brain.roams = roams; drag.ended(); layOutToys() }
    }

    @objc func toggleToy(_ i: NSMenuItem) {
        let kind = Toy.Kind.allCases[i.tag]
        i.state = i.state == .on ? .off : .on
        if i.state == .on { toysOut.append(kind) } else { toysOut.removeAll { $0 == kind } }
        layOutToys(noticing: true)
    }
    /// Toys are only out while the cat plays on its own.
    func validateMenuItem(_ i: NSMenuItem) -> Bool { i.menu !== toyMenu || roams }

    /// The cat leaves first. A second try, or a hidden cat, quits at once.
    @objc func quit(_ i: NSMenuItem) {
        if quitting || !window.isVisible { return NSApp.terminate(nil) }
        quitting = true
        if !brain.leaving { brain.leave() }
    }

    @objc private func openAuthor() { NSWorkspace.shared.open(URL(string: "https://x.com/bitan_builds/status/2136065279038029899")!) }

    @objc private func toggleSound(_ i: NSMenuItem) {
        muted.toggle()
        UserDefaults.standard.set(muted, forKey: "muted")
        i.state = muted ? .off : .on
    }
}

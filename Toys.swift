import AppKit
import QuartzCore

/// Something the user puts out for the cat. Like the cat, it lives on a floor that is the whole screen, so nothing falls.
struct Toy {
    enum Kind: String, CaseIterable {
        case yarn, mouse, feather, box, bowl
        var title: String {
            switch self { case .yarn: "Cuộn len"; case .mouse: "Chuột dây cót"; case .feather: "Cần câu lông vũ"; case .box: "Hộp các-tông"; case .bowl: "Bát cá" }
        }
        var game: Brain.Game {
            switch self { case .yarn: .toyYarn; case .mouse: .toyMouse; case .feather: .toyFeather; case .box: .toyBox; case .bowl: .toyBowl }
        }
        /// Where it can be grabbed, points from `pos`, y up.
        var body: CGRect {
            switch self {
            case .yarn: CGRect(x: -13, y: -2, width: 26, height: 26)
            case .mouse: CGRect(x: -20, y: -2, width: 40, height: 24)
            case .feather: .null
            case .box: CGRect(x: -44, y: -6, width: 88, height: 40)
            case .bowl: CGRect(x: -20, y: -4, width: 40, height: 24)
            }
        }
    }
    static let string: CGFloat = 85 // of the feather

    let kind: Kind
    var pos: CGPoint, vel = CGVector.zero
    /// How far the yarn has rolled or the feather swings, radians.
    private(set) var angle: CGFloat = 0
    private var swing: CGFloat = 0, age: CGFloat = 0, until: CGFloat = 1, last: CGPoint?
    private(set) var held: CGVector?
    /// How fast the pointer has been going lately, so that the cat's own blows do not count as waving.
    private(set) var waved: CGFloat = 0

    init(_ kind: Kind, at pos: CGPoint) { self.kind = kind; self.pos = pos }

    var moving: Bool { held != nil || vel != .zero || swing != 0 }

    mutating func hold(from p: CGPoint) { held = CGVector(dx: pos.x - p.x, dy: pos.y - p.y); vel = .zero }
    mutating func release() { held = nil; if kind != .yarn { vel = .zero }; until = age }

    /// The cat hits it, coming from `p`.
    mutating func hit(from p: CGPoint) {
        switch kind {
        case .yarn:
            let a = atan2(pos.y - p.y, pos.x - p.x) + .random(in: -0.7...0.7), v = CGFloat.random(in: 350...650)
            vel = CGVector(dx: cos(a) * v, dy: sin(a) * v)
        case .mouse: vel = .zero; until = age + 5 // caught
        case .feather: swing += p.x < pos.x ? 7 : -7
        default: break
        }
    }

    mutating func tick(_ dt: CGFloat, pointer: CGPoint, room: CGRect) {
        let old = pos, dt = max(dt, 0.001)
        age += dt
        defer { last = pointer }
        if kind == .feather {
            waved += (hypot(pointer.x - (last?.x ?? pointer.x), pointer.y - (last?.y ?? pointer.y)) / dt - waved) * min(1, dt * 5)
            swing += (-angle * 45 - swing * 2.2) * dt - (pointer.x - (last?.x ?? pointer.x)) * 0.05
            angle = min(max(angle + swing * dt, -1.3), 1.3)
            if abs(swing) < 0.03 && abs(angle) < 0.01 { swing = 0; angle = 0 }
            pos = CGPoint(x: pointer.x + sin(angle) * Toy.string, y: pointer.y - cos(angle) * Toy.string)
            return
        }
        if let h = held {
            pos = CGPoint(x: pointer.x + h.dx, y: pointer.y + h.dy)
            let k = min(1, dt * 14)
            vel.dx += ((pos.x - old.x) / dt - vel.dx) * k; vel.dy += ((pos.y - old.y) / dt - vel.dy) * k
        } else {
            if kind == .mouse {
                if age >= until {
                    let a = CGFloat.random(in: 0...(2 * .pi)), run = vel == .zero
                    vel = run ? CGVector(dx: cos(a) * 190, dy: sin(a) * 110) : .zero
                    until = age + (run ? .random(in: 2...4) : .random(in: 6...14))
                }
                let turn = sin(age * 5) * 2 * dt
                vel = CGVector(dx: vel.dx * cos(turn) - vel.dy * sin(turn), dy: vel.dx * sin(turn) + vel.dy * cos(turn))
            }
            pos.x += vel.dx * dt; pos.y += vel.dy * dt
            if kind == .yarn {
                vel.dx *= exp(-dt * 1.2); vel.dy *= exp(-dt * 1.2)
                if hypot(vel.dx, vel.dy) < 10 { vel = .zero }
            }
            // Bounce off the sides of the screen.
            if pos.x < room.minX { vel.dx = abs(vel.dx) } else if pos.x > room.maxX { vel.dx = -abs(vel.dx) }
            if pos.y < room.minY { vel.dy = abs(vel.dy) } else if pos.y > room.maxY { vel.dy = -abs(vel.dy) }
        }
        pos = CGPoint(x: min(max(pos.x, room.minX), room.maxX), y: min(max(pos.y, room.minY), room.maxY))
        if kind == .yarn { angle -= (pos.x - old.x) / 11 }
    }
}

// MARK: pictures. Origin at the toy's foot, y up, with the white rim the cat has.

private func rgb(_ hex: Int) -> CGColor {
    CGColor(srgbRed: CGFloat(hex >> 16 & 255) / 255, green: CGFloat(hex >> 8 & 255) / 255, blue: CGFloat(hex & 255) / 255, alpha: 1)
}
private func polygon(_ p: [(CGFloat, CGFloat)]) -> CGPath {
    let path = CGMutablePath(); path.addLines(between: p.map { CGPoint(x: $0.0, y: $0.1) }); path.closeSubpath(); return path
}
private func fill(_ c: CGContext, _ p: CGPath, _ hex: Int) { c.addPath(p); c.setFillColor(rgb(hex)); c.fillPath() }
private func rim(_ c: CGContext, _ p: CGPath) {
    c.addPath(p); c.setStrokeColor(rgb(0xF7F7F2)); c.setLineWidth(5); c.setLineJoin(.round); c.strokePath()
}
private func circle(_ x: CGFloat, _ y: CGFloat, _ r: CGFloat, _ ry: CGFloat? = nil) -> CGPath {
    CGPath(ellipseIn: CGRect(x: x - r, y: y - (ry ?? r), width: 2 * r, height: 2 * (ry ?? r)), transform: nil)
}

/// A ball of yarn around the origin.
func drawBall(_ c: CGContext, _ r: CGFloat) {
    c.saveGState()
    fill(c, circle(0, 0, r), 0xED5466)
    c.addPath(circle(0, 0, r)); c.clip()
    c.setStrokeColor(rgb(0xC73345)); c.setLineWidth(r * 0.13)
    for i in -1...1 { c.strokeEllipse(in: CGRect(x: CGFloat(i) * r * 0.55 - r * 1.5, y: -r * 1.5, width: 2 * r, height: 3 * r)) }
    c.restoreGState()
}

// The box is in the cat's units, because the cat's own picture includes it while the cat sits inside.
func drawBoxBack(_ c: CGContext) {
    let back = polygon([(-50, 32), (50, 32), (44, 46), (-44, 46)])
    rim(c, back); rim(c, boxFront); rim(c, boxFlaps); fill(c, back, 0x7A5230)
}
func drawBoxFront(_ c: CGContext) {
    fill(c, boxFront, 0xC99A62); fill(c, boxFlaps, 0xDDB27A)
    fill(c, polygon([(-7, 34), (7, 34), (7, 18), (-7, 18)]), 0xE9D3A5)
    c.addPath(boxFront); c.setStrokeColor(rgb(0xA87A45)); c.setLineWidth(1.2); c.strokePath()
}
private let boxFront = polygon([(-50, 34), (50, 34), (47, -7), (-47, -7)])
private let boxFlaps: CGPath = {
    let p = CGMutablePath()
    p.addPath(polygon([(-50, 34), (-44, 46), (-60, 40), (-65, 27)])); p.addPath(polygon([(50, 34), (44, 46), (60, 40), (65, 27)]))
    return p
}()

private func drawToy(_ kind: Toy.Kind, _ c: CGContext) {
    if kind != .feather {
        c.saveGState(); c.setFillColor(CGColor(gray: 0, alpha: 0.13))
        c.fillEllipse(in: CGRect(x: kind.body.minX - 2, y: -9, width: kind.body.width + 10, height: 13)); c.restoreGState()
    }
    switch kind {
    case .yarn: break // rolls, so it has a layer of its own
    case .mouse: // faces right
        let body = CGMutablePath()
        body.move(to: CGPoint(x: -14, y: 0)); body.addCurve(to: CGPoint(x: 18, y: 2), control1: CGPoint(x: -18, y: 22), control2: CGPoint(x: 8, y: 20)); body.closeSubpath()
        let tail = CGMutablePath(); tail.move(to: CGPoint(x: -13, y: 3)); tail.addCurve(to: CGPoint(x: -30, y: 8), control1: CGPoint(x: -20, y: -2), control2: CGPoint(x: -24, y: 14))
        let key = CGMutablePath(); key.addPath(circle(-9, 20, 3.4)); key.addPath(circle(-2, 21, 3.4)); key.addRect(CGRect(x: -6.5, y: 13, width: 2.4, height: 7))
        for p in [body, tail, key] as [CGPath] { rim(c, p) }
        c.addPath(tail); c.setStrokeColor(rgb(0xD98A94)); c.setLineWidth(2); c.setLineCap(.round); c.strokePath()
        fill(c, key, 0xE0AE3C); fill(c, body, 0x9AA3AE)
        fill(c, circle(6, 14, 4.6), 0x7E8893); fill(c, circle(6, 14, 2.8), 0xE9A9B1)
        fill(c, circle(12, 7.5, 1.4), 0x202020); fill(c, circle(18, 2.6, 1.8), 0xD9707E)
    case .feather: // hangs from the origin
        c.setStrokeColor(rgb(0x8A8F98)); c.setLineWidth(1.2)
        c.move(to: .zero); c.addLine(to: CGPoint(x: 0, y: -Toy.string + 16)); c.strokePath()
        for (turn, hex) in [(-0.45, 0x37A3A5), (0.45, 0xF08A4B), (0, 0xF2C14E)] as [(CGFloat, Int)] {
            c.saveGState(); c.translateBy(x: 0, y: -Toy.string + 18); c.rotate(by: turn)
            let f = CGMutablePath(); f.move(to: .zero)
            f.addQuadCurve(to: CGPoint(x: 0, y: -32), control: CGPoint(x: 13, y: -18)); f.addQuadCurve(to: .zero, control: CGPoint(x: -13, y: -18))
            rim(c, f); fill(c, f, hex)
            c.setStrokeColor(CGColor(gray: 1, alpha: 0.6)); c.setLineWidth(1); c.move(to: .zero); c.addLine(to: CGPoint(x: 0, y: -28)); c.strokePath()
            c.restoreGState()
        }
        fill(c, circle(0, -Toy.string + 18, 3.5), 0xD9707E)
    case .box:
        c.scaleBy(x: catScale, y: catScale); drawBoxBack(c); drawBoxFront(c)
    case .bowl:
        let bowl = polygon([(-20, 11), (20, 11), (14, -3), (-14, -3)]), top = circle(0, 11, 20, 5)
        let fish = CGMutablePath(); fish.addPath(circle(-1, 15, 10, 5)); fish.addPath(polygon([(7, 15), (15, 21), (15, 10)]))
        for p in [bowl, top, fish] as [CGPath] { rim(c, p) }
        fill(c, bowl, 0x4C86C6); fill(c, top, 0x37659A); fill(c, fish, 0xF08A4B); fill(c, circle(-6, 16, 1.2), 0x202020)
        fill(c, polygon([(-20, 11), (20, 11), (18.5, 7.5), (-18.5, 7.5)]), 0x6FA3DB)
    }
}

/// A picture `size` points large with the origin at `foot`.
private func picture(_ size: CGSize, _ foot: CGPoint, _ draw: (CGContext) -> Void) -> CGImage {
    let c = CGContext(data: nil, width: Int(size.width * 2), height: Int(size.height * 2), bitsPerComponent: 8, bytesPerRow: 0,
                      space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
    c.scaleBy(x: 2, y: 2); c.translateBy(x: foot.x, y: foot.y); draw(c)
    return c.makeImage()!
}

/// The window one toy lives in.
final class ToyWindow {
    static let size = CGSize(width: 130, height: 110), foot = CGPoint(x: 65, y: 40)
    let window = overlay(ToyWindow.size, level: NSWindow.Level.screenSaver.rawValue - 1), view = GrabView()
    private let kind: Toy.Kind, art = CALayer(), ball = CALayer()
    private var placed = CGPoint(x: CGFloat.infinity, y: 0)

    init(_ kind: Toy.Kind) {
        self.kind = kind
        window.contentView = view; view.wantsLayer = true
        for l in [art, ball] {
            l.actions = ["position": NSNull(), "transform": NSNull(), "bounds": NSNull(), "contents": NSNull()]
            view.layer!.addSublayer(l)
        }
        if kind == .feather {
            // It turns around the pointer, so its window has the pointer in the middle.
            let s = CGSize(width: 60, height: 2 * Toy.string + 40)
            window.setContentSize(CGSize(width: s.height, height: s.height))
            art.contents = picture(s, CGPoint(x: 30, y: s.height / 2)) { drawToy(.feather, $0) }
            art.bounds = CGRect(origin: .zero, size: s); art.position = CGPoint(x: s.height / 2, y: s.height / 2)
        } else {
            art.contents = picture(ToyWindow.size, ToyWindow.foot) { drawToy(kind, $0) }
            art.bounds = CGRect(origin: .zero, size: ToyWindow.size); art.position = CGPoint(x: 65, y: 55)
        }
        if kind == .yarn {
            let s = CGSize(width: 30, height: 30)
            ball.contents = picture(s, CGPoint(x: 15, y: 15)) { rim($0, circle(0, 0, 11)); drawBall($0, 11) }
            ball.bounds = CGRect(origin: .zero, size: s); ball.position = CGPoint(x: 65, y: 40 + 10)
        }
    }

    func show(_ t: Toy, mouse: CGPoint, inUse: Bool) {
        let half = window.frame.width / 2
        let at = kind == .feather ? CGPoint(x: mouse.x - half, y: mouse.y - half) : CGPoint(x: t.pos.x - ToyWindow.foot.x, y: t.pos.y - ToyWindow.foot.y)
        if at != placed { placed = at; window.setFrameOrigin(at) }
        if kind == .feather { art.setAffineTransform(CGAffineTransform(rotationAngle: t.angle)) }
        if kind == .yarn { ball.setAffineTransform(CGAffineTransform(rotationAngle: t.angle)) }
        if kind == .mouse, abs(t.vel.dx) > 1 { art.setAffineTransform(CGAffineTransform(scaleX: t.vel.dx < 0 ? -1 : 1, y: 1)) }
        if art.isHidden != inUse { art.isHidden = inUse }
        window.passes(!(t.held != nil || !inUse && kind.body.offsetBy(dx: t.pos.x, dy: t.pos.y).contains(mouse)))
    }
}

// MARK: windows over everything

/// A see-through window over all others that lets clicks through.
func overlay(_ size: CGSize, level: Int) -> NSPanel {
    let w = NSPanel(contentRect: CGRect(origin: .zero, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    w.isOpaque = false; w.backgroundColor = .clear; w.hasShadow = false
    w.ignoresMouseEvents = true
    w.hidesOnDeactivate = false
    w.level = NSWindow.Level(rawValue: level)
    w.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
    return w
}
extension NSWindow {
    /// Whether clicks go through to the app below. Setting it asks the window server, so only on a change.
    func passes(_ through: Bool) { if ignoresMouseEvents != through { ignoresMouseEvents = through } }
}

/// Reports a press and its release. In between, the pointer is read on every tick.
final class GrabView: NSView {
    var down = {}, up = {}
    override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
    override func mouseDown(with e: NSEvent) { down() }
    override func mouseUp(with e: NSEvent) { up() }
}

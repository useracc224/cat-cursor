import AppKit
import JavaScriptCore

let catScale: CGFloat = 0.8

enum Pose: String, CaseIterable {
    case walk, run, sit, look, groom, scratch, lie, yawn, sleep, stretch
    case leftPaw, rightPaw, bothPaws, roll, meow, purr, dizzy, annoyed, startled
    case tug, hang, perch, phew, carry, proud
    case jump, stalk, tail, yarn
    case butterfly, flip, dance, sharpen, sneeze, slip, belly, meerkat, beg
    case scruff, reach, boxed, boxNap, eat, ponder
    case joy, cry, starry, love, shock, speechless, melt, fired, shy, sulk
}

let canvas = CGSize(width: 220, height: 170), feet = CGPoint(x: 110, y: 40)

/// How far `drawExtras` reaches beyond the cat in poses that are cached, in the canvas, y down.
private let extras: [Pose: CGRect] = {
    let floor = canvas.height - feet.y, box = CGRect(x: feet.x - 56, y: floor - 42, width: 112, height: 52), above = CGRect(x: feet.x - 60, y: 0, width: 120, height: 80)
    return [.yarn: CGRect(x: feet.x - 70, y: floor - 15, width: 140, height: 40), .boxed: box, .boxNap: box,
            .love: above, .starry: above, .ponder: above, .sulk: above, .shock: above, .speechless: above, .melt: above, .fired: above,
            .butterfly: CGRect(x: feet.x - 50, y: 0, width: 100, height: 60), .dance: CGRect(x: feet.x - 60, y: 0, width: 120, height: 80)]
}()

/// Runs the author's skeleton (black-cat.js) through cat.js and turns the drawing it records into pictures.
final class Cat {
    struct Drawing {
        var steps: [(path: CGPath, color: CGColor, stroke: CGFloat?, round: Bool)] = []
        var head = CGPoint.zero // units from the feet, y up
    }
    final class Picture {
        let image: CGImage, frame: CGRect // place in the canvas, points, y up
        init(image: CGImage, frame: CGRect) { self.image = image; self.frame = frame }
    }

    private let js: JSContext, step: JSValue, paint: JSValue, ops: UnsafePointer<Double>, out: UnsafePointer<Double>
    private let drawn = NSCache<NSString, Picture>()

    init(scripts: URL) throws {
        let js = JSContext()!
        var failure: String?
        js.exceptionHandler = { _, e in failure = failure ?? e?.toString() }
        for name in ["black-cat.js", "faces.js", "cat.js"] {
            js.evaluateScript(try String(contentsOf: scripts.appendingPathComponent(name), encoding: .utf8))
        }
        let c = js.jsGlobalContextRef!
        func numbers(_ name: String) -> UnsafePointer<Double>? {
            guard let v = js.evaluateScript(name), v.isObject else { return nil }
            return JSObjectGetTypedArrayBytesPtr(c, JSValueToObject(c, v.jsValueRef, nil), nil).map { UnsafePointer($0.assumingMemoryBound(to: Double.self)) }
        }
        guard failure == nil, let f = js.evaluateScript("step"), let p = js.evaluateScript("paint"), let a = numbers("ops"), let b = numbers("out") else {
            throw NSError(domain: "Cat", code: 1, userInfo: [NSLocalizedDescriptionKey: failure ?? "cat.js did not load"])
        }
        self.js = js; step = f; paint = p; ops = a; out = b
        drawn.totalCostLimit = 80 << 20 // a run in all 16 directions fits
        js.exceptionHandler = { _, e in fatalError("cat.js: \(e?.toString() ?? "?") \(e?.objectForKeyedSubscript("stack")?.toString() ?? "")") }
    }

    /// The picture for this moment. Loops come from the cache once each of their frames has been drawn.
    func picture(_ dt: CGFloat, _ b: Brain, scale: CGFloat) -> Picture {
        let name = step.call(withArguments: [dt, b.pose.rawValue, b.poseTime, b.heading, b.speed / catScale, b.effort, b.sway])!.toString()!
        let key = "\(name) @\(scale)" as NSString
        if !name.isEmpty, let p = drawn.object(forKey: key) { return p }

        let grip: CGPoint? = switch b.pose {
        case .tug: CGPoint(x: Brain.sideGrip.x * (b.facingRight ? 1 : -1), y: Brain.sideGrip.y)
        case .hang, .carry: CGPoint(x: 0, y: Brain.hangGrip)
        case .scruff: CGPoint(x: 0, y: Brain.scruffGrip)
        case .perch: CGPoint(x: Brain.perchGrip * (b.facingRight ? 1 : -1), y: 0)
        default: nil
        }
        paint.call(withArguments: [catScale, feet.x, canvas.height - feet.y, grip?.x ?? .nan, grip?.y ?? .nan])
        let drawing = replay(), whole = CGRect(origin: .zero, size: canvas)
        // Cached pictures are cut to size; one-offs may carry marks outside the drawing, so they keep the whole canvas.
        let area = name.isEmpty ? whole : drawing.bounds.union(extras[b.pose] ?? .null).integral.intersection(whole)
        let c = CGContext(data: nil, width: Int(area.width * scale), height: Int(area.height * scale), bitsPerComponent: 8, bytesPerRow: 0,
                          space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
        c.scaleBy(x: scale, y: scale)
        c.translateBy(x: -area.minX, y: area.maxY)
        let toFeet = CGAffineTransform(translationX: feet.x, y: feet.y - canvas.height).scaledBy(x: catScale, y: catScale)
        c.saveGState()
        if b.pose == .boxed || b.pose == .boxNap { // the cat is between the back and the front of the box
            c.saveGState(); c.concatenate(toFeet); drawBoxBack(c); c.restoreGState()
            c.clip(to: CGRect(x: -48, y: -6, width: 96, height: 200).applying(toFeet))
        }
        c.scaleBy(x: 1, y: -1); drawing.paint(c); c.restoreGState() // the author's canvas has y down
        c.concatenate(toFeet)
        drawExtras(c, pose: b.pose, t: b.poseTime, head: drawing.head, dir: b.facingRight ? 1 : -1, effort: b.effort)
        let p = Picture(image: c.makeImage()!, frame: CGRect(x: area.minX, y: canvas.height - area.maxY, width: area.width, height: area.height))
        if !name.isEmpty { drawn.setObject(p, forKey: key, cost: c.bytesPerRow * c.height) }
        return p
    }

    private func replay() -> Drawing {
        var d = Drawing(head: CGPoint(x: out[0], y: -out[1])), path = CGMutablePath(), i = 0
        let n = Int(out[2])
        func p(_ k: Int) -> CGPoint { CGPoint(x: ops[i + k], y: ops[i + k + 1]) }
        func color() -> CGColor { CGColor(srgbRed: ops[i + 1], green: ops[i + 2], blue: ops[i + 3], alpha: ops[i + 4]) }
        while i < n {
            switch Int(ops[i]) {
            case 0: path = CGMutablePath(); i += 1
            case 1: path.move(to: p(1)); i += 3
            case 2: path.isEmpty ? path.move(to: p(1)) : path.addLine(to: p(1)); i += 3
            case 3: path.addQuadCurve(to: p(3), control: p(1)); i += 5
            case 4: path.addCurve(to: p(5), control1: p(1), control2: p(3)); i += 7
            case 5: path.closeSubpath(); i += 1
            // A canvas keeps its path after painting, and later steps may add to it, hence the copy.
            case 6: d.steps.append((path.copy()!, color(), nil, false)); i += 5
            case 7: d.steps.append((path.copy()!, color(), ops[i + 5], ops[i + 6] == 1)); i += 7
            default: fatalError("cat.js wrote an unknown step")
            }
        }
        return d
    }
}

extension Cat.Drawing {
    var bounds: CGRect {
        steps.reduce(.null) { $0.union($1.path.boundingBoxOfPath.insetBy(dx: -($1.stroke ?? 0) - 1, dy: -($1.stroke ?? 0) - 1)) }
    }

    func paint(_ c: CGContext) {
        for s in steps {
            c.addPath(s.path)
            if let w = s.stroke {
                c.setStrokeColor(s.color); c.setLineWidth(w)
                c.setLineCap(s.round ? .round : .butt); c.setLineJoin(s.round ? .round : .miter)
                c.strokePath()
            } else {
                c.setFillColor(s.color); c.fillPath()
            }
        }
    }
}

/// Marks for the moods the author's clips do not have. Same units as the cat, y up, never mirrored.
func drawExtras(_ c: CGContext, pose: Pose, t: CGFloat, head: CGPoint, dir: CGFloat, effort: CGFloat) {
    func text(_ s: String, _ size: CGFloat, _ x: CGFloat, _ y: CGFloat, _ color: NSColor = .black, alpha: CGFloat = 1) {
        let base = NSFont.systemFont(ofSize: size, weight: .heavy)
        let font = base.fontDescriptor.withDesign(.rounded).flatMap { NSFont(descriptor: $0, size: size) } ?? base
        let line = CTLineCreateWithAttributedString(NSAttributedString(string: s, attributes: [.font: font, .foregroundColor: color]))
        let b = CTLineGetImageBounds(line, c)
        c.saveGState(); c.setAlpha(max(0, alpha))
        c.textPosition = CGPoint(x: x - b.width / 2, y: y - b.height / 2)
        CTLineDraw(line, c)
        c.restoreGState()
    }
    let amber = NSColor(srgbRed: 0.918, green: 0.718, blue: 0.235, alpha: 1), top = head.y + 38
    switch pose {
    case .proud:
        for i in 0..<3 {
            let u = (t + CGFloat(i) / 3).truncatingRemainder(dividingBy: 1)
            text("✦", 14 * (0.7 + 0.5 * u), head.x + CGFloat(i - 1) * 26, top + 18 * u, amber, alpha: sin(u * .pi))
        }
    case .annoyed: text("💢", 15, head.x + 26, top - 8 + sin(t * 14))
    case .startled: text("!", 26, head.x, top + 14, amber)
    case .phew: text("💨", 14, head.x + dir * (36 + 12 * min(t, 1)), head.y - 8, alpha: 1 - t)
    case .tug, .hang, .perch:
        guard abs(effort) > 0.35 else { return }
        let u = (t * 1.6).truncatingRemainder(dividingBy: 1)
        text("💧", 11, head.x - dir * (28 + 9 * u), head.y + 20 + 10 * u - 16 * u * u, alpha: 1 - u)
    case .yarn:
        // The paw lands at 0.2 s, and the ball is back in time for the next one 1.4 s later.
        let u = max(0, t.truncatingRemainder(dividingBy: 1.4) - 0.2) / 1.2, x = 34 + 34 * sin(u * .pi), r: CGFloat = 9
        c.saveGState()
        c.translateBy(x: dir * x, y: -4 - x * 0.12)
        c.setStrokeColor(CGColor(srgbRed: 0.78, green: 0.2, blue: 0.27, alpha: 1)); c.setLineWidth(1.6); c.setLineCap(.round)
        c.move(to: CGPoint(x: 0, y: -r + 1)); c.addQuadCurve(to: CGPoint(x: -dir * (x - 14), y: -r + 3), control: CGPoint(x: -dir * x / 2, y: -r - 5)); c.strokePath()
        c.rotate(by: -dir * x / r)
        drawBall(c, r)
        c.restoreGState()
    case .boxed, .boxNap: drawBoxFront(c)
    case .butterfly: // round in 2 s, as the paws do
        let a = t * .pi, flap = 0.35 + 0.65 * abs(cos(t * 6 * .pi))
        c.saveGState()
        c.translateBy(x: dir * 12 + 24 * sin(a), y: 100 + 6 * sin(2 * a))
        for s in [-1, 1] as [CGFloat] {
            c.setFillColor(CGColor(srgbRed: 0.35, green: 0.62, blue: 0.93, alpha: 1)); c.fillEllipse(in: CGRect(x: s > 0 ? 0 : -9 * flap, y: -1, width: 9 * flap, height: 10))
            c.setFillColor(CGColor(srgbRed: 0.95, green: 0.76, blue: 0.3, alpha: 1)); c.fillEllipse(in: CGRect(x: s > 0 ? 0 : -6 * flap, y: -7, width: 6 * flap, height: 7))
        }
        c.setFillColor(.black); c.fillEllipse(in: CGRect(x: -1, y: -6, width: 2, height: 13))
        c.restoreGState()
    case .dance:
        for i in 0..<2 {
            let u = (t / 1.2 + CGFloat(i) / 2).truncatingRemainder(dividingBy: 1), s: CGFloat = i == 0 ? 1 : -1
            text(i == 0 ? "♪" : "♫", 17, s * (38 + 8 * sin(u * 2 * .pi)), 62 + 34 * u, amber, alpha: sin(u * .pi))
        }
    case .love:
        for i in 0..<2 {
            let u = (t / 1.2 + CGFloat(i) / 2).truncatingRemainder(dividingBy: 1)
            text("♥", 15, (i == 0 ? 34 : -34) + 5 * sin(u * 2 * .pi), 74 + 34 * u, NSColor(srgbRed: 0.94, green: 0.42, blue: 0.5, alpha: 1), alpha: sin(u * .pi))
        }
    case .speechless:
        let n = Int((t / 2.4).truncatingRemainder(dividingBy: 1) * 4)
        for i in 0..<n { c.setFillColor(CGColor(gray: 0.35, alpha: 1)); c.fillEllipse(in: CGRect(x: 34 + CGFloat(i) * 9, y: 96, width: 5, height: 5)) }
    case .melt:
        for i in 0..<3 {
            let u = (t / 2.4 + CGFloat(i) / 3).truncatingRemainder(dividingBy: 1), r = 3 + 3 * u
            c.setStrokeColor(CGColor(gray: 0.45, alpha: sin(u * .pi))); c.setLineWidth(1.8)
            c.strokeEllipse(in: CGRect(x: head.x + CGFloat(i - 1) * 15 - r, y: 58 + 40 * u - r, width: 2 * r, height: 2 * r))
        }
    case .starry:
        for i in 0..<3 {
            let u = (t / 1.6 + CGFloat(i) / 3).truncatingRemainder(dividingBy: 1)
            text("✦", 9 + 6 * sin(u * .pi), [-40, 38, 26][i], [72, 84, 104][i], amber, alpha: sin(u * .pi))
        }
    case .ponder: text("?", 20, dir * -30, 96 + 3 * sin(t * 2 * .pi / 3), NSColor(white: 0.35, alpha: 1))
    case .sulk: text("💢", 13 + 1.5 * sin(t * 4 * .pi / 3.2), dir * 24, 88)
    case .shock:
        c.setStrokeColor(CGColor(gray: 0.35, alpha: 1)); c.setLineWidth(2.4); c.setLineCap(.round)
        for a in [-0.45, 0, 0.45] as [CGFloat] {
            let way = CGVector(dx: sin(a + dir * 0.35), dy: cos(a + dir * 0.35))
            c.move(to: CGPoint(x: head.x + way.dx * 42, y: head.y + way.dy * 42)); c.addLine(to: CGPoint(x: head.x + way.dx * 51, y: head.y + way.dy * 51)); c.strokePath()
        }
    case .fired:
        text("🔥", 16, dir * -34, 98 + 2 * sin(t * 4 * .pi))
    case .sneeze:
        guard t > 0.95 else { return }
        text("💨", 18, head.x + dir * (34 + 30 * min(t - 0.95, 0.6)), head.y - 12, alpha: 1 - (t - 0.95) / 0.7)
    default: break
    }
}

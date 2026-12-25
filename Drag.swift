import AppKit

/// What the pointer is dragging, in AppKit screen coordinates.
enum Grab: Equatable {
    case side(CGPoint, outward: CGFloat) // left or right window edge; outward is -1 or +1
    case bottom(CGPoint), top(CGPoint)
    case file
}

/// Works out what a left drag is doing by watching window sizes and the drag pasteboard. Neither needs a permission.
struct DragWatcher {
    private var start = CGPoint.zero, pasteboard = 0, active = false, moved = false
    private var windows: [(id: CGWindowID, frame: CGRect)] = []
    private var resized: (id: CGWindowID, edge: Edge)?
    private var carrying = false
    enum Edge { case left, right, bottom, top }

    mutating func began(at p: CGPoint) {
        self = DragWatcher()
        active = true; start = p
        pasteboard = NSPasteboard(name: .drag).changeCount
        let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[CFString: Any]] ?? []
        windows = all.compactMap { w in
            guard w[kCGWindowLayer] as? Int == 0, let (id, f) = DragWatcher.read(w), f.insetBy(dx: -16, dy: -16).contains(p) else { return nil }
            return (id, f)
        }
    }

    mutating func ended() { self = DragWatcher() }

    mutating func update(at p: CGPoint) -> Grab? {
        guard active else { return nil }
        if !moved { moved = hypot(p.x - start.x, p.y - start.y) > 3 }
        guard moved else { return nil }
        if carrying { return .file }
        if let r = resized { return frames([r.id])[r.id].map { DragWatcher.grip(r.edge, $0, p) } }

        let now = frames(windows.map(\.id))
        for w in windows {
            if let f = now[w.id], let edge = DragWatcher.edge(from: w.frame, to: f, start: start) {
                resized = (w.id, edge)
                return DragWatcher.grip(edge, f, p)
            }
        }
        let board = NSPasteboard(name: .drag)
        if board.changeCount != pasteboard {
            let types = board.types ?? []
            carrying = types.contains(.fileURL) || types.contains { NSFilePromiseReceiver.readableDraggedTypes.contains($0.rawValue) }
            pasteboard = board.changeCount
        }
        return carrying ? .file : nil
    }

    /// Which edge moved, or nil when the window kept its size (a plain window move).
    static func edge(from a: CGRect, to b: CGRect, start: CGPoint) -> Edge? {
        let wide = abs(a.width - b.width) > 0.5, tall = abs(a.height - b.height) > 0.5
        guard wide || tall else { return nil }
        // On a corner the first change may be in either direction; always take the side there.
        let nearSide = min(abs(start.x - a.minX), abs(start.x - a.maxX)) < 24
        if wide || nearSide { return abs(start.x - a.minX) < abs(start.x - a.maxX) ? .left : .right }
        return abs(start.y - a.minY) < abs(start.y - a.maxY) ? .bottom : .top
    }

    static func grip(_ e: Edge, _ f: CGRect, _ p: CGPoint) -> Grab {
        let x = min(max(p.x, f.minX), f.maxX), y = min(max(p.y, f.minY), f.maxY)
        switch e {
        case .left: return .side(CGPoint(x: f.minX, y: y), outward: -1)
        case .right: return .side(CGPoint(x: f.maxX, y: y), outward: 1)
        case .bottom: return .bottom(CGPoint(x: x, y: f.minY))
        case .top: return .top(CGPoint(x: x, y: f.maxY))
        }
    }

    private static func read(_ w: [CFString: Any]) -> (CGWindowID, CGRect)? {
        guard let id = w[kCGWindowNumber] as? CGWindowID, let b = w[kCGWindowBounds] as? NSDictionary,
              let r = CGRect(dictionaryRepresentation: b), let main = NSScreen.screens.first else { return nil }
        return (id, CGRect(x: r.minX, y: main.frame.height - r.maxY, width: r.width, height: r.height)) // flip to y up
    }

    private func frames(_ ids: [CGWindowID]) -> [CGWindowID: CGRect] {
        var raw = ids.map { UnsafeRawPointer(bitPattern: UInt($0)) }
        guard !raw.isEmpty, let list = CFArrayCreate(nil, &raw, raw.count, nil),
              let info = CGWindowListCreateDescriptionFromArray(list) as? [[CFString: Any]] else { return [:] }
        return Dictionary(info.compactMap(DragWatcher.read), uniquingKeysWith: { a, _ in a })
    }
}

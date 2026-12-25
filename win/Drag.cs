using static CatCursor.Win32;

namespace CatCursor;

enum WindowEdge { left, right, bottom, top }

/// Works out what a left drag is doing by watching window sizes and who holds the mouse in Explorer.
sealed unsafe class DragWatcher
{
    P start; bool active, moved, carrying; uint explorer; // the thread of the Explorer window pressed, if any
    List<(nint Id, R Frame)> windows = [];
    (nint Id, WindowEdge Edge)? resized;

    public void Began(P p)
    {
        Ended();
        active = true; start = p;
        GetCursorPos(out var at); var under = WindowFromPoint(at);
        if (ClassName(GetAncestor(under, 2)) is "CabinetWClass" or "Progman" or "WorkerW") explorer = GetWindowThreadProcessId(under, out _);
        EnumWindows((w, _) =>
        {
            GetWindowThreadProcessId(w, out var process);
            // A maximised window changes size when it is dragged off, and so does one that snaps; only a press on the border is a resize.
            if (IsWindowVisible(w) && !IsIconic(w) && !IsZoomed(w) && process != Environment.ProcessId && !Cloaked(w) && Frame(w) is { } f && OnBorder(f, p)) windows.Add((w, f));
            return true;
        }, 0);
    }
    public void Ended() { active = moved = carrying = false; explorer = 0; windows = []; resized = null; }

    public static bool OnBorder(R f, P p) => f.Inset(-12, -12).Contains(p) && !f.Inset(8, 8).Contains(p);

    public Grab? Update(P p)
    {
        if (!active) return null;
        moved = moved || start.To(p) > 3;
        if (!moved) return null;
        if (carrying) return new Grab.File();
        if (resized is { } r) return Frame(r.Id) is { } now ? Grip(r.Edge, now, p) : null;
        foreach (var (id, before) in windows)
        {
            if (Frame(id) is { } f && EdgeOf(before, f, start) is { } edge) { resized = (id, edge); return Grip(edge, f, p); }
        }
        // shortcut: only drags that begin in Explorer or on the desktop count as files; an app cannot see what other apps drag.
        carrying = explorer != 0 && Dragging(explorer);
        return carrying ? new Grab.File() : null;
    }

    /// During a drag and drop, a helper window of that name holds the mouse. Drawing a selection does not use it.
    static bool Dragging(uint thread)
    {
        var info = new GUITHREADINFO { Size = sizeof(GUITHREADINFO) };
        return GetGUIThreadInfo(thread, &info) && info.Capture != 0 && ClassName(info.Capture) == "CLIPBRDWNDCLASS";
    }

    /// Which edge moved, or null when the window kept its size (a plain window move).
    public static WindowEdge? EdgeOf(R a, R b, P start)
    {
        bool wide = Math.Abs(a.W - b.W) > 0.5, tall = Math.Abs(a.H - b.H) > 0.5;
        if (!wide && !tall) return null;
        // On a corner the first change may be in either direction; always take the side there.
        var nearSide = Math.Min(Math.Abs(start.X - a.MinX), Math.Abs(start.X - a.MaxX)) < 24;
        if (wide || nearSide) return Math.Abs(start.X - a.MinX) < Math.Abs(start.X - a.MaxX) ? WindowEdge.left : WindowEdge.right;
        return Math.Abs(start.Y - a.MinY) < Math.Abs(start.Y - a.MaxY) ? WindowEdge.bottom : WindowEdge.top;
    }

    static Grab Grip(WindowEdge e, R f, P p)
    {
        double x = Math.Min(Math.Max(p.X, f.MinX), f.MaxX), y = Math.Min(Math.Max(p.Y, f.MinY), f.MaxY);
        return e switch
        {
            WindowEdge.left => new Grab.Edge(new(f.MinX, y), -1),
            WindowEdge.right => new Grab.Edge(new(f.MaxX, y), 1),
            WindowEdge.bottom => new Grab.Bottom(new(x, f.MinY)),
            _ => new Grab.Top(new(x, f.MaxY))
        };
    }

    /// The part one sees: Windows adds an invisible border around it.
    static R? Frame(nint w)
    {
        RECT r;
        if (DwmGetWindowAttribute(w, 9, &r, sizeof(RECT)) != 0 && !GetWindowRect(w, out r)) return null;
        return Screens.Rect(r.Left, r.Top, r.Right, r.Bottom);
    }
    static bool Cloaked(nint w) { int c = 0; DwmGetWindowAttribute(w, 14, &c, 4); return c != 0; }
}

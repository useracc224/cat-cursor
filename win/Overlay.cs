using System.Drawing.Imaging;
using static CatCursor.Win32;

namespace CatCursor;

/// Turns points (y up) into pixels (y down).
static class Screens
{
    // shortcut: one scale, the main screen's at start, for every screen; on a screen with another scaling the cat is a little too big or small.
    public static readonly double Scale = GetDpiForSystem() / 96.0;
    static readonly double height = Screen.PrimaryScreen!.Bounds.Height;
    public static P Point(int x, int y) => new(x / Scale, (height - y) / Scale);
    public static R Rect(int left, int top, int right, int bottom) => new(left / Scale, (height - bottom) / Scale, (right - left) / Scale, (bottom - top) / Scale);
    public static Point Pixel(P p) => new((int)Math.Round(p.X * Scale), (int)Math.Round(height - p.Y * Scale));
    public static List<R> All() => [.. Screen.AllScreens.Select(s => Rect(s.Bounds.Left, s.Bounds.Top, s.Bounds.Right, s.Bounds.Bottom))];
    public static P Pointer() { GetCursorPos(out var p); return Point(p.X, p.Y); }
}

/// A see-through window over all others that lets clicks through.
sealed unsafe class Overlay : NativeWindow, IDisposable
{
    const int ExStyle = -20, Transparent = 0x20;
    public readonly Size Size;
    readonly nint dc, dib, was; readonly int* bits;
    Point at; bool through = true, pressed;
    public bool Visible { get; private set; }
    /// A press and its release. In between, the pointer is read on every tick.
    public Action Down = () => { }, Up = () => { };
    public Action<nint>? RawInput;

    public Overlay(Size size)
    {
        Size = size;
        CreateHandle(new CreateParams { Caption = "Cat Cursor", Style = unchecked((int)0x80000000), ExStyle = 0x80000 | 0x8 | 0x80 | 0x08000000 | Transparent, Width = size.Width, Height = size.Height });
        dc = CreateCompatibleDC(0);
        var info = new BITMAPINFOHEADER { Size = sizeof(BITMAPINFOHEADER), Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32 };
        dib = CreateDIBSection(dc, &info, 0, out var p, 0, 0); bits = (int*)p; was = SelectObject(dc, dib);
    }
    public void Dispose() { SelectObject(dc, was); DeleteObject(dib); DeleteDC(dc); DestroyHandle(); }

    public void Show(bool on) { if (on != Visible) { Visible = on; ShowWindow(Handle, on ? 8 : 0); } }
    public Point At { get => at; set { if (at != value) { at = value; SetWindowPos(Handle, 0, at.X, at.Y, 0, 0, 0x1 | 0x4 | 0x10); } } }
    /// Other windows that stay on top may have come after it.
    public void Raise() => SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);

    /// Whether clicks go through to the app below.
    public void Passes(bool on)
    {
        if (through == on || pressed) return;
        through = on; var s = GetWindowLongPtrW(Handle, ExStyle); SetWindowLongPtrW(Handle, ExStyle, on ? s | Transparent : s & ~Transparent);
    }

    public void Show(Cat.Picture p)
    {
        Pixels.Clear(); var f = p.Frame;
        for (var y = 0; y < f.Height && y + f.Y < Size.Height; y++)
            p.Pixels.AsSpan(y * f.Width, Math.Min(f.Width, Size.Width - f.X)).CopyTo(Pixels[((y + f.Y) * Size.Width + f.X)..]);
        Commit();
    }
    public void Show(Action<Graphics> draw)
    {
        Pixels.Clear();
        using (var b = new Bitmap(Size.Width, Size.Height, Size.Width * 4, PixelFormat.Format32bppPArgb, (nint)bits)) using (var g = Ink.Canvas(b)) draw(g);
        Commit();
    }
    Span<int> Pixels => new(bits, Size.Width * Size.Height);
    public bool Solid(Point p) => p.X >= 0 && p.Y >= 0 && p.X < Size.Width && p.Y < Size.Height && (uint)bits[p.Y * Size.Width + p.X] >> 24 > 128;

    void Commit()
    {
        POINT to = new() { X = at.X, Y = at.Y }, size = new() { X = Size.Width, Y = Size.Height }, from = default; var blend = new BLEND { Alpha = 255, Format = 1 };
        UpdateLayeredWindow(Handle, 0, &to, &size, dc, &from, 0, &blend, 2);
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x21: m.Result = 3; return; // a click must not take the focus from the user's app
            case 0x201: pressed = true; SetCapture(Handle); Down(); return;
            case 0x202 when pressed: pressed = false; ReleaseCapture(); Up(); return;
            case 0x215 when pressed: pressed = false; Up(); return; // Windows took the pointer away
            case 0xFF: RawInput?.Invoke(m.LParam); break;
        }
        base.WndProc(ref m);
    }
}

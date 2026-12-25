using System.Runtime.InteropServices;

namespace CatCursor;

static unsafe partial class Win32
{
    public delegate bool EnumProc(nint window, nint extra);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; }
    [StructLayout(LayoutKind.Sequential)] public struct GUITHREADINFO { public int Size, Flags; public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret; public RECT CaretRect; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWINPUTDEVICE { public ushort Page, Usage; public uint Flags; public nint Window; }

    [DllImport("user32")] public static extern bool ShowWindow(nint w, int how);
    [DllImport("user32")] public static extern bool SetWindowPos(nint w, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] public static extern nint GetWindowLongPtrW(nint w, int index);
    [DllImport("user32")] public static extern nint SetWindowLongPtrW(nint w, int index, nint value);
    [DllImport("user32")] public static extern bool UpdateLayeredWindow(nint w, nint screen, POINT* at, POINT* size, nint dc, POINT* from, uint key, BLEND* blend, uint flags);
    [DllImport("user32")] public static extern nint SetCapture(nint w);
    [DllImport("user32")] public static extern bool ReleaseCapture();
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern uint GetDpiForSystem();
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc f, nint extra);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint w);
    [DllImport("user32")] public static extern bool IsIconic(nint w);
    [DllImport("user32")] public static extern bool IsZoomed(nint w);
    [DllImport("user32")] public static extern bool GetWindowRect(nint w, out RECT r);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(nint w, char* name, int max);
    [DllImport("user32")] public static extern bool GetGUIThreadInfo(uint thread, GUITHREADINFO* info);
    [DllImport("user32")] public static extern nint WindowFromPoint(POINT p);
    [DllImport("user32")] public static extern nint GetAncestor(nint w, uint flags);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint w, out uint process);
    [DllImport("user32")] public static extern bool RegisterRawInputDevices(RAWINPUTDEVICE* d, uint n, uint size);
    [DllImport("user32")] public static extern uint GetRawInputData(nint input, uint command, byte* data, uint* size, uint header);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint w, int attribute, void* value, int size);
    [DllImport("gdi32")] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] public static extern nint CreateDIBSection(nint dc, BITMAPINFOHEADER* info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32")] public static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32")] public static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] public static extern bool DeleteDC(nint dc);

    public static string ClassName(nint w) { var b = stackalloc char[128]; return new string(b, 0, GetClassNameW(w, b, 128)); }
}

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gadgets.Plugins.Core.Common;

/// <summary>
/// כלים משותפים לגאדג'טים שעובדים עם המסך: צילום אזור (GDI), מיקום הסמן, מצב מקשים ומלבן הבועה.
/// הצילום בלי CAPTUREBLT לא כולל חלונות שקופים (layered), ולכן הבועות עצמן לא מופיעות בו.
/// </summary>
internal static class ScreenTools
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public int Width => Right - Left; public int Height => Bottom - Top; }

    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT r, int size);

    public const int VK_LBUTTON = 0x01, VK_ESCAPE = 0x1B;
    private const int SRCCOPY = 0x00CC0020;

    public static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public static POINT Cursor() { GetCursorPos(out var p); return p; }

    /// <summary>צבע הפיקסל במסך בנקודה (פיקסלים פיזיים).</summary>
    public static Color PixelAt(int x, int y)
    {
        var dc = GetDC(IntPtr.Zero);
        try
        {
            var c = GetPixel(dc, x, y);
            return Color.FromRgb((byte)(c & 0xFF), (byte)((c >> 8) & 0xFF), (byte)((c >> 16) & 0xFF));
        }
        finally { ReleaseDC(IntPtr.Zero, dc); }
    }

    /// <summary>מצלם אזור במסך (פיקסלים פיזיים) לתמונה קפואה.</summary>
    public static BitmapSource Capture(int x, int y, int w, int h)
    {
        w = Math.Max(1, w); h = Math.Max(1, h);
        var screen = GetDC(IntPtr.Zero);
        var mem = CreateCompatibleDC(screen);
        var bmp = CreateCompatibleBitmap(screen, w, h);
        var old = SelectObject(mem, bmp);
        try
        {
            BitBlt(mem, 0, 0, w, h, screen, x, y, SRCCOPY);
            SelectObject(mem, old);
            var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            DeleteObject(bmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>מלבן החלון בלי הצל השקוף של Windows 10/11.</summary>
    public static RECT WindowBounds(IntPtr hwnd)
    {
        if (DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var r, Marshal.SizeOf<RECT>()) == 0) return r;
        GetWindowRect(hwnd, out r);
        return r;
    }

    /// <summary>ה-HWND של הבועה שמכילה את האלמנט.</summary>
    public static IntPtr HostHandle(DependencyObject el) =>
        Window.GetWindow(el) is { } w ? new WindowInteropHelper(w).Handle : IntPtr.Zero;

    /// <summary>מלבן הבועה שמכילה את האלמנט, בפיקסלים פיזיים.</summary>
    public static RECT? HostRect(DependencyObject el)
    {
        var h = HostHandle(el);
        return h != IntPtr.Zero && GetWindowRect(h, out var r) ? r : null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFOEX info);

    /// <summary>שם ההתקן (\\.\DISPLAY1) ומלבן המסך שעליו נמצא החלון.</summary>
    public static (string device, RECT bounds) MonitorOf(IntPtr hwnd)
    {
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        GetMonitorInfo(MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */), ref info);
        return (info.szDevice, info.rcMonitor);
    }

    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    /// <summary>
    /// מוציא את חלון הבועה מכל צילום מסך (WDA_EXCLUDEFROMCAPTURE, Windows 10 2004 ומעלה), כדי שזכוכית מגדלת
    /// או דוגם צבעים לא יצלמו את עצמם. false מחזיר למצב רגיל.
    /// </summary>
    public static void ExcludeFromCapture(DependencyObject el, bool exclude)
    {
        var h = HostHandle(el);
        if (h != IntPtr.Zero) SetWindowDisplayAffinity(h, exclude ? 0x11u : 0u);
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}

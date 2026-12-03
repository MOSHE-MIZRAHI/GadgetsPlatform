using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Gadgets.Plugins.Core.Desk;

/// <summary>
/// קריאות מערכת משותפות לגאדג'טי התצוגה: אייקוני שולחן העבודה, בקשת "להשאיר ער", מסכים וחלונות.
/// </summary>
internal static class DeskNative
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public int W => Right - Left; public int H => Bottom - Top; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int v, int size);

    // ---------- אייקוני שולחן העבודה ----------

    /// <summary>מוצא את רשימת האייקונים של שולחן העבודה (Progman או WorkerW).</summary>
    private static IntPtr DesktopListView()
    {
        var defView = FindWindowEx(FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
        if (defView == IntPtr.Zero)
        {
            EnumWindows((h, _) =>
            {
                var sb = new StringBuilder(32);
                GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() != "WorkerW") return true;
                var d = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (d == IntPtr.Zero) return true;
                defView = d;
                return false;
            }, IntPtr.Zero);
        }
        return defView == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
    }

    /// <summary>מסתיר/מציג את אייקוני שולחן העבודה (זמני: מתאפס כש-Explorer מופעל מחדש).</summary>
    public static void SetDesktopIcons(bool visible)
    {
        var lv = DesktopListView();
        if (lv != IntPtr.Zero) ShowWindow(lv, visible ? 5 : 0);
    }

    public static bool DesktopIconsVisible() { var lv = DesktopListView(); return lv == IntPtr.Zero || IsWindowVisible(lv); }

    // ---------- מסכים ----------

    public record struct Monitor(RECT Bounds, RECT Work, bool Primary);

    public static List<Monitor> Monitors()
    {
        var list = new List<Monitor>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(h, ref mi)) list.Add(new Monitor(mi.rcMonitor, mi.rcWork, (mi.dwFlags & 1) != 0));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static RECT WorkAreaOf(IntPtr hwnd)
    {
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref mi);
        return mi.rcWork;
    }

    public static void Place(IntPtr hwnd, int x, int y, int w, int h, bool topmost = false) =>
        SetWindowPos(hwnd, topmost ? new IntPtr(-1) : IntPtr.Zero, x, y, w, h, 0x0040 | (topmost ? 0u : 0x0004u));

    // ---------- חלונות ----------

    private static readonly uint s_ourPid = (uint)Environment.ProcessId;

    /// <summary>האם זה חלון "אמיתי" של אפליקציה (גלוי, עם כותרת, לא שלנו, לא כלי).</summary>
    public static bool IsAppWindow(IntPtr h)
    {
        if (h == IntPtr.Zero || !IsWindowVisible(h)) return false;
        GetWindowThreadProcessId(h, out var pid);
        if (pid == s_ourPid) return false;
        var ex = GetWindowLong(h, -20);
        if ((ex & 0x80) != 0) return false; // WS_EX_TOOLWINDOW
        if (GetWindow(h, 4) != IntPtr.Zero) return false; // יש בעלים (דיאלוג)
        if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return false; // מוסתר (שולחן עבודה וירטואלי אחר)
        var sb = new StringBuilder(256);
        if (GetWindowText(h, sb, sb.Capacity) == 0) return false;
        GetClassName(h, sb.Clear(), sb.Capacity);
        var cls = sb.ToString();
        return cls is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    /// <summary>חלונות האפליקציה הגלויים (לא ממוזערים), לפי סדר Z (העליון ראשון).</summary>
    public static List<IntPtr> AppWindows()
    {
        var list = new List<IntPtr>();
        EnumWindows((h, _) => { if (IsAppWindow(h) && !IsIconic(h)) list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    /// <summary>
    /// ממקם חלון בדיוק במלבן הנתון, כולל תיקון לגבול השקוף של Windows 10/11 (כ-7 פיקסלים בכל צד).
    /// </summary>
    public static void Snap(IntPtr hwnd, int x, int y, int w, int h)
    {
        if (IsZoomed(hwnd) || IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE
        int l = 0, t = 0, r = 0, b = 0;
        if (GetWindowRect(hwnd, out var wr) && DwmGetWindowAttribute(hwnd, 9, out RECT fr, Marshal.SizeOf<RECT>()) == 0)
        {
            l = fr.Left - wr.Left; t = fr.Top - wr.Top; r = wr.Right - fr.Right; b = wr.Bottom - fr.Bottom;
        }
        SetWindowPos(hwnd, IntPtr.Zero, x - l, y - t, w + l + r, h + t + b, 0x0004 | 0x0040);
    }

    public static void Maximize(IntPtr hwnd) => ShowWindow(hwnd, 3);
    public static void Focus(IntPtr hwnd) => SetForegroundWindow(hwnd);

    // ---------- להשאיר ער (בקשת חשמל נפרדת, לא מתנגשת בגאדג'ט "השאר ער") ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct REASON_CONTEXT { public uint Version, Flags; [MarshalAs(UnmanagedType.LPWStr)] public string Reason; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr PowerCreateRequest(ref REASON_CONTEXT ctx);
    [DllImport("kernel32.dll")] private static extern bool PowerSetRequest(IntPtr h, int type);
    [DllImport("kernel32.dll")] private static extern bool PowerClearRequest(IntPtr h, int type);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

    public sealed class AwakeRequest : IDisposable
    {
        private IntPtr _h;
        public AwakeRequest(string reason)
        {
            var ctx = new REASON_CONTEXT { Version = 0, Flags = 1, Reason = reason };
            _h = PowerCreateRequest(ref ctx);
            if (_h != IntPtr.Zero && _h != new IntPtr(-1)) { PowerSetRequest(_h, 0); PowerSetRequest(_h, 1); }
        }
        public void Dispose()
        {
            if (_h == IntPtr.Zero || _h == new IntPtr(-1)) return;
            PowerClearRequest(_h, 0); PowerClearRequest(_h, 1); CloseHandle(_h); _h = IntPtr.Zero;
        }
    }

    public static void Shell(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { } }
}

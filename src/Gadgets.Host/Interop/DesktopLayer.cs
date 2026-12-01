using System;
using System.Runtime.InteropServices;
using static Gadgets.Host.Interop.NativeMethods;

namespace Gadgets.Host.Interop;

/// <summary>אסטרטגיה למצב "שולחן עבודה בלבד".</summary>
public enum DesktopStrategy
{
    /// <summary>
    /// ברירת מחדל: הבועה הופכת לחלון "בבעלות" חלון שולחן העבודה (Progman/WorkerW שמחזיק את האייקונים).
    /// כך היא נשארת מעל האייקונים, מתחת לאפליקציות, ונשארת גלויה ב-Win+D כמו גאדג'טים של Windows 7.
    /// </summary>
    DesktopOwner,

    /// <summary>
    /// חלופה: הבועה נדחפת לתחתית סדר החלונות, וכששולחן העבודה מקבל פוקוס (למשל Win+D)
    /// היא מורמת זמנית מעליו.
    /// </summary>
    BottomMost,
}

/// <summary>
/// איתור חלון שולחן העבודה והצמדת בועות אליו.
/// </summary>
internal static class DesktopLayer
{
    /// <summary>
    /// מחזיר את החלון העליון שמכיל את SHELLDLL_DefView (שכבת האייקונים), או IntPtr.Zero.
    /// בגרסאות שונות של Windows זה Progman או אחד מחלונות WorkerW.
    /// </summary>
    public static IntPtr FindDesktopIconHost()
    {
        var progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            return progman;

        var found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return found != IntPtr.Zero ? found : progman;
    }

    /// <summary>האם החלון הוא חלק משולחן העבודה (Progman / WorkerW).</summary>
    public static bool IsDesktopWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var cls = GetClassName(hwnd);
        return cls is "Progman" or "WorkerW";
    }

    /// <summary>קובע את בעלי החלון (Owner). IntPtr.Zero מנתק.</summary>
    public static void SetOwner(IntPtr hwnd, IntPtr owner) =>
        SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, owner);

    public static IntPtr GetOwner(IntPtr hwnd) => GetWindowLongPtr(hwnd, GWLP_HWNDPARENT);

    public static void SendToBottom(IntPtr hwnd) =>
        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);

    public static void BringAboveDesktop(IntPtr hwnd) =>
        SetWindowPos(hwnd, IntPtr.Zero /* HWND_TOP */, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    public static void SetTopMost(IntPtr hwnd, bool topMost) =>
        SetWindowPos(hwnd, topMost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
}

/// <summary>
/// מאזין לשינוי החלון הפעיל במערכת (EVENT_SYSTEM_FOREGROUND).
/// משמש את אסטרטגיית BottomMost לזיהוי Win+D / לחיצה על שולחן העבודה.
/// </summary>
internal sealed class ForegroundWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    private delegate void WinEventDelegate(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventDelegate proc, uint pid, uint tid, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr hook);

    private readonly WinEventDelegate _proc; // מחזיקים הפניה כדי שה-GC לא יאסוף את ה-delegate
    private IntPtr _hook;

    /// <summary>נורה עם החלון הפעיל החדש (על חוט הממשק, כי ה-hook נרשם ממנו).</summary>
    public event Action<IntPtr>? ForegroundChanged;

    public ForegroundWatcher()
    {
        _proc = (_, _, hwnd, _, _, _, _) => ForegroundChanged?.Invoke(hwnd);
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
    }
}

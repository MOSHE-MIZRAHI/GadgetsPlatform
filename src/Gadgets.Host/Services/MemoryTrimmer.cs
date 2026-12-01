using System;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Gadgets.Host.Services;

/// <summary>
/// שומר על צריכת זיכרון נמוכה: אחרי ההפעלה, אחרי סגירת לוח הבקרה ומדי כמה דקות
/// מנקה את ערימת ה-GC (כולל דחיסה) ומחזיר ל-Windows דפי זיכרון שלא בשימוש.
/// הבועות עצמן כמעט לא מקצות זיכרון, כך שהניקוי זול (מילישניות בודדות).
/// </summary>
internal static class MemoryTrimmer
{
    private static DispatcherTimer? s_periodic;
    private static DispatcherTimer? s_soon;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

    public static void Start()
    {
        s_periodic = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMinutes(3) };
        s_periodic.Tick += (_, _) => Trim();
        s_periodic.Start();
        TrimSoon(TimeSpan.FromSeconds(8)); // אחרי שכל הבועות עלו
    }

    /// <summary>ניקוי בעוד רגע, כשהממשק פנוי (למשל אחרי סגירת חלון).</summary>
    public static void TrimSoon(TimeSpan? delay = null)
    {
        s_soon ??= new DispatcherTimer(DispatcherPriority.ApplicationIdle);
        s_soon.Stop();
        s_soon.Interval = delay ?? TimeSpan.FromSeconds(2);
        s_soon.Tick -= OnSoon;
        s_soon.Tick += OnSoon;
        s_soon.Start();
    }

    private static void OnSoon(object? sender, EventArgs e)
    {
        s_soon?.Stop();
        Trim();
    }

    public static void Trim()
    {
        try
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            using var p = Process.GetCurrentProcess();
            SetProcessWorkingSetSize(p.Handle, -1, -1);
        }
        catch (Exception ex)
        {
            Logger.Warn("ניקוי זיכרון נכשל: " + ex.Message);
        }
    }

    public static void Stop()
    {
        s_periodic?.Stop();
        s_soon?.Stop();
    }
}

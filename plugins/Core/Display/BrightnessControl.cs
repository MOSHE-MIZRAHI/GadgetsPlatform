using System.Management;
using Gadgets.Plugins.Core.Common;

namespace Gadgets.Plugins.Core.Display;

/// <summary>
/// בהירות לכל המסכים יחד:
///  • מסך מובנה (מחשב נייד): WMI, מחלקות WmiMonitorBrightness / WmiMonitorBrightnessMethods.
///  • מסכים חיצוניים: DDC/CI דרך dxva2 (המסך צריך לתמוך ב-DDC/CI, ובחלק מהמסכים יש להפעיל זאת בתפריט שלו).
/// הפעולות איטיות (DDC יכול לקחת עשרות מילישניות למסך), ולכן נקראות רק מחוט רקע.
/// </summary>
internal static class BrightnessControl
{
    private static readonly object s_lock = new();

    public sealed record Snapshot(int? Level, int InternalCount, int ExternalCount);

    /// <summary>קורא בהירות (ממוצע של כל המסכים שנתמכים) ומספר המסכים מכל סוג.</summary>
    public static Snapshot Read()
    {
        lock (s_lock)
        {
            var levels = new List<int>();
            var internalCount = 0;
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
                foreach (ManagementObject mo in searcher.Get())
                {
                    using (mo)
                    {
                        levels.Add(Convert.ToInt32(mo["CurrentBrightness"]));
                        internalCount++;
                    }
                }
            }
            catch { /* אין מסך מובנה (מחשב שולחני) */ }

            var externalCount = 0;
            ForEachPhysicalMonitor(h =>
            {
                if (Native.GetMonitorBrightness(h, out var min, out var cur, out var max) && max > min)
                {
                    levels.Add((int)Math.Round((cur - min) * 100.0 / (max - min)));
                    externalCount++;
                }
            });

            return new Snapshot(levels.Count == 0 ? null : (int)Math.Round(levels.Average()), internalCount, externalCount);
        }
    }

    /// <summary>קובע בהירות 0–100 לכל המסכים.</summary>
    public static void Set(int level)
    {
        level = Math.Clamp(level, 0, 100);
        lock (s_lock)
        {
            try
            {
                using var cls = new ManagementClass(@"root\WMI", "WmiMonitorBrightnessMethods", null);
                foreach (ManagementObject mo in cls.GetInstances())
                {
                    using (mo)
                        mo.InvokeMethod("WmiSetBrightness", [(uint)1, (byte)level]);
                }
            }
            catch { /* אין מסך מובנה */ }

            ForEachPhysicalMonitor(h =>
            {
                if (Native.GetMonitorBrightness(h, out var min, out _, out var max) && max > min)
                    Native.SetMonitorBrightness(h, (uint)Math.Round(min + (max - min) * level / 100.0));
            });
        }
    }

    /// <summary>עובר על כל המסכים הפיזיים ומשחרר את ה-handles בסוף.</summary>
    private static void ForEachPhysicalMonitor(Action<IntPtr> action)
    {
        var hmons = new List<IntPtr>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref Native.RECT _, IntPtr _) =>
        {
            hmons.Add(h);
            return true;
        }, IntPtr.Zero);

        foreach (var hmon in hmons)
        {
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hmon, out var n) || n == 0) continue;
            var arr = new Native.PHYSICAL_MONITOR[n];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(hmon, n, arr)) continue;
            try
            {
                foreach (var pm in arr)
                {
                    try { action(pm.hPhysicalMonitor); }
                    catch { /* מסך שלא מגיב ל-DDC */ }
                }
            }
            finally { Native.DestroyPhysicalMonitors(n, arr); }
        }
    }
}

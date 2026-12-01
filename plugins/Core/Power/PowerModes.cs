using System.Runtime.InteropServices;
using Gadgets.Plugins.Core.Common;

namespace Gadgets.Plugins.Core.Power;

/// <summary>שלושת מצבי החשמל שהגאדג'ט מציג.</summary>
public enum PowerMode { Saver, Balanced, Performance }

/// <summary>
/// קריאה ושינוי של מצב צריכת החשמל, לפי מקור החשמל הנוכחי (חשמל או סוללה).
///
/// סדר הניסיונות:
///  1. Windows 11: PowerSetUserConfiguredAC/DCPowerMode, כך שההגדרה נשמרת בנפרד לחשמל ולסוללה
///     (בדיוק כמו בהגדרות של Windows), ועוד PowerSetActiveOverlayScheme כדי שתחול מיד.
///  2. Windows 10: PowerSetActiveOverlayScheme (מחוון "מצב צריכת חשמל"). חל על המקור הנוכחי.
///  3. מחשב בלי מחוון (למשל שולחני ב-Windows 10): תוכניות החשמל הקלאסיות
///     (חיסכון / מאוזנת / ביצועים גבוהים). אלה חלות על שני המקורות יחד.
/// </summary>
internal static class PowerModes
{
    // מצבי "שכבה" (overlay) של Windows 10/11
    private static readonly Guid OverlaySaver = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
    private static readonly Guid OverlayBetterBattery = new("3af9b8d9-7c97-431d-ad78-34a8bfea439f");
    private static readonly Guid OverlayBalanced = Guid.Empty;
    private static readonly Guid OverlayPerformance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    // תוכניות חשמל קלאסיות
    private static readonly Guid SchemeSaver = new("a1841308-3541-4fab-bc81-f71556f20b4a");
    private static readonly Guid SchemeBalanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    private static readonly Guid SchemePerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

    /// <summary>מקור החשמל: true = מחובר לחשמל (או מחשב בלי סוללה).</summary>
    public static (bool onAc, int? batteryPercent) Source()
    {
        if (!Native.GetSystemPowerStatus(out var st)) return (true, null);
        var noBattery = (st.BatteryFlag & 128) != 0 || st.BatteryFlag == 255;
        var onAc = noBattery || st.ACLineStatus != 0;
        int? pct = noBattery || st.BatteryLifePercent == 255 ? null : st.BatteryLifePercent;
        return (onAc, pct);
    }

    /// <summary>המצב הנוכחי (לפי התוכנית הקלאסית, ואם היא "מאוזנת", לפי המחוון).</summary>
    public static PowerMode Current()
    {
        var scheme = ActiveScheme();
        if (scheme == SchemeSaver) return PowerMode.Saver;
        if (scheme == SchemePerformance) return PowerMode.Performance;
        try
        {
            if (Native.PowerGetEffectiveOverlayScheme(out var overlay) == 0)
            {
                if (overlay == OverlaySaver) return PowerMode.Saver;
                if (overlay == OverlayPerformance) return PowerMode.Performance;
            }
        }
        catch (EntryPointNotFoundException) { }
        return PowerMode.Balanced;
    }

    /// <summary>מחיל מצב על מקור החשמל הנוכחי. מחזיר תיאור קצר של מה שנעשה (ליומן).</summary>
    public static string Apply(PowerMode mode)
    {
        var (onAc, _) = Source();
        var overlay = mode switch
        {
            PowerMode.Saver => OverlaySaver,
            PowerMode.Performance => OverlayPerformance,
            _ => OverlayBalanced,
        };

        // המחוון עובד רק כשהתוכנית הקלאסית היא "מאוזנת"
        if (ActiveScheme() != SchemeBalanced)
        {
            var b = SchemeBalanced;
            Native.PowerSetActiveScheme(IntPtr.Zero, ref b);
        }

        var userConfigured = false;
        try
        {
            var g = overlay;
            userConfigured = (onAc
                ? Native.PowerSetUserConfiguredACPowerMode(ref g)
                : Native.PowerSetUserConfiguredDCPowerMode(ref g)) == 0;
        }
        catch (EntryPointNotFoundException) { /* לפני Windows 11 */ }

        try
        {
            if (Native.PowerSetActiveOverlayScheme(overlay) == 0 && Current() == mode)
                return userConfigured ? (onAc ? "AC (Win11)" : "DC (Win11)") : "overlay";
        }
        catch (EntryPointNotFoundException) { }

        // חלופה: תוכנית קלאסית
        var scheme = mode switch
        {
            PowerMode.Saver => SchemeSaver,
            PowerMode.Performance => SchemePerformance,
            _ => SchemeBalanced,
        };
        var r = Native.PowerSetActiveScheme(IntPtr.Zero, ref scheme);
        return r == 0 ? "classic" : $"failed ({r})";
    }

    private static Guid ActiveScheme()
    {
        if (Native.PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0 || ptr == IntPtr.Zero) return Guid.Empty;
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { Native.LocalFree(ptr); }
    }

    public static string Name(PowerMode m) => m switch
    {
        PowerMode.Saver => "חיסכון",
        PowerMode.Performance => "ביצועים",
        _ => "מאוזן",
    };
}

using System;
using System.Runtime.InteropServices;
using static Gadgets.Host.Interop.NativeMethods;

namespace Gadgets.Host.Interop;

/// <summary>סוג אפקט הזכוכית מאחורי הבועה.</summary>
public enum GlassMode
{
    /// <summary>בחירה אוטומטית: Acrylic ב-Windows 11, טשטוש רגיל ב-Windows 10 (חלק יותר בגרירה).</summary>
    Auto,
    Acrylic,
    Blur,
    /// <summary>ללא טשטוש, רק רקע שקוף-למחצה (הכי חסכוני).</summary>
    None,
}

/// <summary>
/// מפעיל טשטוש/Acrylic של DWM מאחורי חלון שקוף, וחותך את החלון לפינות מעוגלות
/// כדי שהטשטוש לא "יברח" מחוץ לצורת הבועה.
/// </summary>
internal static class GlassEffect
{
    public static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    /// <summary>מחיל את האפקט. מחזיר false אם ה-API לא זמין (המראה יישאר שקוף-למחצה בלבד).</summary>
    public static bool Apply(IntPtr hwnd, GlassMode mode)
    {
        if (mode == GlassMode.Auto) mode = IsWindows11 ? GlassMode.Acrylic : GlassMode.Blur;

        var accent = new AccentPolicy
        {
            AccentState = mode switch
            {
                GlassMode.Acrylic => AccentState.EnableAcrylicBlurBehind,
                GlassMode.Blur => AccentState.EnableBlurBehind,
                _ => AccentState.Disabled,
            },
            AccentFlags = 2,
            // גוון כהה עדין (AABBGGRR). ב-Acrylic אלפא 0 גורם לבאג גרפי, לכן לפחות 0x01.
            GradientColor = mode == GlassMode.Acrylic ? 0x18202020u : 0x00000000u,
        };

        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = 19, Data = ptr, SizeOfData = size };
            return SetWindowCompositionAttribute(hwnd, ref data) != 0;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// חותך את החלון למלבן מעוגל בגודל הפיזי (פיקסלים). נקרא בכל שינוי גודל או DPI.
    /// </summary>
    public static void ApplyRoundedRegion(IntPtr hwnd, int widthPx, int heightPx, int radiusPx)
    {
        if (widthPx <= 0 || heightPx <= 0) return;
        // ב-Windows 11 מבטלים את העיגול של המערכת כדי שלא יתנגש עם האזור שלנו
        if (IsWindows11)
        {
            var pref = DWMWCP_DONOTROUND;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
        }
        var rgn = CreateRoundRectRgn(0, 0, widthPx + 1, heightPx + 1, radiusPx * 2, radiusPx * 2);
        // אחרי SetWindowRgn המערכת אחראית על האזור, אין לשחרר אותו בעצמנו
        _ = SetWindowRgn(hwnd, rgn, true);
    }
}

using System;
using Microsoft.Win32;
using Gadgets.Host.Services;

namespace Gadgets.Host.Tray;

/// <summary>
/// הפעלה עם עליית Windows דרך מפתח הרישום HKCU\...\Run (לא דורש הרשאות מנהל).
/// </summary>
internal static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GadgetsPlatform";

    private static string ExePath => Environment.ProcessPath ?? "";

    /// <summary>הפרמטר שהרשומה מעבירה, כדי שהפעלה עם Windows תתחיל במגש, והפעלה ידנית תפתח את לוח הבקרה.</summary>
    public const string AutoStartArg = "--autostart";
    private static string RunValue => $"\"{ExePath}\" {AutoStartArg}";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            var v = key?.GetValue(ValueName) as string;
            // אם התוכנה הועברה לתיקייה אחרת, הרשומה הישנה לא נחשבת פעילה
            return v != null && v.Contains(ExePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// שם הקובץ כולל את מספר הגרסה, ולכן אחרי עדכון הרשומה מצביעה על הקובץ הישן.
    /// אם ההפעלה עם Windows הייתה פעילה, והקובץ הישן נמחק או נמצא באותה תיקייה, מעבירים אותה לקובץ הנוכחי.
    /// </summary>
    public static void FollowCurrentExe()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(ValueName) is not string v || ExePath.Length == 0) return;
            // הערך: "נתיב" --autostart (בגרסאות ישנות בלי הפרמטר)
            var t = v.Trim();
            var old = t.StartsWith('"') && t.IndexOf('"', 1) > 0 ? t[1..t.IndexOf('"', 1)] : t;
            if (string.Equals(old, ExePath, StringComparison.OrdinalIgnoreCase))
            {
                if (!t.Contains(AutoStartArg)) key.SetValue(ValueName, RunValue);
                return;
            }
            var sameFolder = string.Equals(System.IO.Path.GetDirectoryName(old), System.IO.Path.GetDirectoryName(ExePath), StringComparison.OrdinalIgnoreCase);
            if (sameFolder || !System.IO.File.Exists(old)) key.SetValue(ValueName, RunValue);
        }
        catch (Exception ex)
        {
            Logger.Error("עדכון נתיב ההפעלה עם Windows נכשל", ex);
        }
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue(ValueName, RunValue);
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Logger.Error("עדכון ההפעלה עם Windows נכשל", ex);
        }
    }
}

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

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue(ValueName, $"\"{ExePath}\"");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Logger.Error("עדכון ההפעלה עם Windows נכשל", ex);
        }
    }
}

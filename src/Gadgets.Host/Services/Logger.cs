using System;
using System.IO;
using Gadgets.Host.Settings;
using Gadgets.Sdk;

namespace Gadgets.Host.Services;

/// <summary>
/// יומן קבצים פשוט ב-%LocalAppData%\GadgetsPlatform\logs\host.log.
/// הקובץ מתחלף כשהוא עובר 1MB (נשמר גיבוי אחד).
/// </summary>
public static class Logger
{
    private static readonly object s_lock = new();
    private static string? s_path;
    private static string? s_last;
    private static DateTime s_lastAt;
    private static int s_repeats;

    public static string LogPath => s_path ??= InitPath();

    private static string InitPath()
    {
        var dir = Path.Combine(SettingsStore.LocalDataRoot, "logs");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "host.log");
    }

    public static void Info(string message) => Write("INFO", message, null);
    public static void Warn(string message) => Write("WARN", message, null);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            lock (s_lock)
            {
                // הודעה זהה שחוזרת שוב ושוב (למשל גאדג'ט שבודק כל 2 שניות ונכשל) לא ממלאת את היומן:
                // נרשמת פעם אחת, ואחר כך רק סיכום של כמה פעמים חזרה, לכל היותר פעם בעשר דקות
                var key = level + message;
                if (ex == null && key == s_last && DateTime.Now - s_lastAt < TimeSpan.FromMinutes(10)) { s_repeats++; return; }
                if (s_repeats > 0 && key == s_last) message += $" (חזר {s_repeats} פעמים נוספות)";
                s_last = key; s_lastAt = DateTime.Now; s_repeats = 0;
                var fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 1_000_000)
                    File.Move(LogPath, LogPath + ".old", overwrite: true);
                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
                if (ex != null) line += Environment.NewLine + ex;
                File.AppendAllText(LogPath, line + Environment.NewLine);
            }
        }
        catch { /* יומן לעולם לא מפיל את התוכנה */ }
    }
}

/// <summary>יומן לתוסף ספציפי: מוסיף את מזהה התוסף לכל שורה.</summary>
internal sealed class PluginLogger(string pluginId) : IGadgetLogger
{
    public void Info(string message) => Logger.Info($"[{pluginId}] {message}");
    public void Warn(string message) => Logger.Warn($"[{pluginId}] {message}");
    public void Error(string message, Exception? exception = null) => Logger.Error($"[{pluginId}] {message}", exception);
}

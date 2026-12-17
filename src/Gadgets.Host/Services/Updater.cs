using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using Gadgets.Host.Localization;
using Gadgets.Host.Settings;

namespace Gadgets.Host.Services;

/// <summary>
/// עדכונים דרך מאגר GitHub ציבורי שמחזיק רק קבצי הורדה (הקוד נשאר במאגר הפרטי).
/// במאגר יש קובץ latest.json בענף main:
///   { "version": "0.16.0", "notes": "מה חדש...", "url": "https://.../GadgetsPlatform-v0.16.0-win-x64.zip" }
/// הבדיקה: בהפעלה (פעם ב-12 שעות לכל היותר) ובכפתור "בדיקת עדכונים" באודות.
/// ההתקנה: הורדת ה-zip, חילוץ ה-EXE החדש ליד הישן, ואז סקריפט קטן שמחכה לסגירה, מוחק את הישן ומפעיל את החדש.
/// </summary>
internal static class Updater
{
    /// <summary>מאגר ברירת המחדל. אפשר לשנות בקובץ ההגדרות (UpdateRepo).</summary>
    public const string DefaultRepo = "MOSHE-MIZRAHI/gadgets-updates";

    public sealed record Info(Version Version, string Notes, string Url);

    public static Version Current
    {
        get { var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0); return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
    }

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("GadgetsPlatform-Updater");
        return c;
    }

    private static string Repo(AppSettings s) => string.IsNullOrWhiteSpace(s.UpdateRepo) ? DefaultRepo : s.UpdateRepo.Trim();

    /// <summary>מחזיר את פרטי הגרסה האחרונה במאגר, או null אם אין חיבור/קובץ.</summary>
    public static async Task<Info?> CheckAsync(AppSettings s)
    {
        try
        {
            var url = $"https://raw.githubusercontent.com/{Repo(s)}/main/latest.json?t={DateTime.UtcNow.Ticks}";
            var json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            var ver = Version.Parse(r.GetProperty("version").GetString()!.TrimStart('v', 'V'));
            var notes = r.TryGetProperty("notes", out var n) ? n.GetString() ?? "" : "";
            var dl = r.GetProperty("url").GetString()!;
            s.LastUpdateCheck = DateTime.UtcNow;
            return new Info(new Version(ver.Major, ver.Minor, Math.Max(0, ver.Build)), notes, dl);
        }
        catch (Exception ex)
        {
            Logger.Warn("בדיקת עדכון נכשלה: " + ex.Message);
            return null;
        }
    }

    /// <summary>בדיקה שקטה בהפעלה: מציגה הודעה רק אם יש גרסה חדשה שהמשתמש לא דילג עליה.</summary>
    public static async Task CheckOnStartupAsync(SettingsStore store)
    {
        var s = store.Current;
        if (!s.AutoCheckUpdates) return;
        if (s.LastUpdateCheck is DateTime last && DateTime.UtcNow - last < TimeSpan.FromHours(12)) return;
        await Task.Delay(TimeSpan.FromSeconds(20));
        var info = await CheckAsync(s);
        store.RequestSave();
        if (info == null || info.Version <= Current || info.Version.ToString() == s.SkippedUpdate) return;
        Offer(info, store, manual: false);
    }

    /// <summary>שואל את המשתמש אם לעדכן, ומתקין אם אישר.</summary>
    public static void Offer(Info info, SettingsStore store, bool manual)
    {
        var text = Loc.Format("Update_Available", info.Version, Current)
                 + (string.IsNullOrWhiteSpace(info.Notes) ? "" : "\n\n" + info.Notes.Trim())
                 + "\n\n" + Loc.Get("Update_Ask");
        var res = MessageBox.Show(text, Loc.Get("AppName"), manual ? MessageBoxButton.YesNo : MessageBoxButton.YesNoCancel,
            MessageBoxImage.Information, MessageBoxResult.Yes, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        if (res == MessageBoxResult.Yes) _ = InstallAsync(info);
        else if (res == MessageBoxResult.No && !manual) { store.Current.SkippedUpdate = info.Version.ToString(); store.RequestSave(); }
    }

    private static bool _installing;

    public static async Task InstallAsync(Info info)
    {
        if (_installing) return;
        _installing = true;
        try
        {
            var me = Environment.ProcessPath ?? throw new InvalidOperationException("נתיב ה-EXE לא ידוע");
            var tmp = Path.Combine(Path.GetTempPath(), "GadgetsUpdate");
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { tmp = Path.Combine(Path.GetTempPath(), "GadgetsUpdate-" + Environment.TickCount64); }
            Directory.CreateDirectory(tmp);

            Logger.Info($"מוריד עדכון {info.Version}: {info.Url}");
            var file = Path.Combine(tmp, info.Url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? "new.exe" : "update.zip");
            await using (var src = await Http.GetStreamAsync(info.Url))
            await using (var dst = File.Create(file))
                await src.CopyToAsync(dst);

            string newExe;
            if (file.EndsWith(".zip"))
            {
                var outDir = Path.Combine(tmp, "x");
                ZipFile.ExtractToDirectory(file, outDir);
                newExe = Directory.GetFiles(outDir, "*.exe", SearchOption.AllDirectories)
                    .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault()
                    ?? throw new InvalidDataException("לא נמצא EXE בקובץ העדכון");
            }
            else newExe = file;

            // ה-EXE החדש נשמר ליד הישן, בשם עם מספר הגרסה (התיקייה של המשתמש, בלי הרשאות מנהל)
            var dir = Path.GetDirectoryName(me)!;
            var name = Path.GetFileName(newExe).StartsWith("Gadgets", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(newExe) != "new.exe"
                ? Path.GetFileName(newExe) : $"Gadgets-v{info.Version}.exe";
            var target = Path.Combine(dir, name);
            if (string.Equals(target, me, StringComparison.OrdinalIgnoreCase)) target = Path.Combine(dir, $"Gadgets-v{info.Version}-new.exe");
            File.Copy(newExe, target, true);

            // סקריפט: מחכה שהתהליך הנוכחי ייסגר, מוחק את הישן, מפעיל את החדש ומוחק את עצמו
            var script = Path.Combine(Path.GetTempPath(), "GadgetsUpdate.cmd");
            var pid = Environment.ProcessId;
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine(":wait");
            sb.AppendLine($"tasklist /FI \"PID eq {pid}\" 2>nul | find \" {pid} \" >nul && (timeout /t 1 /nobreak >nul & goto wait)");
            sb.AppendLine($"del /f /q \"{me}\" >nul 2>&1");
            sb.AppendLine($"start \"\" \"{target}\"");
            sb.AppendLine($"rmdir /s /q \"{tmp}\" >nul 2>&1");
            sb.AppendLine("del \"%~f0\"");
            File.WriteAllText(script, sb.ToString(), new UTF8Encoding(false));
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });

            Logger.Info($"העדכון ל-{info.Version} מוכן, נסגר ומופעל מחדש");
            App.RequestExit?.Invoke();
        }
        catch (Exception ex)
        {
            Logger.Error("התקנת העדכון נכשלה", ex);
            MessageBox.Show(Loc.Format("Update_Failed", ex.Message), Loc.Get("AppName"),
                MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }
        finally { _installing = false; }
    }
}

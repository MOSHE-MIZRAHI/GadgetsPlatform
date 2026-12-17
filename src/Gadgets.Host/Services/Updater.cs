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
            // קודם דרך ה-API של GitHub (מתעדכן מיד), ואם נחסם (מגבלת 60 בדיקות לשעה) דרך raw (מטמון של עד 5 דקות)
            string json;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo(s)}/contents/latest.json?ref=main");
                req.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
                using var res = await Http.SendAsync(req);
                res.EnsureSuccessStatusCode();
                json = await res.Content.ReadAsStringAsync();
            }
            catch (HttpRequestException)
            {
                json = await Http.GetStringAsync($"https://raw.githubusercontent.com/{Repo(s)}/main/latest.json");
            }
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

    /// <summary>מצב ההורדה לחלון ההתקדמות.</summary>
    public readonly record struct DownloadProgress(long Received, long Total, double BytesPerSecond);

    private static Panel.UpdateWindow? s_window;

    /// <summary>מציג את חלון העדכון (בעברית, עם התקדמות ההורדה).</summary>
    public static void Offer(Info info, SettingsStore store, bool manual)
    {
        if (s_window != null) { s_window.Activate(); return; }
        var w = new Panel.UpdateWindow(info, manual);
        s_window = w;
        w.Closed += (_, _) =>
        {
            s_window = null;
            if (w.Skipped is null) { store.Current.SkippedUpdate = info.Version.ToString(); store.RequestSave(); }
        };
        w.Show();
        w.Activate();
    }

    private static bool _installing;

    /// <summary>מוריד ומתקין. מחזיר false אם בוטל; זורק חריגה אם נכשל. בהצלחה התוכנה נסגרת ונפתחת בגרסה החדשה.</summary>
    public static async Task<bool> InstallAsync(Info info, IProgress<DownloadProgress> progress, System.Threading.CancellationToken ct, Action<string> status)
    {
        if (_installing) return false;
        _installing = true;
        var tmp = Path.Combine(Path.GetTempPath(), "GadgetsUpdate");
        try
        {
            var me = Environment.ProcessPath ?? throw new InvalidOperationException("נתיב ה-EXE לא ידוע");
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { tmp = Path.Combine(Path.GetTempPath(), "GadgetsUpdate-" + Environment.TickCount64); }
            Directory.CreateDirectory(tmp);

            Logger.Info($"מוריד עדכון {info.Version}: {info.Url}");
            var file = Path.Combine(tmp, info.Url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? "new.exe" : "update.zip");
            using (var res = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                res.EnsureSuccessStatusCode();
                var total = res.Content.Headers.ContentLength ?? -1;
                await using var src = await res.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(file);
                var buf = new byte[81920];
                long got = 0, lastBytes = 0;
                var sw = Stopwatch.StartNew();
                double lastT = 0, speed = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    got += n;
                    var t = sw.Elapsed.TotalSeconds;
                    if (t - lastT >= 0.25)
                    {
                        var inst = (got - lastBytes) / (t - lastT);
                        speed = speed <= 0 ? inst : speed * 0.7 + inst * 0.3; // מהירות מוחלקת
                        lastT = t; lastBytes = got;
                        progress.Report(new DownloadProgress(got, total, speed));
                    }
                }
                progress.Report(new DownloadProgress(got, total, speed));
                if (total > 0 && got != total) throw new IOException("ההורדה לא הושלמה");
            }
            status(Loc.Get("Update_Installing"));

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
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Logger.Info("הורדת העדכון בוטלה");
            try { Directory.Delete(tmp, true); } catch { }
            return false;
        }
        finally { _installing = false; }
    }
}

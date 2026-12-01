using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;

namespace Gadgets.Host.Plugins;

/// <summary>
/// מיקום התוספים המובנים.
/// בבנייה רגילה הם בתיקיית plugins ליד התוכנה. בגרסת ה-EXE היחיד הם ארוזים בתוך הקובץ כ-zip,
/// ונפרסים פעם אחת ל-%LocalAppData%\GadgetsPlatform\builtin\&lt;טביעה&gt;\ (טביעה חדשה בכל גרסה).
/// </summary>
internal static class BuiltInPlugins
{
    private const string ResourceName = "Gadgets.BuiltInPlugins.zip";
    private const string DoneMarker = ".extracted";

    public static string Directory { get; private set; } = Path.Combine(AppContext.BaseDirectory, "plugins");

    public static void Prepare()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "plugins");
        if (System.IO.Directory.Exists(local)) { Directory = local; return; }

        using var zip = typeof(BuiltInPlugins).Assembly.GetManifestResourceStream(ResourceName);
        if (zip == null) return;

        try
        {
            var hash = Convert.ToHexString(SHA256.HashData(zip))[..16].ToLowerInvariant();
            zip.Position = 0;

            var root = Path.Combine(SettingsStore.LocalDataRoot, "builtin");
            var target = Path.Combine(root, hash);
            if (!File.Exists(Path.Combine(target, DoneMarker)))
            {
                if (System.IO.Directory.Exists(target)) System.IO.Directory.Delete(target, recursive: true);
                ZipFile.ExtractToDirectory(zip, target, overwriteFiles: true);
                File.WriteAllText(Path.Combine(target, DoneMarker), DateTime.Now.ToString("O"));
                Logger.Info($"תוספים מובנים נפרסו אל {target}");
            }
            Directory = target;

            // ניקוי גרסאות ישנות (לא קריטי אם נכשל)
            foreach (var old in System.IO.Directory.GetDirectories(root))
            {
                if (string.Equals(old, target, StringComparison.OrdinalIgnoreCase)) continue;
                try { System.IO.Directory.Delete(old, recursive: true); } catch { }
            }
        }
        catch (Exception ex)
        {
            Logger.Error("פריסת התוספים המובנים נכשלה", ex);
        }
    }
}

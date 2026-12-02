using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Gadgets.Sdk;

namespace Gadgets.Host.Plugins;

/// <summary>
/// התקנת תוסף מקובץ zip (בגרירה ללוח הבקרה): פריסה לתיקייה זמנית, אימות ה-manifest,
/// והעברה לתיקיית התוספים של המשתמש. עובד גם לתוספי DLL וגם לתוספי HTML.
/// </summary>
internal static class PluginInstaller
{
    /// <summary>מתקין ומחזיר את שמות הגאדג'טים שהותקנו. זורק חריגה עם הסבר בעברית אם הקובץ לא תקין.</summary>
    public static string Install(string zipPath)
    {
        var root = PluginCatalog.UserDirectory;
        Directory.CreateDirectory(root);
        var temp = Path.Combine(root, ".install-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            // ExtractToDirectory חוסם נתיבים שבורחים מהתיקייה (../)
            ZipFile.ExtractToDirectory(zipPath, temp);

            // ה-manifest יכול להיות בשורש ה-zip או בתיקייה אחת בתוכו
            var dir = temp;
            if (!HasManifest(dir) && Directory.GetDirectories(dir) is [var only] && Directory.GetFiles(dir).Length == 0) dir = only;
            if (!HasManifest(dir)) throw new InvalidDataException("לא נמצא manifest.json בקובץ.");

            var manifests = Manifests(dir).Select(GadgetManifest.Load).ToList();
            foreach (var m in manifests)
            {
                if (!Settings.GadgetSettingsStore.IsSafeId(m.Id)) throw new InvalidDataException($"מזהה לא חוקי: {m.Id}");
                if (!File.Exists(Path.Combine(dir, m.Entry))) throw new InvalidDataException($"הקובץ {m.Entry} חסר בחבילה.");
            }

            var target = Path.Combine(root, manifests[0].Id);
            if (Directory.Exists(target))
            {
                try { Directory.Delete(target, recursive: true); }
                catch { throw new IOException("גרסה קודמת של התוסף בשימוש. סגרו את הבועות שלו או הפעילו מחדש את התוכנה ונסו שוב."); }
            }
            Directory.Move(dir, target);
            return string.Join(", ", manifests.Select(m => m.Name));
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch { }
        }
    }

    private static bool HasManifest(string dir) => Manifests(dir).Any();

    private static IEnumerable<string> Manifests(string dir)
    {
        var main = Path.Combine(dir, "manifest.json");
        if (File.Exists(main)) yield return main;
        foreach (var f in Directory.GetFiles(dir, "*.gadget.json")) yield return f;
    }
}

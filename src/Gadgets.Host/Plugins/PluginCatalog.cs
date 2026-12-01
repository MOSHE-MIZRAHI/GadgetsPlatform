using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Gadgets.Host.Localization;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;
using Gadgets.Sdk;

namespace Gadgets.Host.Plugins;

/// <summary>תוסף שנמצא בדיסק ועבר אימות.</summary>
internal sealed class PluginInfo
{
    public required GadgetManifest Manifest { get; init; }

    /// <summary>לתוספי dotnet: הספרייה שנטענה (נטענת רק בפעם הראשונה שיוצרים בועה).</summary>
    public Assembly? Assembly { get; set; }
    public Type? GadgetType { get; set; }

    public bool IsWeb => Manifest.Type == "web";
}

/// <summary>
/// סורק את תיקיות התוספים, קורא manifest.json, וטוען תוספים בצורה מבודדת.
/// תיקיות שנסרקות:
///   1. plugins\ ליד קובץ ההפעלה (תוספים מובנים)
///   2. %AppData%\GadgetsPlatform\plugins\ (תוספים שהמשתמש הוסיף)
/// כשאותו id מופיע בשתיהן, התיקייה של המשתמש מנצחת (כך אפשר לעדכן תוסף בלי הרשאות מנהל).
/// </summary>
internal sealed class PluginCatalog
{
    private readonly Dictionary<string, PluginInfo> _plugins = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>ספריות שכבר נטענו, לפי נתיב מלא. כמה גאדג'טים יכולים לחלוק DLL אחד.</summary>
    private readonly Dictionary<string, Assembly> _assemblies = new(StringComparer.OrdinalIgnoreCase);

    public static string BuiltInDirectory => Path.Combine(AppContext.BaseDirectory, "plugins");
    public static string UserDirectory => Path.Combine(SettingsStore.AppDataRoot, "plugins");

    public IReadOnlyCollection<PluginInfo> All => _plugins.Values;

    public List<string> Errors { get; } = [];

    public PluginInfo? Find(string id) => _plugins.GetValueOrDefault(id);

    /// <summary>
    /// סריקה (או סריקה חוזרת). תוספי DLL שכבר נטענו נשארים בזיכרון עד הפעלה מחדש
    /// של התוכנה, כי ב-.NET אי אפשר לפרוק ספריית WPF בבטחה. תוספים חדשים יתווספו מיד.
    /// </summary>
    public void Scan()
    {
        Errors.Clear();
        Directory.CreateDirectory(UserDirectory);
        foreach (var root in new[] { BuiltInDirectory, UserDirectory })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var dir in Directory.GetDirectories(root))
            foreach (var manifestPath in ManifestFiles(dir))
            {
                try
                {
                    var m = GadgetManifest.Load(manifestPath);
                    if (_plugins.TryGetValue(m.Id, out var existing) && existing.Assembly != null)
                        continue; // כבר טעון, לא מחליפים באמצע ריצה
                    _plugins[m.Id] = new PluginInfo { Manifest = m };
                }
                catch (Exception ex)
                {
                    var msg = Loc.Format("Error_PluginLoad", Path.GetFileName(dir), ex.Message);
                    Errors.Add(msg);
                    Logger.Warn(msg);
                }
            }
        }
        Logger.Info($"נמצאו {_plugins.Count} תוספים.");
    }

    /// <summary>
    /// קובצי ה-manifest בתיקיית תוסף: manifest.json, וגם *.gadget.json
    /// (תוסף אחד שמכיל כמה גאדג'טים באותו DLL, כמו חבילת הליבה).
    /// </summary>
    private static IEnumerable<string> ManifestFiles(string dir)
    {
        var main = Path.Combine(dir, "manifest.json");
        if (File.Exists(main)) yield return main;
        foreach (var f in Directory.GetFiles(dir, "*.gadget.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            yield return f;
    }

    /// <summary>יוצר מופע חדש של הגאדג'ט. זורק חריגה עם הסבר אם נכשל.</summary>
    public IGadget CreateInstance(PluginInfo plugin)
    {
        if (plugin.IsWeb) return new WebGadget();

        if (plugin.GadgetType is null)
        {
            var dllPath = Path.Combine(plugin.Manifest.Directory, plugin.Manifest.Entry);
            if (!File.Exists(dllPath)) throw new FileNotFoundException($"הקובץ {plugin.Manifest.Entry} לא נמצא.", dllPath);

            var full = Path.GetFullPath(dllPath);
            if (!_assemblies.TryGetValue(full, out var asm))
            {
                var alc = new PluginLoadContext(full, "plugin:" + Path.GetFileName(plugin.Manifest.Directory));
                asm = alc.LoadFromAssemblyPath(full);
                _assemblies[full] = asm;
            }
            plugin.Assembly = asm;
            plugin.GadgetType = ResolveType(plugin);
        }
        return (IGadget)(Activator.CreateInstance(plugin.GadgetType)
                         ?? throw new InvalidOperationException("יצירת המופע החזירה null."));
    }

    private static Type ResolveType(PluginInfo plugin)
    {
        var asm = plugin.Assembly!;
        if (!string.IsNullOrWhiteSpace(plugin.Manifest.ClassName))
        {
            var t = asm.GetType(plugin.Manifest.ClassName, throwOnError: false)
                    ?? throw new TypeLoadException($"המחלקה {plugin.Manifest.ClassName} לא נמצאה ב-{asm.GetName().Name}.");
            if (!typeof(IGadget).IsAssignableFrom(t)) throw new TypeLoadException($"{t.FullName} לא מממשת IGadget.");
            return t;
        }
        var candidates = asm.GetExportedTypes()
            .Where(t => typeof(IGadget).IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null)
            .ToList();
        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new TypeLoadException("לא נמצאה מחלקה ציבורית שמממשת IGadget."),
            _ => throw new TypeLoadException("נמצאו כמה מחלקות IGadget. יש לציין className ב-manifest."),
        };
    }

    /// <summary>מאתר לאיזה תוסף שייכת חריגה, לפי הספריות שבמחסנית הקריאות.</summary>
    /// כשכמה גאדג'טים חולקים DLL, מעדיפים את הגאדג'ט שהמחלקה שלו (או מחלקה מקוננת בה) במחסנית.
    public List<PluginInfo> FindByException(Exception ex)
    {
        var byAssembly = new List<PluginInfo>();
        for (var e = ex; e != null; e = e.InnerException)
        {
            var frames = new System.Diagnostics.StackTrace(e, false).GetFrames();
            foreach (var f in frames)
            {
                var type = f.GetMethod()?.DeclaringType;
                if (type is null) continue;
                for (var t = type; t != null; t = t.DeclaringType)
                {
                    var exact = _plugins.Values.FirstOrDefault(x => x.GadgetType == t);
                    if (exact != null) return [exact];
                }
                if (byAssembly.Count == 0)
                    byAssembly = _plugins.Values.Where(x => x.Assembly != null && x.Assembly == type.Assembly).ToList();
            }
        }
        return byAssembly;
    }
}

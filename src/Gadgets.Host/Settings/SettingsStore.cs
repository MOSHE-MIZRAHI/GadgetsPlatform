using System.Linq;
using System;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using Gadgets.Host.Services;

namespace Gadgets.Host.Settings;

/// <summary>
/// טעינה ושמירה של הגדרות המארח. השמירה נדחית בחצי שנייה (debounce)
/// כדי שגרירה או הזזת מחוון לא יכתבו לדיסק עשרות פעמים, ונכתבת בצורה אטומית
/// (קובץ זמני ואז החלפה) כדי שקריסה באמצע לא תשאיר קובץ פגום.
/// </summary>
public sealed class SettingsStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // עברית קריאה בקובץ
    };

    private readonly string _path;
    private readonly DispatcherTimer _saveTimer;

    public AppSettings Current { get; private set; } = new();

    public static string AppDataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GadgetsPlatform");

    public static string LocalDataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GadgetsPlatform");

    public SettingsStore()
    {
        Directory.CreateDirectory(AppDataRoot);
        _path = Path.Combine(AppDataRoot, "settings.json");
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };
    }

    public void Load()
    {
        try
        {
            if (File.Exists(_path))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), JsonOptions) ?? new();
        }
        catch (Exception ex)
        {
            // קובץ פגום: שומרים עותק לגיבוי ומתחילים מחדש, כדי לא לאבד את המידע לגמרי
            Logger.Error("קובץ ההגדרות פגום, נוצר קובץ חדש", ex);
            try { File.Copy(_path, _path + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); } catch { }
            Current = new AppSettings();
        }
    }

    /// <summary>מבקש שמירה (תתבצע בעוד חצי שנייה).</summary>
    public void RequestSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveNow()
    {
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, JsonOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.Error("שמירת ההגדרות נכשלה", ex);
        }
    }

    /// <summary>ייצוא: מעתיק את ההגדרות הכלליות ואת ההגדרות של כל הגאדג'טים לקובץ אחד.</summary>
    public void Export(string targetFile)
    {
        SaveNow();
        var bundle = new ExportBundle { App = Current };
        // כולל ההגדרות של כל גאדג'ט שבתוך בועה משולבת
        var ids = Current.Bubbles.SelectMany(b => (b.Members ?? []).Select(m => m.InstanceId).Prepend(b.InstanceId));
        foreach (var id in ids)
        {
            if (!GadgetSettingsStore.IsSafeId(id)) continue;
            var f = GadgetSettingsStore.PathFor(id);
            if (File.Exists(f)) bundle.GadgetSettings[id] = JsonDocument.Parse(File.ReadAllText(f)).RootElement.Clone();
        }
        File.WriteAllText(targetFile, JsonSerializer.Serialize(bundle, JsonOptions));
    }

    /// <summary>ייבוא: מחליף את ההגדרות הנוכחיות. המתקשר אחראי לטעון את הבועות מחדש.</summary>
    public void Import(string sourceFile)
    {
        var bundle = JsonSerializer.Deserialize<ExportBundle>(File.ReadAllText(sourceFile), JsonOptions)
                     ?? throw new InvalidDataException("הקובץ ריק.");
        if (bundle.App is null) throw new InvalidDataException("הקובץ אינו קובץ הגדרות של התוכנה.");
        foreach (var (id, json) in bundle.GadgetSettings)
        {
            if (!GadgetSettingsStore.IsSafeId(id)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(GadgetSettingsStore.PathFor(id))!);
            File.WriteAllText(GadgetSettingsStore.PathFor(id), json.GetRawText());
        }
        Current = bundle.App;
        SaveNow();
    }

    private sealed class ExportBundle
    {
        public string Format { get; set; } = "gadgets-platform-settings";
        public AppSettings? App { get; set; }
        public System.Collections.Generic.Dictionary<string, JsonElement> GadgetSettings { get; set; } = [];
    }
}

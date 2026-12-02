using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gadgets.Sdk;

/// <summary>
/// ייצוג של manifest.json. כל תוסף יושב בתיקייה משלו תחת plugins/ עם הקובץ הזה.
/// </summary>
public sealed class GadgetManifest
{
    /// <summary>גרסת ה-SDK הנוכחית. תוסף עם major שונה לא ייטען.</summary>
    public const string CurrentSdkVersion = "1.0";

    /// <summary>מזהה ייחודי, באותיות קטנות ומקפים, למשל "system-monitor".</summary>
    [JsonPropertyName("id")] public string Id { get; set; } = "";

    /// <summary>שם לתצוגה (בעברית).</summary>
    [JsonPropertyName("name")] public string Name { get; set; } = "";

    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("version")] public string Version { get; set; } = "1.0.0";
    [JsonPropertyName("author")] public string Author { get; set; } = "";

    /// <summary>תו או אמוג'י לתפריט, או נתיב יחסי לקובץ png.</summary>
    [JsonPropertyName("icon")] public string Icon { get; set; } = "";

    /// <summary>"dotnet" (קובץ DLL) או "web" (HTML/JS ב-WebView2).</summary>
    [JsonPropertyName("type")] public string Type { get; set; } = "dotnet";

    /// <summary>לסוג dotnet: שם קובץ ה-DLL. לסוג web: קובץ ה-HTML הראשי.</summary>
    [JsonPropertyName("entry")] public string Entry { get; set; } = "";

    /// <summary>לסוג dotnet: שם המחלקה המלא שמממשת IGadget. אם ריק, המארח מחפש לבד.</summary>
    [JsonPropertyName("className")] public string? ClassName { get; set; }

    [JsonPropertyName("sdkVersion")] public string SdkVersion { get; set; } = CurrentSdkVersion;

    [JsonPropertyName("defaultWidth")] public double DefaultWidth { get; set; } = 200;
    [JsonPropertyName("defaultHeight")] public double DefaultHeight { get; set; } = 200;
    [JsonPropertyName("minWidth")] public double MinWidth { get; set; } = 80;
    [JsonPropertyName("minHeight")] public double MinHeight { get; set; } = 80;
    [JsonPropertyName("maxWidth")] public double MaxWidth { get; set; } = 800;
    [JsonPropertyName("maxHeight")] public double MaxHeight { get; set; } = 800;

    /// <summary>האם מותר לפתוח כמה בועות מאותו גאדג'ט.</summary>
    [JsonPropertyName("allowMultiple")] public bool AllowMultiple { get; set; }

    /// <summary>שקיפות במנוחה לבועה חדשה (0.2 עד 1). null = ברירת המחדל של המארח (0.6).</summary>
    [JsonPropertyName("defaultOpacity")] public double? DefaultOpacity { get; set; }

    /// <summary>ההרשאות שהתוסף מבקש. ראו <see cref="GadgetPermissions"/>.</summary>
    [JsonPropertyName("permissions")] public List<string> Permissions { get; set; } = [];

    /// <summary>קטגוריה לתפריט המגש (למשל "מערכת", "ניטור").</summary>
    [JsonPropertyName("category")] public string Category { get; set; } = "";

    /// <summary>
    /// מתגים שהמארח מוסיף ללוח ההגדרות של הבועה. שימושי במיוחד לתוספי HTML,
    /// שמקבלים את השינוי דרך gadget.onOptionChanged. תוסף DLL יכול גם לממש IHasGadgetOptions.
    /// </summary>
    [JsonPropertyName("options")] public List<ManifestOption> Options { get; set; } = [];

    /// <summary>הקובץ שממנו נטען ה-manifest (ממולא על ידי המארח).</summary>
    [JsonIgnore] public string ManifestPath { get; set; } = "";

    /// <summary>התיקייה שממנה נטען ה-manifest (ממולא על ידי המארח, לא נקרא מהקובץ).</summary>
    [JsonIgnore] public string Directory { get; set; } = "";

    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>קורא ומאמת manifest מקובץ. זורק <see cref="InvalidDataException"/> עם הסבר בעברית.</summary>
    public static GadgetManifest Load(string path)
    {
        var json = File.ReadAllText(path);
        var m = JsonSerializer.Deserialize<GadgetManifest>(json, s_options)
                ?? throw new InvalidDataException("קובץ ה-manifest ריק.");
        m.ManifestPath = System.IO.Path.GetFullPath(path);
        m.Directory = System.IO.Path.GetDirectoryName(m.ManifestPath) ?? "";
        m.Validate();
        return m;
    }

    /// <summary>בודק שדות חובה ותאימות גרסה.</summary>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id)) throw new InvalidDataException("חסר שדה id.");
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidDataException($"חסר שדה name בתוסף '{Id}'.");
        if (string.IsNullOrWhiteSpace(Entry)) throw new InvalidDataException($"חסר שדה entry בתוסף '{Id}'.");
        if (Type is not ("dotnet" or "web"))
            throw new InvalidDataException($"סוג תוסף לא מוכר '{Type}' (מותר: dotnet או web).");
        if (Entry.Contains("..") || System.IO.Path.IsPathRooted(Entry))
            throw new InvalidDataException("השדה entry חייב להיות נתיב יחסי בתוך תיקיית התוסף.");

        var major = SdkVersion.Split('.')[0];
        var hostMajor = CurrentSdkVersion.Split('.')[0];
        if (major != hostMajor)
            throw new InvalidDataException(
                $"התוסף '{Id}' נבנה ל-SDK בגרסה {SdkVersion}, והמארח תומך ב-{CurrentSdkVersion}.");

        var unknown = Permissions.Where(p => !GadgetPermissions.All.Contains(p)).ToList();
        if (unknown.Count > 0)
            throw new InvalidDataException($"הרשאות לא מוכרות בתוסף '{Id}': {string.Join(", ", unknown)}");

        DefaultWidth = Math.Clamp(DefaultWidth, MinWidth, MaxWidth);
        DefaultHeight = Math.Clamp(DefaultHeight, MinHeight, MaxHeight);
    }
}

/// <summary>מתג שמוגדר ב-manifest.json תחת "options".</summary>
public sealed class ManifestOption
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("default")] public bool Default { get; set; }
}

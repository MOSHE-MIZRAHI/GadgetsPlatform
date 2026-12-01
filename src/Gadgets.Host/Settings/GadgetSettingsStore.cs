using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using Gadgets.Host.Services;
using Gadgets.Sdk;

namespace Gadgets.Host.Settings;

/// <summary>
/// מימוש IGadgetSettings: קובץ JSON נפרד לכל בועה ב-%AppData%\GadgetsPlatform\gadgets\{InstanceId}.json.
/// </summary>
internal sealed class GadgetSettingsStore : IGadgetSettings
{
    private readonly string _path;
    private readonly JsonObject _data;
    private readonly DispatcherTimer _saveTimer;

    public static string PathFor(string instanceId) =>
        Path.Combine(SettingsStore.AppDataRoot, "gadgets", instanceId + ".json");

    /// <summary>מגן מפני מזהה שמנסה לצאת מהתיקייה (למשל בקובץ ייבוא זדוני).</summary>
    public static bool IsSafeId(string id) =>
        id.Length is > 0 and < 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    public GadgetSettingsStore(string instanceId)
    {
        _path = PathFor(instanceId);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _data = TryLoad(_path);
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Flush(); };
    }

    private static JsonObject TryLoad(string path)
    {
        try
        {
            if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject o) return o;
        }
        catch (Exception ex) { Logger.Warn($"הגדרות גאדג'ט פגומות ({path}): {ex.Message}"); }
        return new JsonObject();
    }

    public T Get<T>(string key, T defaultValue)
    {
        try
        {
            var node = _data[key];
            if (node is null) return defaultValue;
            var v = node.Deserialize<T>(SettingsStore.JsonOptions);
            return v is null ? defaultValue : v;
        }
        catch { return defaultValue; }
    }

    public void Set<T>(string key, T value)
    {
        _data[key] = JsonSerializer.SerializeToNode(value, SettingsStore.JsonOptions);
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public bool Remove(string key)
    {
        var r = _data.Remove(key);
        if (r) { _saveTimer.Stop(); _saveTimer.Start(); }
        return r;
    }

    public void Flush()
    {
        _saveTimer.Stop();
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, _data.ToJsonString(SettingsStore.JsonOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex) { Logger.Error("שמירת הגדרות גאדג'ט נכשלה", ex); }
    }

    /// <summary>מוחק את קובץ ההגדרות (כשהמשתמש מסיר את הבועה).</summary>
    public void DeleteFile()
    {
        _saveTimer.Stop();
        try { if (File.Exists(_path)) File.Delete(_path); } catch { }
    }

    /// <summary>מפתחות קיימים (לשימוש גשר ה-HTML).</summary>
    public IEnumerable<string> Keys => _data.Select(p => p.Key);

    /// <summary>גישה לערך גולמי (לגשר ה-HTML).</summary>
    public JsonNode? GetRaw(string key) => _data[key]?.DeepClone();
    public void SetRaw(string key, JsonNode? value)
    {
        _data[key] = value;
        _saveTimer.Stop();
        _saveTimer.Start();
    }
}

using System;
using System.Collections.Generic;
using Gadgets.Host.Interop;
using Gadgets.Host.Localization;
using Gadgets.Host.Settings;

namespace Gadgets.Host.Services;

/// <summary>
/// ניהול קיצורי המקלדת הגלובליים: רישום לפי ההגדרות, שינוי מלוח הבקרה,
/// והשהיה זמנית בזמן שהמשתמש מקליט צירוף חדש.
/// </summary>
internal sealed class HotkeyService
{
    public const int ToggleId = 0x4744; // "GD"
    public const int PanelId = 0x4745;

    public static HotkeyService? Current { get; private set; }

    private readonly MessageWindow _window;
    private readonly SettingsStore _store;
    private readonly Dictionary<int, Action> _actions;

    /// <summary>נקרא אחרי כל שינוי בקיצורים (כדי לעדכן טקסטים בממשק).</summary>
    public event Action? Changed;

    public HotkeyService(MessageWindow window, SettingsStore store, Action toggleAll, Action openPanel)
    {
        _window = window;
        _store = store;
        _actions = new() { [ToggleId] = toggleAll, [PanelId] = openPanel };
        _window.HotkeyPressed += id => { if (_actions.TryGetValue(id, out var a)) a(); };
        Current = this;
    }

    public string Get(int id) => id == ToggleId ? _store.Current.HotkeyToggle : _store.Current.HotkeyPanel;

    private void SetStored(int id, string value)
    {
        if (id == ToggleId) _store.Current.HotkeyToggle = value;
        else _store.Current.HotkeyPanel = value;
    }

    /// <summary>רושם את כל הקיצורים מההגדרות. מחזיר את הקיצורים שלא נרשמו.</summary>
    public List<string> RegisterAll()
    {
        var failed = new List<string>();
        foreach (var id in _actions.Keys)
        {
            var text = Get(id);
            if (!_window.Register(id, HotkeyGesture.Parse(text)))
            {
                failed.Add(text);
                Logger.Warn(Loc.Format("Tray_HotkeyFailed", text));
            }
        }
        return failed;
    }

    /// <summary>מבטל זמנית את כל הקיצורים (בזמן הקלטת צירוף חדש).</summary>
    public void Suspend()
    {
        foreach (var id in _actions.Keys) _window.Unregister(id);
    }

    public void Resume() => RegisterAll();

    /// <summary>
    /// מנסה לקבוע קיצור חדש. אם הצירוף תפוס (על ידי תוכנה אחרת או הקיצור השני) מחזיר false,
    /// והקיצור הקודם נשאר בתוקף.
    /// </summary>
    public bool TrySet(int id, HotkeyGesture gesture)
    {
        var text = gesture.ToString();
        foreach (var other in _actions.Keys)
            if (other != id && !gesture.IsEmpty && string.Equals(Get(other), text, StringComparison.OrdinalIgnoreCase))
                return false;

        if (!_window.Register(id, gesture))
        {
            _window.Register(id, HotkeyGesture.Parse(Get(id))); // מחזירים את הקודם
            return false;
        }
        SetStored(id, text);
        _store.RequestSave();
        Changed?.Invoke();
        return true;
    }
}

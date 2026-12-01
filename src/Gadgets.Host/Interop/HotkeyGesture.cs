using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace Gadgets.Host.Interop;

/// <summary>
/// צירוף מקשים גלובלי (מקשי בקרה + מקש אחד), בפורמט טקסט כמו "Ctrl+Alt+G".
/// משמש לשמירה בהגדרות, להצגה למשתמש ולרישום ב-RegisterHotKey.
/// </summary>
internal readonly record struct HotkeyGesture(ModifierKeys Modifiers, Key Key)
{
    public const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004, MOD_WIN = 0x0008, MOD_NOREPEAT = 0x4000;

    public bool IsEmpty => Key == Key.None;

    /// <summary>דגלי המקשים עבור RegisterHotKey.</summary>
    public uint NativeModifiers =>
        (Modifiers.HasFlag(ModifierKeys.Control) ? MOD_CONTROL : 0) |
        (Modifiers.HasFlag(ModifierKeys.Alt) ? MOD_ALT : 0) |
        (Modifiers.HasFlag(ModifierKeys.Shift) ? MOD_SHIFT : 0) |
        (Modifiers.HasFlag(ModifierKeys.Windows) ? MOD_WIN : 0) |
        MOD_NOREPEAT;

    public uint VirtualKey => (uint)KeyInterop.VirtualKeyFromKey(Key);

    /// <summary>
    /// צירוף תקין לקיצור גלובלי: לפחות מקש בקרה אחד (חוץ ממקשי F), ומקש שאינו מקש בקרה בעצמו.
    /// </summary>
    public bool IsValid =>
        !IsEmpty && !IsModifierKey(Key) &&
        (Modifiers != ModifierKeys.None || (Key >= Key.F1 && Key <= Key.F24));

    public static bool IsModifierKey(Key k) => k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.None;

    public override string ToString()
    {
        if (IsEmpty) return "";
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(KeyName(Key));
        return string.Join("+", parts);
    }

    private static string KeyName(Key k) => k switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num" + (k - Key.NumPad0),
        _ => k.ToString(),
    };

    public static HotkeyGesture Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return default;
        var mods = ModifierKeys.None;
        var key = Key.None;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= ModifierKeys.Control; break;
                case "alt": mods |= ModifierKeys.Alt; break;
                case "shift": mods |= ModifierKeys.Shift; break;
                case "win": case "windows": mods |= ModifierKeys.Windows; break;
                default:
                    if (raw.Length == 1 && char.IsDigit(raw[0])) key = Key.D0 + (raw[0] - '0');
                    else if (raw.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && raw.Length == 4 && char.IsDigit(raw[3]))
                        key = Key.NumPad0 + (raw[3] - '0');
                    else if (Enum.TryParse<Key>(raw, true, out var k)) key = k;
                    else return default;
                    break;
            }
        }
        return new HotkeyGesture(mods, key);
    }
}

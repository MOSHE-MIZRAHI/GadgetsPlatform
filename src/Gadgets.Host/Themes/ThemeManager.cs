using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Gadgets.Host.Themes;

/// <summary>ערכת נושא: הצבעים של כל הבועות (ושל לוח הבקרה).</summary>
public sealed record Theme(
    string Id,
    string Name,
    bool IsDark,
    Color FillTop,
    Color FillBottom,
    Color Accent,
    Color Text,
    Color Subtle,
    Color Control,
    Color ControlHover,
    Color Panel,
    Color BorderIdle,
    Color Sheen,
    Color Track,
    Color WindowBackground,
    Color CardFill);

/// <summary>
/// מנהל ערכות הנושא. ההחלה מחליפה מברשות במשאבי האפליקציה, וכל מה שמשתמש בהן
/// דרך DynamicResource (הבועות, לוח הבקרה, והגאדג'טים דרך ThemeKeys) מתעדכן מיד.
/// </summary>
public static class ThemeManager
{
    private static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    public static IReadOnlyList<Theme> All { get; } =
    [
        new("dark", "גרפיט", true,
            C(0xC8343A48), C(0xD8121620), C(0xFF6EC6FF), C(0xF2FFFFFF), C(0xB3FFFFFF),
            C(0x26FFFFFF), C(0x40FFFFFF), C(0xF21A1E27), C(0x40FFFFFF), C(0x26FFFFFF), C(0x30FFFFFF),
            C(0xFF15181F), C(0xFF1F242E)),
        new("light", "ערפל בהיר", false,
            C(0xE6F7F8FB), C(0xEEE3E7EE), C(0xFF0A6CDB), C(0xFF1B1F27), C(0xA61B1F27),
            C(0x14000000), C(0x24000000), C(0xF7F4F6FA), C(0x30000000), C(0x80FFFFFF), C(0x22000000),
            C(0xFFF3F4F7), C(0xFFFFFFFF)),
        new("ocean", "אוקיינוס", true,
            C(0xC8124A6E), C(0xD8082036), C(0xFF4FD1C5), C(0xF2FFFFFF), C(0xB8E6FBFF),
            C(0x26FFFFFF), C(0x40FFFFFF), C(0xF20B2233), C(0x4580E8FF), C(0x2AFFFFFF), C(0x30FFFFFF),
            C(0xFF0A1C2A), C(0xFF10293B)),
        new("sunset", "שקיעה", true,
            C(0xC86A2C4E), C(0xD83A1426), C(0xFFFF9F6E), C(0xF2FFFFFF), C(0xB8FFE9E0),
            C(0x26FFFFFF), C(0x40FFFFFF), C(0xF22E1220), C(0x45FFB48A), C(0x2AFFFFFF), C(0x30FFFFFF),
            C(0xFF24101A), C(0xFF341826)),
        new("forest", "יער", true,
            C(0xC82A5A40), C(0xD8102A1C), C(0xFF7EE787), C(0xF2FFFFFF), C(0xB8E8FFEE),
            C(0x26FFFFFF), C(0x40FFFFFF), C(0xF2112418), C(0x4090F0A0), C(0x26FFFFFF), C(0x30FFFFFF),
            C(0xFF0E1E14), C(0xFF16301F)),
        new("neon", "ניאון סגול", true,
            C(0xC8341C66), C(0xD8120830), C(0xFFC77DFF), C(0xF2FFFFFF), C(0xB8F0E0FF),
            C(0x26FFFFFF), C(0x40FFFFFF), C(0xF2160B2E), C(0x70C77DFF), C(0x2AFFFFFF), C(0x30FFFFFF),
            C(0xFF120A24), C(0xFF1D1238)),
        new("mono", "שחור מינימלי", true,
            C(0xEB050505), C(0xF0000000), C(0xFFE6E6E6), C(0xF2FFFFFF), C(0xA0FFFFFF),
            C(0x1EFFFFFF), C(0x33FFFFFF), C(0xF5000000), C(0x24FFFFFF), C(0x10FFFFFF), C(0x28FFFFFF),
            C(0xFF0A0A0A), C(0xFF161616)),
    ];

    public static Theme Current { get; private set; } = All[0];

    /// <summary>נורה אחרי החלפת ערכת נושא (למשל כדי לעדכן תוספי HTML).</summary>
    public static event Action<Theme>? Changed;

    public static Theme Find(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    /// <summary>להשתמש בצבע ההדגשה של Windows במקום הצבע של ערכת הנושא.</summary>
    public static bool UseSystemAccent { get; set; }

    private static Windows.UI.ViewManagement.UISettings? s_ui;

    /// <summary>צבע ההדגשה הנוכחי של Windows, או null אם לא זמין.</summary>
    private static Color? SystemAccent()
    {
        try
        {
            if (s_ui is null)
            {
                s_ui = new Windows.UI.ViewManagement.UISettings();
                // המשתמש שינה את צבע ההדגשה ב-Windows: מחילים מחדש (האירוע מגיע מחוט רקע)
                s_ui.ColorValuesChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() => { if (UseSystemAccent) Apply(Current.Id); });
            }
            var c = s_ui.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
            return Color.FromRgb(c.R, c.G, c.B);
        }
        catch { return null; }
    }

    public static void Apply(string? id)
    {
        var t = Find(id);
        if (UseSystemAccent && SystemAccent() is Color accent) t = t with { Accent = accent };
        Current = t;
        var res = Application.Current.Resources;

        res["GlassFill"] = Frozen(new LinearGradientBrush(
            [new GradientStop(t.FillTop, 0), new GradientStop(Blend(t.FillTop, t.FillBottom), 0.55), new GradientStop(t.FillBottom, 1)],
            new Point(0, 0), new Point(0, 1)));
        res["GlassBorderIdle"] = Frozen(new LinearGradientBrush(
            [new GradientStop(t.BorderIdle, 0), new GradientStop(WithAlpha(t.BorderIdle, (byte)(t.BorderIdle.A / 3)), 0.5), new GradientStop(WithAlpha(t.BorderIdle, (byte)(t.BorderIdle.A * 2 / 3)), 1)],
            new Point(0, 0), new Point(1, 1)));
        res["GlassBorderGlow"] = Frozen(new LinearGradientBrush(
            [new GradientStop(t.IsDark ? C(0xD0FFFFFF) : WithAlpha(t.Accent, 0xC0), 0), new GradientStop(WithAlpha(t.Accent, 0x90), 0.5), new GradientStop(t.IsDark ? C(0xA0FFFFFF) : WithAlpha(t.Accent, 0x90), 1)],
            new Point(0, 0), new Point(1, 1)));
        res["GlassSheen"] = Frozen(new LinearGradientBrush(
            [new GradientStop(t.Sheen, 0), new GradientStop(WithAlpha(t.Sheen, 0), 0.45)],
            new Point(0, 0), new Point(0, 1)));

        res["AccentColor"] = t.Accent;
        res["AccentBrush"] = Solid(t.Accent);
        res["AccentSoftBrush"] = Solid(WithAlpha(t.Accent, 0x80));
        res["TextBrush"] = Solid(t.Text);
        res["SubtleTextBrush"] = Solid(t.Subtle);
        res["ControlFill"] = Solid(t.Control);
        res["ControlFillHover"] = Solid(t.ControlHover);
        res["PanelFill"] = Solid(t.Panel);
        res["TrackBrush"] = Solid(t.Track);
        res["WindowBackground"] = Solid(t.WindowBackground);
        res["CardFill"] = Solid(t.CardFill);

        Changed?.Invoke(t);
    }

    private static SolidColorBrush Solid(Color c) => Frozen(new SolidColorBrush(c));
    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    private static Color Blend(Color a, Color b) =>
        Color.FromArgb((byte)((a.A + b.A) / 2), (byte)((a.R + b.R) / 2), (byte)((a.G + b.G) / 2), (byte)((a.B + b.B) / 2));

    /// <summary>צבע בפורמט CSS (לתוספי HTML).</summary>
    public static string Css(Color c) => $"rgba({c.R},{c.G},{c.B},{c.A / 255.0:0.###})";
}

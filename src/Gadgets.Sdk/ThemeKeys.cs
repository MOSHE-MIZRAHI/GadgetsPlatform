namespace Gadgets.Sdk;

/// <summary>
/// מפתחות המשאבים של ערכת הנושא. כדי שגאדג'ט יתעדכן כשהמשתמש מחליף ערכת נושא,
/// משייכים צבעים דרך SetResourceReference ולא כצבע קבוע, למשל:
/// <code>text.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Text);</code>
/// </summary>
public static class ThemeKeys
{
    /// <summary>טקסט ראשי.</summary>
    public const string Text = "TextBrush";
    /// <summary>טקסט משני (חלש יותר).</summary>
    public const string SubtleText = "SubtleTextBrush";
    /// <summary>צבע ההדגשה של ערכת הנושא.</summary>
    public const string Accent = "AccentBrush";
    /// <summary>רקע של כפתורים ופקדים.</summary>
    public const string ControlFill = "ControlFill";
    /// <summary>מסלול של מחוונים, טבעות ופסים.</summary>
    public const string Track = "TrackBrush";
    /// <summary>צבע אזהרה/סכנה.</summary>
    public const string Danger = "DangerBrush";
}

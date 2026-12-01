namespace Gadgets.Sdk;

/// <summary>
/// שמות ההרשאות שתוסף מצהיר עליהן ב-manifest.json תחת "permissions".
/// המארח מציג אותן למשתמש וחוסם גישה לשירותים שלא הוצהרו.
/// </summary>
public static class GadgetPermissions
{
    /// <summary>קריאת נתוני ביצועים: מעבד, זיכרון, דיסק, טמפרטורות.</summary>
    public const string SystemPerformance = "system.performance";

    /// <summary>קריאה וכתיבה של לוח העריכה (Clipboard).</summary>
    public const string Clipboard = "clipboard";

    /// <summary>גישה לרשת (פינג, בקשות HTTP).</summary>
    public const string Network = "network";

    /// <summary>שליטה במדיה (GSMTC ומקשי מדיה).</summary>
    public const string Media = "media";

    /// <summary>פעולות חשמל והפעלה: כיבוי, הפעלה מחדש, נעילה, תוכניות צריכת חשמל.</summary>
    public const string Power = "power";

    /// <summary>שליטה בהתקני שמע ועוצמת קול.</summary>
    public const string Audio = "audio";

    /// <summary>שליטה בבהירות מסכים.</summary>
    public const string Display = "display";

    /// <summary>זיהוי שימוש במיקרופון ובמצלמה וחסימתם.</summary>
    public const string Privacy = "privacy";

    /// <summary>גישה לקבצים מחוץ לתיקיית הנתונים של התוסף.</summary>
    public const string FileSystem = "filesystem";

    /// <summary>כל ההרשאות המוכרות למארח בגרסה זו.</summary>
    public static readonly IReadOnlyList<string> All =
        [SystemPerformance, Clipboard, Network, Media, Power, Audio, Display, Privacy, FileSystem];
}

/// <summary>
/// מסמן ממשק שירות במארח בהרשאה שנדרשת כדי לקבל אותו דרך GetService.
/// </summary>
[AttributeUsage(AttributeTargets.Interface, AllowMultiple = false)]
public sealed class RequiresPermissionAttribute(string permission) : Attribute
{
    public string Permission { get; } = permission;
}

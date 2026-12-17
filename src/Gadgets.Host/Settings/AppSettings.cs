using System.Collections.Generic;
using System.Text.Json.Serialization;
using Gadgets.Host.Interop;

namespace Gadgets.Host.Settings;

/// <summary>שכבת התצוגה של בועה.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BubbleLayer>))]
public enum BubbleLayer
{
    /// <summary>תמיד מעל כל החלונות.</summary>
    TopMost,
    /// <summary>רק על שולחן העבודה, כמו גאדג'טים של Windows 7.</summary>
    Desktop,
}

/// <summary>מצב שמור של בועה אחת.</summary>
public sealed class BubbleState
{
    /// <summary>מזהה ייחודי של הבועה (Guid קצר).</summary>
    public string InstanceId { get; set; } = "";

    /// <summary>מזהה התוסף (id מתוך manifest.json).</summary>
    public string GadgetId { get; set; } = "";

    /// <summary>מיקום הפינה השמאלית-עליונה בפיקסלים פיזיים של שולחן העבודה הווירטואלי. null = עדיין לא מוקם.</summary>
    public int? X { get; set; }
    public int? Y { get; set; }

    /// <summary>גודל ביחידות WPF (לא תלוי DPI). null = ברירת המחדל מה-manifest.</summary>
    public double? Width { get; set; }
    public double? Height { get; set; }

    /// <summary>קנה מידה של הבועה (שינוי גודל אחיד), 0.6 עד 2.5.</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>שקיפות במנוחה, 0.2 עד 1.0.</summary>
    public double IdleOpacity { get; set; } = 0.6;

    public BubbleLayer Layer { get; set; } = BubbleLayer.TopMost;

    public bool Locked { get; set; }

    // ---------- עגינה וחוקי הקשר ----------

    /// <summary>עגינה לקצה המסך: "left", "right", או null (לא עגונה). בועה עגונה מוסתרת כלשונית דקה ונשלפת בריחוף או במגע.</summary>
    public string? Dock { get; set; }

    /// <summary>מתי להציג את הבועה: null = תמיד, "fullscreen" = רק כשאפליקציה במסך מלא, "media" = רק כשמתנגנת מדיה.</summary>
    public string? ShowRule { get; set; }

    /// <summary>כשהסוללה יורדת מתחת ל-20% (ולא בטעינה), הבועה עוברת ל"תמיד עליון".</summary>
    public bool TopOnLowBattery { get; set; }

    // ---------- בועה משולבת ----------

    /// <summary>הגאדג'טים שבבועה משולבת (2 עד 3). null = בועה רגילה של גאדג'ט אחד.</summary>
    public List<GroupMember>? Members { get; set; }

    /// <summary>צורת התצוגה של בועה משולבת: row, column, tabs, main.</summary>
    public string? GroupLayout { get; set; }

    /// <summary>הלשונית הפעילה (בצורת "לשוניות").</summary>
    public int ActiveIndex { get; set; }

    [JsonIgnore]
    public bool IsGroup => Members is { Count: > 0 };
}

/// <summary>גאדג'ט אחד בתוך בועה משולבת. לכל אחד קובץ הגדרות משלו לפי InstanceId.</summary>
public sealed class GroupMember
{
    public string GadgetId { get; set; } = "";
    public string InstanceId { get; set; } = "";

    /// <summary>גודל בסיס שהגאדג'ט ביקש (RequestSize). null = ברירת המחדל מה-manifest.</summary>
    public double? Width { get; set; }
    public double? Height { get; set; }
}

/// <summary>פרופיל (סביבת עבודה): עותק של רשימת הבועות. ההגדרות של כל גאדג'ט נשמרות לפי InstanceId ולכן נשמרות גם הן.</summary>
public sealed class WorkspaceProfile
{
    public string Name { get; set; } = "";
    public List<BubbleState> Bubbles { get; set; } = [];
}

/// <summary>מזהי צורות התצוגה של בועה משולבת.</summary>
public static class GroupLayouts
{
    public const string Row = "row", Column = "column", Grid = "grid", Tabs = "tabs", Main = "main";
    public static readonly string[] All = [Row, Column, Grid, Tabs, Main];
    /// <summary>מספר הגאדג'טים המרבי בבועה משולבת.</summary>
    public const int MaxMembers = 12;
    /// <summary>מעל המספר הזה, "זה לצד זה" ו"אחד מעל השני" נעשים ארוכים מדי, ולכן בועה חדשה נפתחת כרשת.</summary>
    public const int MaxInLine = 4;
    public const string GroupGadgetId = "group";
}

/// <summary>כל ההגדרות של המארח. נשמרות ב-%AppData%\GadgetsPlatform\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>גרסת מבנה הקובץ, לצורך הגירות עתידיות.</summary>
    public int SchemaVersion { get; set; } = 1;

    public List<BubbleState> Bubbles { get; set; } = [];

    public bool HideOnFullscreen { get; set; } = true;

    public bool SnapToEdges { get; set; } = true;

    /// <summary>מרחק ההצמדה בפיקסלים פיזיים.</summary>
    public int SnapDistance { get; set; } = 14;

    [JsonConverter(typeof(JsonStringEnumConverter<DesktopStrategy>))]
    public DesktopStrategy DesktopStrategy { get; set; } = DesktopStrategy.DesktopOwner;

    /// <summary>שניות עד שבועה חוזרת למנוחה אחרי מגע (במסך מגע אין "יציאת עכבר").</summary>
    public double TouchIdleSeconds { get; set; } = 4;

    /// <summary>מזהה ערכת הנושא של כל הבועות. ראו ThemeManager.</summary>
    public string Theme { get; set; } = "dark";

    /// <summary>קיצור מקלדת גלובלי להצגה/הסתרה של כל הבועות. ריק = ללא קיצור.</summary>
    public string HotkeyToggle { get; set; } = "Ctrl+Alt+G";

    /// <summary>קיצור מקלדת גלובלי לפתיחת לוח הבקרה. ריק = ללא קיצור.</summary>
    public string HotkeyPanel { get; set; } = "";

    /// <summary>ציור בתוכנה במקום בכרטיס המסך: חוסך זיכרון (בועות קטנות לא צריכות האצה).</summary>
    public bool LowMemoryRendering { get; set; } = true;

    /// <summary>השכבה של בועה חדשה: תמיד עליון או שולחן עבודה בלבד.</summary>
    public BubbleLayer DefaultLayer { get; set; } = BubbleLayer.TopMost;

    /// <summary>האם המשתמש כבר ראה (או דילג על) הסיור המהיר.</summary>
    public bool TourDone { get; set; }

    /// <summary>האם זו ההפעלה הראשונה (כדי לפתוח גאדג'ט דוגמה).</summary>
    public bool FirstRunDone { get; set; }

    /// <summary>בדיקת עדכונים אוטומטית בהפעלה (פעם ב-12 שעות לכל היותר).</summary>
    public bool AutoCheckUpdates { get; set; } = true;

    /// <summary>מאגר GitHub הציבורי של העדכונים (owner/name). ריק = ברירת המחדל.</summary>
    public string? UpdateRepo { get; set; }

    /// <summary>גרסה שהמשתמש בחר לדלג עליה (לא נשאל עליה שוב בבדיקה האוטומטית).</summary>
    public string? SkippedUpdate { get; set; }

    public System.DateTime? LastUpdateCheck { get; set; }

    /// <summary>נתיב ה-EXE שהאייקון שלו כבר הוצג בשורת המשימות (Windows 11). כך מקדמים פעם אחת לכל גרסה, ולא דורסים בחירה של המשתמש.</summary>
    public string? TrayPromotedFor { get; set; }

    /// <summary>כש"נא לא להפריע" (Focus Assist) של Windows פעיל, בועות "תמיד עליון" יורדות זמנית לשולחן העבודה.</summary>
    public bool FocusAssistDemote { get; set; } = true;

    /// <summary>צבע ההדגשה של הבועות לפי צבע ההדגשה של Windows, במקום הצבע של ערכת הנושא.</summary>
    public bool UseWindowsAccent { get; set; }

    /// <summary>פרופילים שמורים: סידור שלם של בועות (גאדג'טים, מיקומים, בועות משולבות).</summary>
    public List<WorkspaceProfile> Profiles { get; set; } = [];
}

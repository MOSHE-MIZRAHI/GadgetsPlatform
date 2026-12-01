using System.Windows.Threading;

namespace Gadgets.Sdk;

/// <summary>
/// ממשק המארח (Host API) שמועבר לכל גאדג'ט.
/// דרכו הגאדג'ט ניגש להגדרות שלו, לתיקיית נתונים, ליומן ולשירותי מערכת מורשים.
/// </summary>
public interface IGadgetContext
{
    /// <summary>פרטי הקובץ manifest.json של התוסף.</summary>
    GadgetManifest Manifest { get; }

    /// <summary>מזהה ייחודי של הבועה הזו (יציב בין הפעלות).</summary>
    string InstanceId { get; }

    /// <summary>הגדרות מתמידות של המופע הזה בלבד. נשמרות אוטומטית לדיסק.</summary>
    IGadgetSettings Settings { get; }

    /// <summary>תיקייה פרטית שבה הגאדג'ט רשאי לשמור קבצים (נוצרת לפי דרישה).</summary>
    string DataDirectory { get; }

    /// <summary>תיקיית התוסף עצמו (שם נמצאים manifest.json והקבצים הנלווים).</summary>
    string PluginDirectory { get; }

    /// <summary>יומן אבחון. נכתב לקובץ היומן של המארח עם שם התוסף.</summary>
    IGadgetLogger Log { get; }

    /// <summary>ה-Dispatcher של חוט הממשק, לעדכון התצוגה מחוטי רקע.</summary>
    Dispatcher Dispatcher { get; }

    /// <summary>האם הבועה כרגע ער (ריחוף/מגע).</summary>
    bool IsActive { get; }

    /// <summary>האם המשתמש הסתיר את כל הבועות (כדאי להאט דגימות כבדות).</summary>
    bool IsHostHidden { get; }

    /// <summary>האם ההרשאה הוצהרה ב-manifest. ראו <see cref="GadgetPermissions"/>.</summary>
    bool HasPermission(string permission);

    /// <summary>
    /// מחזיר שירות מערכת של המארח, למשל <see cref="Services.ISystemInfoService"/>.
    /// אם ההרשאה הנדרשת לשירות לא הוצהרה ב-manifest נזרקת <see cref="UnauthorizedAccessException"/>.
    /// אם השירות אינו קיים בגרסת המארח הזו מוחזר null.
    /// </summary>
    T? GetService<T>() where T : class;

    /// <summary>מבקש מהמארח לשנות את גודל הבועה (ביחידות WPF). המארח עשוי להגביל לטווח שב-manifest.</summary>
    void RequestSize(double width, double height);
}

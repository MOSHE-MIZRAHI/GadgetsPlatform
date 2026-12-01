namespace Gadgets.Sdk;

/// <summary>
/// מאגר מפתח-ערך מתמיד לכל מופע גאדג'ט. הערכים נשמרים כ-JSON.
/// השמירה לדיסק מתבצעת אוטומטית (עם השהיה קצרה) ואין צורך לקרוא ל-Save.
/// </summary>
public interface IGadgetSettings
{
    /// <summary>קורא ערך. אם המפתח חסר או שהסוג לא תואם מוחזר defaultValue.</summary>
    T Get<T>(string key, T defaultValue);

    /// <summary>כותב ערך (כל אובייקט שניתן לסריאליזציה ל-JSON).</summary>
    void Set<T>(string key, T value);

    /// <summary>מוחק מפתח.</summary>
    bool Remove(string key);

    /// <summary>שומר מיד לדיסק (בדרך כלל לא נחוץ).</summary>
    void Flush();
}

/// <summary>יומן פשוט לתוספים.</summary>
public interface IGadgetLogger
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? exception = null);
}

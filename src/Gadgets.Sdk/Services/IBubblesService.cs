namespace Gadgets.Sdk.Services;

/// <summary>
/// שליטה בבועות האחרות מתוך גאדג'ט (למשל מצב מצגת או מצב ריכוז).
/// </summary>
public interface IBubblesService
{
    /// <summary>מסתיר את כל הבועות חוץ מהבועה שביקשה (keepInstanceId), או מחזיר את כולן (null).</summary>
    void HideOthers(string? keepInstanceId);

    /// <summary>האם בועות מוסתרות כרגע בבקשת גאדג'ט.</summary>
    bool OthersHidden { get; }
}

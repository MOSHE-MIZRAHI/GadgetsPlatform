namespace Gadgets.Sdk.Services;

/// <summary>
/// שירות מידע מערכת משותף. המארח דוגם פעם אחת לכל הגאדג'טים
/// (כך שעשר בועות CPU לא יוצרות עשר דגימות).
/// </summary>
[RequiresPermission(GadgetPermissions.SystemPerformance)]
public interface ISystemInfoService
{
    /// <summary>עומס מעבד כולל באחוזים (0–100), לפי הדגימה האחרונה.</summary>
    double CpuUsagePercent { get; }

    /// <summary>מצב הזיכרון לפי הדגימה האחרונה.</summary>
    MemoryStatus Memory { get; }

    /// <summary>
    /// מהירות העבודה הנוכחית של המעבד בגיגה-הרץ (כמו במנהל המשימות), או null אם לא זמין
    /// או שאף גאדג'ט לא ביקש אותה. נדגמת רק בזמן שיש לפחות בקשה אחת פעילה.
    /// </summary>
    double? CpuSpeedGhz { get; }

    /// <summary>
    /// מבקש (true) או מבטל בקשה (false) לדגימת מהירות המעבד. המארח סופר בקשות,
    /// כך שכל גאדג'ט צריך לבטל את הבקשה שלו ב-Dispose.
    /// </summary>
    void TrackCpuSpeed(bool enabled);

    /// <summary>נורה על חוט הממשק אחרי כל דגימה (בערך פעם בשנייה).</summary>
    event EventHandler? Updated;
}

/// <summary>מצב זיכרון פיזי בבתים.</summary>
public readonly record struct MemoryStatus(ulong TotalBytes, ulong AvailableBytes)
{
    public ulong UsedBytes => TotalBytes > AvailableBytes ? TotalBytes - AvailableBytes : 0;
    public double UsedPercent => TotalBytes == 0 ? 0 : UsedBytes * 100.0 / TotalBytes;
    public double TotalGb => TotalBytes / 1024.0 / 1024.0 / 1024.0;
    public double UsedGb => UsedBytes / 1024.0 / 1024.0 / 1024.0;
}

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

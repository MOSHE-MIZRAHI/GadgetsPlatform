using System.Globalization;

namespace Gadgets.Plugins.Core.Common;

/// <summary>עיצוב מספרים לתצוגה (מהירויות, גדלים).</summary>
internal static class Format
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>קצב העברה, למשל "1.2 MB/s".</summary>
    public static string Rate(double bytesPerSecond) => bytesPerSecond switch
    {
        < 1024 => $"{bytesPerSecond:0} B/s",
        < 1024 * 1024 => (bytesPerSecond / 1024).ToString(bytesPerSecond < 10 * 1024 ? "0.0" : "0", Inv) + " KB/s",
        _ => (bytesPerSecond / 1024 / 1024).ToString("0.0", Inv) + " MB/s",
    };

    /// <summary>גודל, למשל "120 GB" או "1.8 TB".</summary>
    public static string Size(double bytes)
    {
        var gb = bytes / 1024 / 1024 / 1024;
        if (gb >= 1000) return (gb / 1024).ToString("0.0", Inv) + " TB";
        return gb >= 10 ? $"{gb:0} GB" : gb.ToString("0.0", Inv) + " GB";
    }

    /// <summary>גודל בכל סדר גודל: B, KB, MB, GB.</summary>
    public static string Bytes(double bytes) => bytes switch
    {
        < 1024 => $"{bytes:0} B",
        < 1024 * 1024 => $"{bytes / 1024:0} KB",
        < 1024d * 1024 * 1024 => $"{bytes / 1024 / 1024:0} MB",
        _ => (bytes / 1024 / 1024 / 1024).ToString("0.0", Inv) + " GB",
    };

    /// <summary>מספר "נקי": עד 2 ספרות אחרי הנקודה, עם מפריד אלפים.</summary>
    public static string Number(double v)
    {
        var abs = Math.Abs(v);
        var fmt = abs >= 1000 ? "#,0" : abs >= 100 ? "#,0.#" : "#,0.##";
        return v.ToString(fmt, Inv);
    }
}

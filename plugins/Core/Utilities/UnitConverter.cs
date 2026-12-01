using System.Globalization;
using System.Text.RegularExpressions;

namespace Gadgets.Plugins.Core.Utilities;

/// <summary>
/// מזהה בטקסט קצר כמות עם יחידה (אורך, משקל, טמפרטורה, נפח, מהירות) או סכום כסף,
/// ומחזיר את ההמרות המתאימות. אנגלית ועברית: "10 inches", "75°F", "$50", "120 ש״ח", "5 ק״ג".
/// </summary>
internal static partial class UnitConverter
{
    public sealed record Quantity(double Value, string Unit, bool IsCurrency);

    // יחידה → (סוג, מקדם לבסיס). בסיס: מטר, ק"ג, ליטר, קמ"ש. טמפרטורה מטופלת בנפרד.
    private static readonly Dictionary<string, (string kind, double factor, string display)> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mm"] = ("len", 0.001, "מ״מ"), ["מ\"מ"] = ("len", 0.001, "מ״מ"), ["מ״מ"] = ("len", 0.001, "מ״מ"),
        ["cm"] = ("len", 0.01, "ס״מ"), ["ס\"מ"] = ("len", 0.01, "ס״מ"), ["ס״מ"] = ("len", 0.01, "ס״מ"),
        ["m"] = ("len", 1, "מטר"), ["meter"] = ("len", 1, "מטר"), ["meters"] = ("len", 1, "מטר"), ["מטר"] = ("len", 1, "מטר"), ["מ'"] = ("len", 1, "מטר"),
        ["km"] = ("len", 1000, "ק״מ"), ["ק\"מ"] = ("len", 1000, "ק״מ"), ["ק״מ"] = ("len", 1000, "ק״מ"),
        ["in"] = ("len", 0.0254, "inch"), ["inch"] = ("len", 0.0254, "inch"), ["inches"] = ("len", 0.0254, "inch"), ["\""] = ("len", 0.0254, "inch"), ["אינץ'"] = ("len", 0.0254, "inch"), ["אינץ"] = ("len", 0.0254, "inch"),
        ["ft"] = ("len", 0.3048, "ft"), ["feet"] = ("len", 0.3048, "ft"), ["foot"] = ("len", 0.3048, "ft"), ["'"] = ("len", 0.3048, "ft"), ["רגל"] = ("len", 0.3048, "ft"),
        ["yd"] = ("len", 0.9144, "yd"), ["yard"] = ("len", 0.9144, "yd"), ["yards"] = ("len", 0.9144, "yd"),
        ["mi"] = ("len", 1609.344, "mi"), ["mile"] = ("len", 1609.344, "mi"), ["miles"] = ("len", 1609.344, "mi"), ["מייל"] = ("len", 1609.344, "mi"),
        ["g"] = ("mass", 0.001, "גרם"), ["gram"] = ("mass", 0.001, "גרם"), ["grams"] = ("mass", 0.001, "גרם"), ["גרם"] = ("mass", 0.001, "גרם"),
        ["kg"] = ("mass", 1, "ק״ג"), ["ק\"ג"] = ("mass", 1, "ק״ג"), ["ק״ג"] = ("mass", 1, "ק״ג"), ["קילו"] = ("mass", 1, "ק״ג"),
        ["lb"] = ("mass", 0.45359237, "lb"), ["lbs"] = ("mass", 0.45359237, "lb"), ["pound"] = ("mass", 0.45359237, "lb"), ["pounds"] = ("mass", 0.45359237, "lb"),
        ["oz"] = ("mass", 0.028349523, "oz"), ["ounce"] = ("mass", 0.028349523, "oz"), ["ounces"] = ("mass", 0.028349523, "oz"),
        ["l"] = ("vol", 1, "ליטר"), ["liter"] = ("vol", 1, "ליטר"), ["liters"] = ("vol", 1, "ליטר"), ["ליטר"] = ("vol", 1, "ליטר"),
        ["ml"] = ("vol", 0.001, "מ״ל"), ["מ\"ל"] = ("vol", 0.001, "מ״ל"),
        ["gal"] = ("vol", 3.785411784, "gal"), ["gallon"] = ("vol", 3.785411784, "gal"), ["gallons"] = ("vol", 3.785411784, "gal"),
        ["kmh"] = ("speed", 1, "קמ״ש"), ["km/h"] = ("speed", 1, "קמ״ש"), ["קמ\"ש"] = ("speed", 1, "קמ״ש"), ["קמ״ש"] = ("speed", 1, "קמ״ש"),
        ["mph"] = ("speed", 1.609344, "mph"),
    };

    // מטבעות: סמלים, קודים ומילים
    private static readonly Dictionary<string, string> Currencies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["$"] = "USD", ["usd"] = "USD", ["דולר"] = "USD", ["דולרים"] = "USD",
        ["€"] = "EUR", ["eur"] = "EUR", ["euro"] = "EUR", ["יורו"] = "EUR",
        ["£"] = "GBP", ["gbp"] = "GBP", ["ליש\"ט"] = "GBP",
        ["₪"] = "ILS", ["ils"] = "ILS", ["nis"] = "ILS", ["ש\"ח"] = "ILS", ["ש״ח"] = "ILS", ["שקל"] = "ILS", ["שקלים"] = "ILS",
        ["¥"] = "JPY", ["jpy"] = "JPY", ["yen"] = "JPY",
        ["chf"] = "CHF", ["cad"] = "CAD", ["aud"] = "AUD",
    };

    [GeneratedRegex(@"^\s*(?<pre>[$€£₪¥])?\s*(?<num>[-+]?\d{1,3}(?:,\d{3})+(?:\.\d+)?|[-+]?\d+(?:\.\d+)?)\s*(?<unit>°\s*[cf]|[^\d\s]+(?:/[a-z]+)?)?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex QuantityRegex();

    public static Quantity? Parse(string text)
    {
        text = text.Trim().Replace('״', '"').Replace('׳', '\'');
        if (text.Length is 0 or > 40) return null;
        // סדר הפוך בעברית: "דולר 50" / "USD 50"
        var m = QuantityRegex().Match(text);
        if (!m.Success)
        {
            var parts = text.Split(' ', 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && Currencies.ContainsKey(parts[0])) m = QuantityRegex().Match(parts[1] + " " + parts[0]);
            if (!m.Success) return null;
        }
        if (!double.TryParse(m.Groups["num"].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return null;

        var pre = m.Groups["pre"].Value;
        var unit = m.Groups["unit"].Value.Replace(" ", "").Trim();
        if (pre.Length > 0) return Currencies.TryGetValue(pre, out var c1) && unit.Length == 0 ? new(value, c1, true) : null;
        if (unit.Length == 0) return null;
        if (Currencies.TryGetValue(unit, out var c2)) return new(value, c2, true);
        var u = unit.ToLowerInvariant();
        if (u is "°f" or "f" or "fahrenheit") return new(value, "F", false);
        if (u is "°c" or "c" or "celsius" or "מעלות") return new(value, "C", false);
        return Units.ContainsKey(unit) ? new(value, unit, false) : null;
    }

    /// <summary>המרות יחידות (לא מטבע). מחזיר שורות להצגה.</summary>
    public static List<string> ConvertUnits(Quantity q)
    {
        var res = new List<string>();
        if (q.Unit == "F") { res.Add($"{N((q.Value - 32) * 5 / 9)}°C"); return res; }
        if (q.Unit == "C") { res.Add($"{N(q.Value * 9 / 5 + 32)}°F"); return res; }
        var (kind, factor, display) = Units[q.Unit];
        var baseVal = q.Value * factor;
        var metric = display is "מ״מ" or "ס״מ" or "מטר" or "ק״מ" or "גרם" or "ק״ג" or "ליטר" or "מ״ל" or "קמ״ש";
        switch (kind)
        {
            case "len" when metric:
                if (baseVal < 1) res.Add($"{N(baseVal / 0.0254)} inch");
                else if (baseVal < 1000) { res.Add($"{N(baseVal / 0.3048)} ft"); res.Add($"{N(baseVal / 0.0254)} inch"); }
                else res.Add($"{N(baseVal / 1609.344)} mi");
                break;
            case "len":
                if (baseVal < 1) res.Add($"{N(baseVal * 100)} ס״מ");
                else if (baseVal < 1000) { res.Add($"{N(baseVal)} מטר"); res.Add($"{N(baseVal * 100)} ס״מ"); }
                else res.Add($"{N(baseVal / 1000)} ק״מ");
                break;
            case "mass" when metric:
                if (baseVal < 0.5) res.Add($"{N(baseVal / 0.028349523)} oz");
                else res.Add($"{N(baseVal / 0.45359237)} lb");
                break;
            case "mass":
                res.Add(baseVal < 1 ? $"{N(baseVal * 1000)} גרם" : $"{N(baseVal)} ק״ג");
                break;
            case "vol" when metric: res.Add($"{N(baseVal / 3.785411784)} gal"); break;
            case "vol": res.Add($"{N(baseVal)} ליטר"); break;
            case "speed" when metric: res.Add($"{N(baseVal / 1.609344)} mph"); break;
            case "speed": res.Add($"{N(baseVal)} קמ״ש"); break;
        }
        return res;
    }

    public static string N(double v) => Common.Format.Number(v);
}

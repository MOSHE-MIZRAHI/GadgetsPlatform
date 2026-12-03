using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Time;

/// <summary>
/// לוח שנה עברי: חודש עברי מלא (ימים באותיות ותאריך לועזי קטן), החגים והמועדים מסומנים,
/// והיום מודגש. החצים עוברים בין חודשים, ולחיצה על הכותרת חוזרת להיום.
/// </summary>
public sealed class HebrewCalendarGadget : GadgetBase
{
    private static readonly HebrewCalendar Cal = new();
    private static readonly CultureInfo He = MakeCulture();
    private TextBlock _title = null!, _holiday = null!;
    private UniformGrid _grid = null!;
    private int _year, _month;

    private static CultureInfo MakeCulture()
    {
        var c = (CultureInfo)CultureInfo.GetCultureInfo("he-IL").Clone();
        c.DateTimeFormat.Calendar = new HebrewCalendar();
        return c;
    }

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel { Margin = new Thickness(4) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var prev = Ui.NoDrag(Ui.Chip("›")); prev.Click += (_, _) => Move(-1);
        var next = Ui.NoDrag(Ui.Chip("‹")); next.Click += (_, _) => Move(1);
        DockPanel.SetDock(prev, Dock.Right); DockPanel.SetDock(next, Dock.Left);
        head.Children.Add(prev); head.Children.Add(next);
        _title = Ui.Label("", 15, null, FontWeights.SemiBold);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        var titleBtn = Ui.RowButton(_title, "חזרה לחודש הנוכחי");
        titleBtn.HorizontalContentAlignment = HorizontalAlignment.Center;
        titleBtn.Click += (_, _) => { SetToday(); Build(); };
        head.Children.Add(titleBtn);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        _holiday = Ui.Label("", 11.5, Ui.Accent);
        _holiday.HorizontalAlignment = HorizontalAlignment.Center;
        _holiday.TextWrapping = TextWrapping.Wrap;
        _holiday.TextAlignment = TextAlignment.Center;
        DockPanel.SetDock(_holiday, Dock.Bottom);
        root.Children.Add(_holiday);
        _grid = new UniformGrid { Columns = 7 };
        root.Children.Add(_grid);
        SetToday();
        Build();
        return root;
    }

    public override void OnActivated() { var t = DateTime.Today; if (Cal.GetYear(t) == _year && Cal.GetMonth(t) == _month) Build(); }

    private void SetToday() { var t = DateTime.Today; _year = Cal.GetYear(t); _month = Cal.GetMonth(t); }

    private void Move(int d)
    {
        var first = Cal.ToDateTime(_year, _month, 1, 0, 0, 0, 0);
        var x = Cal.AddMonths(first, d);
        _year = Cal.GetYear(x); _month = Cal.GetMonth(x);
        Build();
    }

    private void Build()
    {
        var first = Cal.ToDateTime(_year, _month, 1, 0, 0, 0, 0);
        _title.Text = $"{first.ToString("MMMM", He)} {Gematria(_year % 1000)}";
        _grid.Children.Clear();
        foreach (var d in new[] { "א", "ב", "ג", "ד", "ה", "ו", "ש" })
        {
            var h = Ui.Label(d, 10.5, Ui.Subtle);
            h.HorizontalAlignment = HorizontalAlignment.Center;
            _grid.Children.Add(h);
        }
        for (var i = 0; i < (int)first.DayOfWeek; i++) _grid.Children.Add(new Border());
        var days = Cal.GetDaysInMonth(_year, _month);
        var notes = new List<string>();
        for (var day = 1; day <= days; day++)
        {
            var g = Cal.ToDateTime(_year, _month, day, 0, 0, 0, 0);
            var hol = Holiday(g);
            var cell = new StackPanel { Margin = new Thickness(1) };
            var heb = Ui.Label(Gematria(day), 13, hol is null ? null : Ui.Accent, g == DateTime.Today ? FontWeights.Bold : FontWeights.Normal);
            heb.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(heb);
            var greg = Ui.Label(g.Day.ToString(), 9, Ui.Subtle, ltr: true);
            greg.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(greg);
            var b = new Border { Child = cell, CornerRadius = new CornerRadius(6), ToolTip = $"{g:dd/MM/yyyy}" + (hol is null ? "" : " · " + hol) };
            if (g == DateTime.Today) b.Background = new SolidColorBrush(Color.FromArgb(0x40, 0x6E, 0xC6, 0xFF));
            else if (g.DayOfWeek == DayOfWeek.Saturday) b.Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
            _grid.Children.Add(b);
            if (hol != null && !notes.Contains(hol)) notes.Add(hol);
        }
        _holiday.Text = string.Join(" · ", notes.Take(4));
    }

    /// <summary>מספר באותיות (גימטריה), כולל ט"ו וט"ז, עם גרשיים.</summary>
    public static string Gematria(int n)
    {
        var s = "";
        foreach (var (v, l) in new[] { (400, "ת"), (300, "ש"), (200, "ר"), (100, "ק") }) while (n >= v) { s += l; n -= v; }
        if (n == 15) { s += "טו"; n = 0; } else if (n == 16) { s += "טז"; n = 0; }
        foreach (var (v, l) in new[] { (90, "צ"), (80, "פ"), (70, "ע"), (60, "ס"), (50, "נ"), (40, "מ"), (30, "ל"), (20, "כ"), (10, "י"), (9, "ט"), (8, "ח"), (7, "ז"), (6, "ו"), (5, "ה"), (4, "ד"), (3, "ג"), (2, "ב"), (1, "א") })
            while (n >= v) { s += l; n -= v; }
        return s.Length == 1 ? s + "׳" : s[..^1] + "״" + s[^1];
    }

    /// <summary>חודש "רגיל" (1=תשרי ... 12=אלול, 6=אדר / אדר ב׳ בשנה מעוברת), ו-0 לאדר א׳.</summary>
    private static int NormMonth(int y, int m)
    {
        if (!Cal.IsLeapYear(y)) return m;
        return m switch { < 6 => m, 6 => 0, 7 => 6, _ => m - 1 };
    }

    public static string? Holiday(DateTime g)
    {
        int y = Cal.GetYear(g), m = NormMonth(y, Cal.GetMonth(g)), d = Cal.GetDayOfMonth(g);
        var dow = g.DayOfWeek;
        // חנוכה: 8 ימים מכ"ה בכסלו
        var hanukkah = Cal.ToDateTime(y, 3, 25, 0, 0, 0, 0);
        if (g >= hanukkah && g < hanukkah.AddDays(8)) return "חנוכה";
        switch (m, d)
        {
            case (1, 1) or (1, 2): return "ראש השנה";
            case (1, 3) when dow != DayOfWeek.Saturday: return "צום גדליה";
            case (1, 4) when dow == DayOfWeek.Sunday: return "צום גדליה";
            case (1, 10): return "יום כיפור";
            case (1, 15): return "סוכות";
            case (1, >= 16 and <= 20): return "חול המועד סוכות";
            case (1, 21): return "הושענא רבה";
            case (1, 22): return "שמחת תורה";
            case (4, 10): return "צום עשרה בטבת";
            case (5, 15): return "ט״ו בשבט";
            case (6, 14): return "פורים";
            case (6, 15): return "שושן פורים";
            case (0, 14): return "פורים קטן";
            case (7, 15): return "פסח";
            case (7, >= 16 and <= 20): return "חול המועד פסח";
            case (7, 21): return "שביעי של פסח";
            case (8, 18): return "ל״ג בעומר";
            case (8, 28): return "יום ירושלים";
            case (9, 6): return "שבועות";
            case (11, 9) when dow != DayOfWeek.Saturday: return "תשעה באב";
            case (11, 10) when dow == DayOfWeek.Sunday: return "תשעה באב";
            case (11, 15): return "ט״ו באב";
        }
        // יום השואה (כ"ז בניסן), יום הזיכרון ויום העצמאות (ד'-ה' באייר) עם ההזזות הנהוגות
        if (m == 7 && d is >= 26 and <= 28)
        {
            var target = Cal.ToDateTime(y, Cal.IsLeapYear(y) ? 8 : 7, 27, 0, 0, 0, 0);
            if (target.DayOfWeek == DayOfWeek.Friday) target = target.AddDays(-1);
            else if (target.DayOfWeek == DayOfWeek.Sunday) target = target.AddDays(1);
            if (g == target) return "יום השואה";
        }
        if (m == 8 && d is >= 2 and <= 6)
        {
            var ind = Cal.ToDateTime(y, Cal.IsLeapYear(y) ? 9 : 8, 5, 0, 0, 0, 0);
            ind = ind.DayOfWeek switch
            {
                DayOfWeek.Friday => ind.AddDays(-1),
                DayOfWeek.Saturday => ind.AddDays(-2),
                DayOfWeek.Monday => ind.AddDays(1),
                _ => ind,
            };
            if (g == ind) return "יום העצמאות";
            if (g == ind.AddDays(-1)) return "יום הזיכרון";
        }
        return null;
    }
}

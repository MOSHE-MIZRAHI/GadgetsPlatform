using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Text;

/// <summary>
/// הצצה ליומן: ספירה לאחור לאירוע הבא, וכפתור "הצטרפות" כשבאירוע יש קישור Zoom / Teams / Meet.
/// מקור היומן: קישור iCal (ics) פרטי, שמקבלים ב-Google Calendar ("הכתובת הסודית בפורמט iCal")
/// או ב-Outlook ("פרסום לוח שנה"). הקישור נשמר רק במחשב הזה.
/// </summary>
public sealed partial class CalendarPeekGadget : GadgetBase
{
    private sealed record Event(DateTime Start, string Title, string? Link);

    [GeneratedRegex(@"https://[^\s""<>\\]*(zoom\.us/j|teams\.microsoft\.com/l/meetup-join|teams\.live\.com/meet|meet\.google\.com)[^\s""<>\\]*", RegexOptions.IgnoreCase)]
    private static partial Regex MeetingLink();

    private TextBlock _title = null!, _when = null!, _count = null!;
    private Button _join = null!;
    private TextBox _url = null!;
    private List<Event> _events = [];
    private DispatcherTimer _tick = null!, _fetch = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _count = Ui.Label("", 24, null, FontWeights.SemiBold);
        _count.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_count);
        _title = Ui.Label("", 13);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_title);
        _when = Ui.Label("", 11, Ui.Subtle);
        _when.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_when);
        _join = Ui.NoDrag(Ui.Chip("📹 הצטרפות"));
        _join.HorizontalAlignment = HorizontalAlignment.Center;
        _join.Margin = new Thickness(0, 6, 0, 0);
        _join.Click += (_, _) => { if (_join.Tag is string link) try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); } catch (Exception ex) { Context.Log.Info("פתיחת הקישור נכשלה: " + ex.Message); } };
        root.Children.Add(_join);

        _url = Ui.NoDrag(Ui.Input(Context.Settings.Get("ics", ""), ltr: true));
        _url.ToolTip = "קישור iCal (ics) פרטי של היומן";
        _url.Margin = new Thickness(0, 8, 0, 0);
        _url.LostFocus += (_, _) => { Context.Settings.Set("ics", _url.Text.Trim()); _ = FetchAsync(); };
        root.Children.Add(Ui.Reveal(_url));

        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _tick.Tick += (_, _) => Show();
        _tick.Start();
        _fetch = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        _fetch.Tick += async (_, _) => await FetchAsync();
        _fetch.Start();
        _ = FetchAsync();
        return root;
    }

    private async Task FetchAsync()
    {
        var url = Context.Settings.Get("ics", "").Trim();
        if (url.Length == 0) { _events = []; Show(); return; }
        if (url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) url = "https://" + url[9..];
        try { _events = Parse(await Web.Client.GetStringAsync(url)); }
        catch (Exception ex) { Context.Log.Info("היומן לא נטען: " + ex.Message); _when.Text = "היומן לא נטען, בדקו את הקישור"; return; }
        Show();
    }

    private void Show()
    {
        if (Context.Settings.Get("ics", "").Length == 0)
        {
            _count.Text = "📅";
            _title.Text = "הדביקו קישור iCal של היומן";
            _when.Text = "השדה מופיע כשמרחפים מעל הבועה";
            _join.Visibility = Visibility.Collapsed;
            return;
        }
        var now = DateTime.Now;
        var next = _events.Where(e => e.Start > now.AddMinutes(-10)).OrderBy(e => e.Start).FirstOrDefault();
        if (next is null) { _count.Text = "✓"; _title.Text = "אין אירועים קרובים"; _when.Text = ""; _join.Visibility = Visibility.Collapsed; return; }
        var left = next.Start - now;
        _count.Text = left.TotalMinutes < 0 ? "עכשיו" : left.TotalHours < 1 ? $"בעוד {left.Minutes + 1} דק׳" : left.TotalDays < 1 ? $"בעוד {(int)left.TotalHours}:{left.Minutes:00} שע׳" : $"בעוד {(int)left.TotalDays} ימים";
        Ui.Paint(_count, TextBlock.ForegroundProperty, left.TotalMinutes < 5 ? Ui.Warn : null);
        _title.Text = next.Title;
        _when.Text = next.Start.ToString("dddd, d בMMMM · HH:mm", new CultureInfo("he-IL"));
        _join.Visibility = next.Link is null ? Visibility.Collapsed : Visibility.Visible;
        _join.Tag = next.Link;
    }

    // ---------- ics ----------

    /// <summary>קורא אירועים מקובץ ics, כולל חזרות יומיות ושבועיות פשוטות, לחודש הקרוב.</summary>
    private static List<Event> Parse(string ics)
    {
        var lines = Regex.Replace(ics, @"\r?\n[ \t]", "").Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var result = new List<Event>();
        var horizon = DateTime.Now.AddDays(31);
        Dictionary<string, string>? ev = null;
        foreach (var line in lines)
        {
            if (line == "BEGIN:VEVENT") { ev = []; continue; }
            if (line == "END:VEVENT" && ev != null)
            {
                if (ev.TryGetValue("DTSTART", out var ds) && ParseDate(ds, ev.GetValueOrDefault("DTSTART;PARAMS")) is DateTime start)
                {
                    var title = Unescape(ev.GetValueOrDefault("SUMMARY") ?? "אירוע");
                    var text = string.Join(" ", ev.GetValueOrDefault("LOCATION"), ev.GetValueOrDefault("DESCRIPTION"), ev.GetValueOrDefault("URL"));
                    var link = MeetingLink().Match(text.Replace("\\n", " ")) is { Success: true } m ? m.Value : null;
                    foreach (var s in Occurrences(start, ev.GetValueOrDefault("RRULE"), horizon))
                        result.Add(new Event(s, title, link));
                }
                ev = null;
                continue;
            }
            if (ev is null) continue;
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var key = line[..colon];
            var semi = key.IndexOf(';');
            var name = semi > 0 ? key[..semi] : key;
            ev.TryAdd(name, line[(colon + 1)..]);
            if (semi > 0) ev.TryAdd(name + ";PARAMS", key[(semi + 1)..]);
        }
        return result;
    }

    private static DateTime? ParseDate(string v, string? prms)
    {
        if (DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var utc)) return utc.ToLocalTime();
        if (DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            // TZID: ממירים מאזור הזמן של האירוע לזמן המקומי, אם Windows מכיר אותו
            var tz = prms?.Split(';').FirstOrDefault(p => p.StartsWith("TZID=", StringComparison.Ordinal))?[5..].Trim('"');
            if (tz != null)
                try { return TimeZoneInfo.ConvertTime(local, TimeZoneInfo.FindSystemTimeZoneById(tz), TimeZoneInfo.Local); } catch { }
            return local;
        }
        if (DateTime.TryParseExact(v, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return day;
        return null;
    }

    private static IEnumerable<DateTime> Occurrences(DateTime start, string? rule, DateTime horizon)
    {
        var now = DateTime.Now.AddDays(-1);
        if (rule is null) { if (start > now && start < horizon) yield return start; yield break; }
        var parts = rule.Split(';').Select(p => p.Split('=')).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
        var freq = parts.GetValueOrDefault("FREQ");
        var interval = int.TryParse(parts.GetValueOrDefault("INTERVAL"), out var iv) ? iv : 1;
        var count = int.TryParse(parts.GetValueOrDefault("COUNT"), out var c) ? c : int.MaxValue;
        var until = parts.TryGetValue("UNTIL", out var u) && ParseDate(u, null) is DateTime ud ? ud : DateTime.MaxValue;
        string[] days = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];
        var byDay = parts.GetValueOrDefault("BYDAY")?.Split(',').Select(d => Array.IndexOf(days, d[^2..])).Where(i => i >= 0).ToHashSet();
        var n = 0;
        for (var d = start; d < horizon && d <= until && n < count; )
        {
            if (freq == "WEEKLY" && byDay is { Count: > 0 })
            {
                // כל יום בשבוע שבו האירוע חוזר, ואז קפיצה לפי INTERVAL שבועות
                var weekStart = d.Date.AddDays(-(int)d.DayOfWeek) + start.TimeOfDay;
                for (var i = 0; i < 7 && n < count; i++)
                {
                    var x = weekStart.AddDays(i);
                    if (x < start || !byDay.Contains(i) || x > until || x >= horizon) continue;
                    n++;
                    if (x > now) yield return x;
                }
                d = weekStart.AddDays(7 * interval);
                continue;
            }
            n++;
            if (d > now) yield return d;
            d = freq switch
            {
                "DAILY" => d.AddDays(interval),
                "WEEKLY" => d.AddDays(7 * interval),
                "MONTHLY" => d.AddMonths(interval),
                "YEARLY" => d.AddYears(interval),
                _ => horizon,
            };
        }
    }

    private static string Unescape(string s) => s.Replace("\\,", ",").Replace("\\;", ";").Replace("\\n", " ").Replace("\\\\", "\\");

    public override void Dispose()
    {
        _tick?.Stop();
        _fetch?.Stop();
        base.Dispose();
    }
}

using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Utilities;

/// <summary>
/// ממיר חכם מהלוח: כשמעתיקים כמות עם יחידה או סכום כסף ("$50", "10 inches", "75°F"),
/// הבועה מציגה מיד את ההמרה. לחיצה על תוצאה מעתיקה אותה.
/// שערי מטבע: מתעדכנים פעם ב-12 שעות משירות חינמי (open.er-api.com), עם שערים משוערים כגיבוי.
/// </summary>
public sealed class ClipboardConverterGadget : GadgetBase
{
    private const string RatesKey = "rates";
    private const string RatesTimeKey = "ratesTime";
    private const string RatesUrl = "https://open.er-api.com/v6/latest/USD";

    // שערים משוערים (כמה יחידות מטבע שווה דולר אחד), למקרה שאין רשת
    private static readonly Dictionary<string, double> FallbackRates = new()
    {
        ["USD"] = 1, ["ILS"] = 3.65, ["EUR"] = 0.92, ["GBP"] = 0.79, ["JPY"] = 150, ["CHF"] = 0.88, ["CAD"] = 1.37, ["AUD"] = 1.52,
    };
    private static readonly Dictionary<string, string> Symbols = new()
    {
        ["USD"] = "$", ["ILS"] = "₪", ["EUR"] = "€", ["GBP"] = "£", ["JPY"] = "¥", ["CHF"] = "CHF ", ["CAD"] = "CA$", ["AUD"] = "A$",
    };
    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private TextBlock _source = null!, _note = null!;
    private StackPanel _results = null!;
    private IDisposable? _watch;
    private Dictionary<string, double> _rates = new(FallbackRates);
    private bool _liveRates;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
        _source = Ui.Label("העתיקו כמות או סכום, למשל $50 או 10 inches", 11.5, Ui.Subtle);
        _source.TextWrapping = TextWrapping.Wrap;
        root.Children.Add(_source);
        _results = new StackPanel { Margin = new Thickness(0, 4, 0, 2) };
        root.Children.Add(_results);
        _note = Ui.Label("", 10.5, Ui.Subtle);
        root.Children.Add(Ui.Reveal(_note));

        if (!Context.HasPermission(GadgetPermissions.Clipboard))
        {
            _source.Text = "אין הרשאת גישה ללוח";
            return root;
        }

        LoadCachedRates();
        _ = RefreshRatesIfStale();
        _watch = ClipboardWatcher.Subscribe(Show);
        if (ClipboardWatcher.LastText is { } t) Show(t);
        return root;
    }

    private void Show(string text)
    {
        var q = UnitConverter.Parse(text);
        if (q == null) return; // טקסט שאינו כמות: משאירים את ההמרה הקודמת
        _results.Children.Clear();

        List<string> lines;
        if (q.IsCurrency)
        {
            _source.Text = Money(q.Value, q.Unit) + " =";
            var targets = q.Unit == "ILS" ? new[] { "USD", "EUR" } : q.Unit == "USD" ? ["ILS", "EUR"] : ["ILS", "USD"];
            lines = targets.Where(_rates.ContainsKey).Where(_ => _rates.ContainsKey(q.Unit))
                .Select(t => Money(q.Value / _rates[q.Unit] * _rates[t], t)).ToList();
            _note.Text = _liveRates ? "שערים מעודכנים מהרשת" : "שערים משוערים (אין חיבור לשירות השערים)";
        }
        else
        {
            _source.Text = $"{UnitConverter.N(q.Value)} {(q.Unit is "F" or "C" ? "°" + q.Unit : q.Unit)} =";
            lines = UnitConverter.ConvertUnits(q);
            _note.Text = "";
        }

        var first = true;
        foreach (var line in lines)
        {
            var tb = Ui.Label(line, first ? 22 : 14, first ? null : Ui.Subtle, first ? FontWeights.SemiBold : FontWeights.Normal, ltr: true);
            tb.HorizontalAlignment = HorizontalAlignment.Right; // ב-RTL: תחילת השורה
            var border = new Border { Child = tb, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "לחצו להעתקה" };
            var value = line;
            border.MouseLeftButtonUp += (_, _) => ClipboardWatcher.SetText(value);
            _results.Children.Add(Ui.NoDrag(border));
            first = false;
        }
    }

    private static string Money(double v, string code)
    {
        var sym = Symbols.GetValueOrDefault(code, code + " ");
        return sym + v.ToString(Math.Abs(v) >= 100 ? "#,0" : "#,0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void LoadCachedRates()
    {
        var cached = Context.Settings.Get<Dictionary<string, double>?>(RatesKey, null);
        if (cached is { Count: > 0 })
        {
            _rates = cached;
            _liveRates = true;
        }
    }

    private async Task RefreshRatesIfStale()
    {
        if (!Context.HasPermission(GadgetPermissions.Network)) return;
        var last = Context.Settings.Get(RatesTimeKey, DateTime.MinValue);
        if (DateTime.UtcNow - last < TimeSpan.FromHours(12)) return;
        try
        {
            using var stream = await s_http.GetStreamAsync(RatesUrl);
            using var doc = await JsonDocument.ParseAsync(stream);
            if (!doc.RootElement.TryGetProperty("rates", out var ratesEl)) return;
            var rates = new Dictionary<string, double>();
            foreach (var code in FallbackRates.Keys)
                if (ratesEl.TryGetProperty(code, out var r) && r.TryGetDouble(out var d) && d > 0) rates[code] = d;
            if (rates.Count < 3) return;
            _rates = rates;
            _liveRates = true;
            Context.Settings.Set(RatesKey, rates);
            Context.Settings.Set(RatesTimeKey, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            Context.Log.Info("עדכון שערי מטבע נכשל, משתמשים בשערים הקודמים: " + ex.Message);
        }
    }

    public override void Dispose()
    {
        _watch?.Dispose();
        base.Dispose();
    }
}

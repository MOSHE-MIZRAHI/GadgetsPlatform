using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Net;

/// <summary>
/// שווי פרוטה: שווי פרוטה אחת בשקלים לפי מחיר הכסף הטהור (XAG) ושער הדולר, בזמן אמת.
/// פרוטה = חצי שעורה כסף טהור = 1/40 גרם (0.025 גרם), לשיטת החזו"א, ובהסכמת הגר"ח נאה (שו"ע חו"מ פח, א).
/// מצבי מחיר: בורסה (שער עולמי), +מע"מ 18%, או קמעונאי לפי שיטת החישוב של "יתד נאמן"
/// (תוספת 39.5% שכוללת מע"מ ועמלות, ועוד 12% לסוחר; מותאם למע"מ 18%). רוב הפוסקים: לרוב הדינים המחיר הגבוה.
/// המחירים מתעדכנים כל 45 דקות (ובלחיצה), ונשמרים כדי שהבועה תציג ערכים גם בלי חיבור.
/// </summary>
public sealed class PrutahGadget : GadgetBase
{
    private const double OunceGrams = 31.1034768, Weight = 0.025, Vat = 0.18;
    /// <summary>מקדם קמעונאי: 1.395 (כולל מע"מ 17% בזמנו) מותאם ל-18%, כפול 1.12.</summary>
    private const double Retail = 1.395 / 1.17 * 1.18 * 1.12;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private double? _xagUsd, _usdIls;
    private DateTime? _updated;
    private int _mode; // 0 בורסה, 1 +מע"מ, 2 קמעונאי
    private bool _busy;

    private TextBlock _big = null!, _sub = null!, _rates = null!, _calcOut = null!;
    private Button _modeBtn = null!;
    private StackPanel _multiples = null!;
    private TextBox _calc = null!;
    private bool _calcIsShekel = true;
    private Button _calcMode = null!;
    private DispatcherTimer _timer = null!;

    private double Factor => _mode switch { 1 => 1 + Vat, 2 => Retail, _ => 1 };

    /// <summary>שווי פרוטה אחת בשקלים, או null אם עדיין אין מחירים.</summary>
    private double? PrutahIls => _xagUsd is double x && _usdIls is double r ? x / OunceGrams * Weight * r * Factor : null;

    public override FrameworkElement CreateView()
    {
        _mode = Context.Settings.Get("priceMode", Context.Settings.Get("vat", false) ? 1 : 0);
        _xagUsd = Context.Settings.Get<double?>("xag", null);
        _usdIls = Context.Settings.Get<double?>("usdIls", null);
        var upd = Context.Settings.Get("updated", "");
        if (DateTime.TryParse(upd, Inv, DateTimeStyles.RoundtripKind, out var u)) _updated = u;

        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        var top = new DockPanel();
        var coin = Ui.Label("🪙", 26);
        coin.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(coin, Dock.Right);
        top.Children.Add(coin);
        var head = new StackPanel();
        _big = Ui.Label("—", 24, null, FontWeights.Bold);
        _sub = Ui.Label("", 11, Ui.Subtle);
        head.Children.Add(_big); head.Children.Add(_sub);
        top.Children.Add(head);
        root.Children.Add(top);

        // ---- מוצג בהתעוררות ----
        var more = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        _rates = Ui.Label("", 10.5, Ui.Subtle);
        _rates.TextWrapping = TextWrapping.Wrap;
        more.Children.Add(_rates);

        var toggles = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        _modeBtn = Ui.NoDrag(Ui.Chip(""));
        _modeBtn.ToolTip = "בורסה: מחיר עולמי בלבד · +מע\"מ: תוספת 18% · קמעונאי: כמו שמפרסם \"יתד נאמן\" (המחיר הגבוה, לרוב הדינים)";
        _modeBtn.Click += (_, _) => { _mode = (_mode + 1) % 3; Context.Settings.Set("priceMode", _mode); Refresh(); };
        var reload = Ui.NoDrag(Ui.Chip("⟳"));
        reload.ToolTip = "עדכון המחירים עכשיו";
        reload.Click += async (_, _) => await Load();
        toggles.Children.Add(_modeBtn); toggles.Children.Add(reload);
        more.Children.Add(toggles);

        _multiples = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        more.Children.Add(_multiples);

        var calcRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        _calcMode = Ui.NoDrag(Ui.Chip(""));
        _calcMode.ToolTip = "החלפה בין ₪ ← פרוטות לבין פרוטות ← ₪";
        _calcMode.Click += (_, _) => { _calcIsShekel = !_calcIsShekel; Refresh(); };
        DockPanel.SetDock(_calcMode, Dock.Right);
        calcRow.Children.Add(_calcMode);
        _calc = Ui.NoDrag(Ui.Input("", ltr: true));
        _calc.TextChanged += (_, _) => Refresh();
        calcRow.Children.Add(_calc);
        more.Children.Add(calcRow);
        _calcOut = Ui.Label("", 11.5);
        more.Children.Add(_calcOut);
        root.Children.Add(Ui.Reveal(more));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(45) };
        _timer.Tick += async (_, _) => await Load();
        _timer.Start();
        Refresh();
        if (_updated is null || DateTime.Now - _updated > TimeSpan.FromMinutes(30)) _ = Load();
        return root;
    }

    // ---------- נתונים ----------

    private static HttpRequestMessage Req(string url)
    {
        var r = new HttpRequestMessage(HttpMethod.Get, url);
        r.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        return r;
    }

    private static async Task<double?> Yahoo(string symbol)
    {
        try
        {
            using var res = await Web.Client.SendAsync(Req($"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(symbol)}?range=1d&interval=1h"));
            if (!res.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var v = doc.RootElement.GetProperty("chart").GetProperty("result")[0].GetProperty("meta").GetProperty("regularMarketPrice").GetDouble();
            return v > 0 ? v : null;
        }
        catch { return null; }
    }

    private static async Task<double?> Json(string url, Func<JsonElement, double> pick)
    {
        try
        {
            using var res = await Web.Client.SendAsync(Req(url));
            if (!res.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var v = pick(doc.RootElement);
            return v > 0 ? v : null;
        }
        catch { return null; }
    }

    /// <summary>מושך מחיר כסף ושער דולר, כל אחד ממקור ראשי ומגיבוי.</summary>
    private async Task Load()
    {
        if (_busy) return;
        _busy = true;
        _sub.Text = "מעדכן מחירים…";
        try
        {
            var xag = await Yahoo("XAGUSD=X")
                ?? await Json("https://api.gold-api.com/price/XAG", e => e.GetProperty("price").GetDouble())
                ?? await Yahoo("SI=F");
            var ils = await Yahoo("USDILS=X")
                ?? await Json("https://open.er-api.com/v6/latest/USD", e => e.GetProperty("rates").GetProperty("ILS").GetDouble());
            if (xag is double x && ils is double r)
            {
                (_xagUsd, _usdIls, _updated) = (x, r, DateTime.Now);
                Context.Settings.Set("xag", x);
                Context.Settings.Set("usdIls", r);
                Context.Settings.Set("updated", DateTime.Now.ToString("o", Inv));
            }
            else Context.Log.Info($"שווי פרוטה: לא התקבלו מחירים (כסף {xag?.ToString() ?? "—"}, דולר {ils?.ToString() ?? "—"})");
        }
        finally { _busy = false; Refresh(); }
    }

    // ---------- תצוגה ----------

    private string ModeName => _mode switch { 1 => "+מע\"מ", 2 => "קמעונאי", _ => "בורסה" };

    private static string Shekel(double v) => v < 1 ? $"{v * 100:0.##} אג'" : $"₪{v:N2}";

    private void Refresh()
    {
        var p = PrutahIls;
        _big.Text = p is double v ? $"₪{v:0.000}  ·  {v * 100:0.#} אג'" : "אין עדיין מחיר";
        var stale = _updated is DateTime u && DateTime.Now - u > TimeSpan.FromHours(2);
        _sub.Text = $"פרוטה אחת · 0.025 גר' כסף · {ModeName}"
            + (_updated is DateTime d ? $" · {(stale ? "⚠ " : "")}עודכן {d:dd/MM HH:mm}" : "");
        Ui.Paint(_sub, TextBlock.ForegroundProperty, stale ? Ui.Warn : Ui.Subtle);

        if (_xagUsd is double x && _usdIls is double r)
            _rates.Text = $"כסף ${x:N2}/אונקיה · ₪{x / OunceGrams * r:N2}/גרם · דולר ₪{r:0.000}";
        ((TextBlock)_modeBtn.Content).Text = "💲 " + ModeName;

        _multiples.Children.Clear();
        foreach (var (n, label) in new[] { (1, "פרוטה · קידושין, גזל, השבה"), (2, "שתי פרוטות · טענה והודאה"), (5, "חמש פרוטות · מעילה, הקדש") })
        {
            var row = new DockPanel();
            var val = Ui.Label(p is double pv ? Shekel(pv * n) : "—", 11.5, null, FontWeights.SemiBold);
            DockPanel.SetDock(val, Dock.Left);
            row.Children.Add(val);
            row.Children.Add(Ui.Label(label, 11, Ui.Subtle));
            _multiples.Children.Add(row);
        }

        ((TextBlock)_calcMode.Content).Text = _calcIsShekel ? "₪ ← פרוטות" : "פרוטות ← ₪";
        var txt = _calc.Text.Replace("₪", "").Replace(",", "").Trim();
        if (p is double unit && double.TryParse(txt, NumberStyles.Float, Inv, out var amount))
            _calcOut.Text = _calcIsShekel ? $"₪{amount:N2} = {amount / unit:N1} פרוטות" : $"{amount:N0} פרוטות = {Shekel(amount * unit)}";
        else _calcOut.Text = _calcIsShekel ? "הקלידו סכום בשקלים" : "הקלידו מספר פרוטות";
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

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
/// שוק ההון: מחירים ושינוי יומי של מניות, מדדים, מטבעות וקריפטו (נתוני Yahoo Finance, עם עיכוב קל).
/// מוסיפים סימול בשורה התחתונה (למשל AAPL, BTC-USD, USDILS=X, ^TA125.TA) ומוחקים ב-✕.
/// </summary>
public sealed class MarketWatchGadget : GadgetBase
{
    private static readonly Dictionary<string, string> Names = new()
    {
        ["USDILS=X"] = "דולר/שקל", ["EURILS=X"] = "יורו/שקל", ["BTC-USD"] = "ביטקוין", ["ETH-USD"] = "את'ריום",
        ["^GSPC"] = "S&P 500", ["^IXIC"] = "נאסד\"ק", ["^TA125.TA"] = "ת\"א 125", ["GC=F"] = "זהב",
    };
    private List<string> _symbols = [];
    private readonly Dictionary<string, (double price, double change)?> _data = [];
    private StackPanel _list = null!;
    private TextBlock _status = null!;
    private DispatcherTimer _timer = null!;

    public override FrameworkElement CreateView()
    {
        _symbols = Context.Settings.Get("symbols", "USDILS=X,EURILS=X,^TA125.TA,^GSPC,BTC-USD")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var root = new DockPanel();
        var add = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var input = Ui.NoDrag(Ui.Input("", ltr: true));
        input.ToolTip = "סימול להוספה, למשל AAPL או BTC-USD";
        var plus = Ui.NoDrag(Ui.Chip("+"));
        plus.Click += (_, _) => Add(input);
        input.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Add(input); };
        DockPanel.SetDock(plus, Dock.Right);
        add.Children.Add(plus);
        add.Children.Add(input);
        DockPanel.SetDock(add, Dock.Bottom);
        root.Children.Add(Ui.Reveal(add));
        _status = Ui.Label("", 10, Ui.Subtle);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(_status);
        _list = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _timer.Tick += async (_, _) => { if (!Context.IsHostHidden) await Load(); };
        _timer.Start();
        Render();
        _ = Load();
        return root;
    }

    private void Add(TextBox input)
    {
        var s = input.Text.Trim().ToUpperInvariant();
        input.Text = "";
        if (s.Length == 0 || _symbols.Contains(s)) return;
        _symbols.Add(s);
        Save();
        _ = Load();
    }

    private void Save() => Context.Settings.Set("symbols", string.Join(",", _symbols));

    private async Task Load()
    {
        var tasks = _symbols.ToList().Select(async s => (s, await Fetch(s)));
        foreach (var (s, v) in await Task.WhenAll(tasks)) _data[s] = v;
        _status.Text = _data.Values.Any(v => v != null) ? $"עודכן {DateTime.Now:HH:mm}" : "⚠ אין חיבור לנתונים";
        Render();
    }

    private async Task<(double, double)?> Fetch(string symbol)
    {
        try
        {
            var req = new HttpRequestMessage(HttpMethod.Get, $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(symbol)}?range=1d&interval=1h");
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
            using var res = await Web.Client.SendAsync(req);
            if (!res.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var meta = doc.RootElement.GetProperty("chart").GetProperty("result")[0].GetProperty("meta");
            var price = meta.GetProperty("regularMarketPrice").GetDouble();
            var prev = meta.TryGetProperty("chartPreviousClose", out var p) ? p.GetDouble() : meta.GetProperty("previousClose").GetDouble();
            return (price, prev == 0 ? 0 : (price - prev) / prev * 100);
        }
        catch (Exception ex) { Context.Log.Info($"שוק ההון {symbol}: {ex.Message}"); return null; }
    }

    private void Render()
    {
        _list.Children.Clear();
        foreach (var s in _symbols)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var del = Ui.NoDrag(Ui.Chip("✕"));
            del.Padding = new Thickness(5, 0, 5, 0);
            var sym = s;
            del.Click += (_, _) => { _symbols.Remove(sym); Save(); Render(); };
            DockPanel.SetDock(del, Dock.Left);
            row.Children.Add(Ui.Reveal(del));
            var d = _data.GetValueOrDefault(s);
            var chg = Ui.Label(d is { } v ? $"{(v.change >= 0 ? "▲" : "▼")} {Math.Abs(v.change):0.00}%" : "", 11, d is { } c ? (c.change >= 0 ? Ui.Good : Ui.Danger) : Ui.Subtle, ltr: true);
            chg.Width = 64;
            DockPanel.SetDock(chg, Dock.Left);
            row.Children.Add(chg);
            var price = Ui.Label(d is { } pv ? pv.price.ToString(pv.price >= 1000 ? "N0" : pv.price >= 10 ? "N2" : "N3", CultureInfo.InvariantCulture) : "—", 12.5, null, FontWeights.SemiBold, ltr: true);
            price.Margin = new Thickness(4, 0, 6, 0);
            DockPanel.SetDock(price, Dock.Left);
            row.Children.Add(price);
            row.Children.Add(Ui.Label(Names.GetValueOrDefault(s, s), 12));
            _list.Children.Add(row);
        }
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

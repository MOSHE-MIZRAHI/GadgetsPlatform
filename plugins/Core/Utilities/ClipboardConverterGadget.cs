using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Utilities;

/// <summary>
/// ממיר יחידות ומטבע: מקלידים סכום ובוחרים מטבע/יחידה, או פשוט מעתיקים כמות ("$50", "10 inches", "75°F")
/// והבועה ממלאת את השדות וממירה מיד. לחיצה על תוצאה מעתיקה אותה.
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

    private static readonly string[] CurrencyOrder = ["ILS", "USD", "EUR", "GBP", "JPY", "CHF", "CAD", "AUD"];
    private static readonly Dictionary<string, string> CurrencyNames = new()
    {
        ["ILS"] = "שקל", ["USD"] = "דולר", ["EUR"] = "יורו", ["GBP"] = "ליש״ט", ["JPY"] = "ין", ["CHF"] = "פרנק", ["CAD"] = "דולר קנדי", ["AUD"] = "דולר אוסטרלי",
    };

    private const string FromKey = "manualFrom", ToKey = "manualTo", AmountKey = "manualAmount";

    private TextBlock _source = null!, _note = null!;
    private StackPanel _results = null!;
    private TextBox _amount = null!;
    private Button _fromChip = null!, _toChip = null!;
    private string _from = "USD", _to = "ILS";
    private bool _fromClipboard, _suppress;
    private IDisposable? _watch;
    private Dictionary<string, double> _rates = new(FallbackRates);
    private bool _liveRates;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };

        // שורת הקלדה: סכום | מ- | החלפה | אל-
        _from = Context.Settings.Get(FromKey, "USD");
        _to = Context.Settings.Get(ToKey, "ILS");
        if (!IsCurrency(_from) && UnitConverter.KindOf(_from) == "") _from = "USD";
        if (!Compatible(_from, _to)) _to = DefaultTarget(_from);

        var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 60 });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _amount = Ui.NoDrag(Ui.Input(Context.Settings.Get(AmountKey, "1"), ltr: true));
        _amount.ToolTip = "הקלידו סכום או כמות (אפשר גם \"50$\" או \"10 inch\")";
        _amount.VerticalContentAlignment = VerticalAlignment.Center;
        _amount.TextChanged += (_, _) => { if (!_suppress) { _fromClipboard = false; OnTyped(); } };
        row.Children.Add(_amount);

        _fromChip = PickerChip("ממה להמיר", () => AllOptions(), key => { SetFrom(key); Recalc(); });
        Grid.SetColumn(_fromChip, 1);
        row.Children.Add(_fromChip);

        var swap = Ui.NoDrag(Ui.RoundButton("\uE8AB", "החלפת כיוון", 24, 11));
        swap.Margin = new Thickness(1, 0, 1, 0);
        swap.Click += (_, _) => { (_from, _to) = (_to, _from); SaveChoice(); UpdateChips(); Recalc(); };
        Grid.SetColumn(swap, 2);
        row.Children.Add(swap);

        _toChip = PickerChip("למה להמיר", () => TargetOptions(), key => { _to = key; SaveChoice(); UpdateChips(); Recalc(); });
        Grid.SetColumn(_toChip, 3);
        row.Children.Add(_toChip);
        root.Children.Add(row);

        _source = Ui.Label("", 10.5, Ui.Subtle);
        _source.TextWrapping = TextWrapping.Wrap;
        root.Children.Add(_source);
        _results = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
        root.Children.Add(_results);
        _note = Ui.Label("", 10.5, Ui.Subtle);
        root.Children.Add(Ui.Reveal(_note));

        LoadCachedRates();
        _ = RefreshRatesIfStale();
        UpdateChips();

        // מצב אוטומטי: כל העתקה של כמות או סכום ממלאת את השדות וממירה מיד
        if (Context.HasPermission(GadgetPermissions.Clipboard))
            _watch = ClipboardWatcher.Subscribe(FromClipboard);
        Recalc();
        return root;
    }

    // ===== בחירה =====

    private static bool IsCurrency(string key) => FallbackRates.ContainsKey(key);

    private static bool Compatible(string a, string b) =>
        IsCurrency(a) ? IsCurrency(b) : UnitConverter.KindOf(a) != "" && UnitConverter.KindOf(a) == UnitConverter.KindOf(b);

    private static string DefaultTarget(string from) =>
        IsCurrency(from) ? (from == "ILS" ? "USD" : "ILS") : UnitConverter.DefaultTarget(from);

    private static string ChipText(string key) =>
        IsCurrency(key) ? $"{Symbols[key].Trim()} {key}" : UnitConverter.PickerName(key);

    private static string OptionText(string key) =>
        IsCurrency(key) ? $"{Symbols[key].Trim()} {CurrencyNames[key]}" : UnitConverter.PickerName(key);

    private static List<(string group, string[] keys)> AllOptions()
    {
        var list = new List<(string, string[])> { ("מטבע", CurrencyOrder) };
        list.AddRange(UnitConverter.PickerGroups.Select(g => (g.group, g.items.Select(i => i.key).ToArray())));
        return list;
    }

    private List<(string group, string[] keys)> TargetOptions() =>
        IsCurrency(_from)
            ? [("מטבע", CurrencyOrder)]
            : [("אותו סוג", UnitConverter.SameKind(_from).Select(i => i.key).ToArray())];

    private void SetFrom(string key)
    {
        _from = key;
        if (!Compatible(_from, _to) || _to == _from) _to = DefaultTarget(_from);
        SaveChoice();
        UpdateChips();
    }

    private void SaveChoice()
    {
        Context.Settings.Set(FromKey, _from);
        Context.Settings.Set(ToKey, _to);
    }

    private void UpdateChips()
    {
        ((TextBlock)_fromChip.Content).Text = ChipText(_from) + " ▾";
        ((TextBlock)_toChip.Content).Text = ChipText(_to) + " ▾";
    }

    /// <summary>כפתור גלולה שפותח רשימת בחירה צפה, מחולקת לקבוצות.</summary>
    private static Button PickerChip(string title, Func<List<(string group, string[] keys)>> options, Action<string> onPick)
    {
        var chip = Ui.NoDrag(Ui.Chip(""));
        chip.Padding = new Thickness(6, 3, 6, 3);
        chip.ToolTip = title;
        chip.Click += (_, _) =>
        {
            var popup = new Popup
            {
                PlacementTarget = chip,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
            };
            var list = new StackPanel { FlowDirection = FlowDirection.RightToLeft };
            foreach (var (group, keys) in options())
            {
                var header = Ui.Label(group, 10.5, Ui.Subtle);
                header.Margin = new Thickness(4, 4, 4, 1);
                list.Children.Add(header);
                var wrap = new WrapPanel();
                foreach (var key in keys)
                {
                    var b = Ui.Chip(OptionText(key));
                    var k = key;
                    b.Click += (_, _) => { popup.IsOpen = false; onPick(k); };
                    wrap.Children.Add(b);
                }
                list.Children.Add(wrap);
            }
            var panel = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(6),
                Width = 240,
                BorderThickness = new Thickness(1),
                Child = new ScrollViewer
                {
                    Content = list,
                    MaxHeight = 260,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    PanningMode = PanningMode.VerticalOnly,
                },
            };
            panel.SetResourceReference(Border.BackgroundProperty, "PanelFill");
            panel.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Track);
            panel.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
            popup.Child = panel;
            popup.IsOpen = true;
        };
        return chip;
    }

    // ===== קלט =====

    private void FromClipboard(string text)
    {
        var q = UnitConverter.Parse(text);
        if (q == null) return; // טקסט שאינו כמות: משאירים את ההמרה הקודמת
        var key = q.IsCurrency ? q.Unit : UnitConverter.ToPickerKey(q.Unit);
        if (key == null || (q.IsCurrency && !_rates.ContainsKey(key))) return;
        _suppress = true;
        _amount.Text = UnitConverter.N(q.Value);
        _suppress = false;
        _fromClipboard = true;
        if (key != _from) SetFrom(key);
        Recalc();
    }

    private void OnTyped()
    {
        Context.Settings.Set(AmountKey, _amount.Text);
        // אם הוקלדה גם יחידה ("50$", "10 inch") — בוחרים אותה אוטומטית
        var q = UnitConverter.Parse(_amount.Text);
        if (q != null)
        {
            var key = q.IsCurrency ? q.Unit : UnitConverter.ToPickerKey(q.Unit);
            if (key != null && key != _from && (!q.IsCurrency || _rates.ContainsKey(key))) SetFrom(key);
        }
        Recalc();
    }

    private double? AmountValue()
    {
        var q = UnitConverter.Parse(_amount.Text);
        if (q != null) return q.Value;
        var t = _amount.Text.Trim().Replace(",", "");
        return double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    // ===== חישוב והצגה =====

    private void Recalc()
    {
        _results.Children.Clear();
        _source.Text = _fromClipboard ? "מהלוח" : "";
        if (AmountValue() is not double value)
        {
            _note.Text = "";
            if (_amount.Text.Trim().Length > 0) _source.Text = "הקלידו מספר, למשל 50";
            return;
        }

        var lines = new List<string>();
        if (IsCurrency(_from))
        {
            double Conv(string t) => value / _rates[_from] * _rates[t];
            if (_rates.ContainsKey(_from))
            {
                if (_rates.ContainsKey(_to)) lines.Add(Money(Conv(_to), _to));
                foreach (var t in new[] { "ILS", "USD", "EUR" }.Where(t => t != _from && t != _to && _rates.ContainsKey(t)).Take(2))
                    lines.Add(Money(Conv(t), t));
            }
            _note.Text = _liveRates ? "שערים מעודכנים מהרשת" : "שערים משוערים (אין חיבור לשירות השערים)";
        }
        else
        {
            if (UnitConverter.Convert(value, _from, _to) is double r) lines.Add(UnitText(r, _to));
            foreach (var (k, _) in UnitConverter.SameKind(_from).Where(i => i.key != _from && i.key != _to)
                         .Where(i => UnitConverter.DefaultTarget(_from) == i.key || UnitConverter.DefaultTarget(_to) == i.key).Take(1))
                if (UnitConverter.Convert(value, _from, k) is double r2) lines.Add(UnitText(r2, k));
            _note.Text = "";
        }

        var first = true;
        foreach (var line in lines)
        {
            var tb = Ui.Label(line, first ? 22 : 14, first ? null : Ui.Subtle, first ? FontWeights.SemiBold : FontWeights.Normal, ltr: true);
            tb.HorizontalAlignment = HorizontalAlignment.Right; // ב-RTL: תחילת השורה
            var border = new Border { Child = tb, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "לחצו להעתקה" };
            var copy = line;
            border.MouseLeftButtonUp += (_, _) => ClipboardWatcher.SetText(copy);
            _results.Children.Add(Ui.NoDrag(border));
            first = false;
        }
    }

    private static string UnitText(double v, string key) =>
        key is "C" or "F" ? $"{UnitConverter.N(v)}°{key}" : $"{UnitConverter.N(v)} {UnitConverter.PickerName(key)}";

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

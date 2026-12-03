using System.Media;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Net;

/// <summary>
/// התרעות פיקוד העורף: בודק כל 2 שניות את ההתרעות הפעילות באתר פיקוד העורף.
/// כשיש התרעה באזור שבחרתם (או בכל הארץ), הבועה נצבעת באדום, נשמע צליל וקופץ חלון בולט.
/// חשוב: זה כלי עזר בלבד ולא תחליף לצופר ולאפליקציה הרשמית של פיקוד העורף.
/// </summary>
public sealed class OrefAlertsGadget : GadgetBase
{
    private const string AlertsUrl = "https://www.oref.org.il/WarningMessages/alert/alerts.json";
    private static readonly HttpClient s_http = Create();
    private TextBlock _icon = null!, _title = null!, _sub = null!;
    private TextBox _areas = null!;
    private Border _frame = null!;
    private DispatcherTimer _timer = null!;
    private string _lastId = "";
    private DateTime _lastAlertAt;
    private bool _busy, _failed;
    private Window? _popup;

    private static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        c.DefaultRequestHeaders.Referrer = new Uri("https://www.oref.org.il/");
        c.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        return c;
    }

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _frame = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(6) };
        var inner = new StackPanel();
        _icon = Ui.Label("🛡", 26);
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _title = Ui.Label("", 13.5, null, FontWeights.SemiBold);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _sub = Ui.Label("", 11, Ui.Subtle);
        _sub.HorizontalAlignment = HorizontalAlignment.Center;
        _sub.TextWrapping = TextWrapping.Wrap;
        _sub.TextAlignment = TextAlignment.Center;
        inner.Children.Add(_icon); inner.Children.Add(_title); inner.Children.Add(_sub);
        _frame.Child = inner;
        root.Children.Add(_frame);
        _areas = Ui.NoDrag(Ui.Input(Context.Settings.Get("areas", "")));
        _areas.ToolTip = "ערים/אזורים להתרעה, מופרדים בפסיק (למשל: תל אביב, רמת גן). ריק = כל הארץ";
        _areas.LostFocus += (_, _) => { Context.Settings.Set("areas", _areas.Text.Trim()); Idle(); };
        var areaRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var lbl = Ui.Label("📍", 12);
        DockPanel.SetDock(lbl, Dock.Right);
        areaRow.Children.Add(lbl);
        areaRow.Children.Add(_areas);
        root.Children.Add(Ui.Reveal(areaRow));
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += async (_, _) => await Poll();
        _timer.Start();
        Idle();
        return root;
    }

    private string[] Areas() => _areas.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void Idle()
    {
        if (DateTime.Now - _lastAlertAt < TimeSpan.FromMinutes(1)) return; // משאירים את ההתרעה מוצגת דקה
        _frame.Background = Brushes.Transparent;
        _icon.Text = _failed ? "⚠" : "🛡";
        _title.Text = _failed ? "אין חיבור לפיקוד העורף" : "אין התרעות";
        Ui.Paint(_title, TextBlock.ForegroundProperty, _failed ? Ui.Warn : Ui.Text);
        var a = Areas();
        _sub.Text = (a.Length == 0 ? "מאזין לכל הארץ" : "מאזין ל: " + string.Join(", ", a))
            + (_lastAlertAt == default ? "" : $"\nהתרעה אחרונה: {_lastAlertAt:HH:mm}");
    }

    private async Task Poll()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var bytes = await s_http.GetByteArrayAsync(AlertsUrl);
            _failed = false;
            var text = bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE ? Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2) : Encoding.UTF8.GetString(bytes);
            text = text.Trim('﻿', ' ', '\r', '\n', '\0');
            if (text.Length < 5) { Idle(); return; }
            using var doc = JsonDocument.Parse(text);
            var r = doc.RootElement;
            var id = r.TryGetProperty("id", out var i) ? i.ToString() : text.GetHashCode().ToString();
            var title = r.TryGetProperty("title", out var t) ? t.GetString() ?? "התרעה" : "התרעה";
            var desc = r.TryGetProperty("desc", out var d) ? d.GetString() ?? "" : "";
            var cities = r.TryGetProperty("data", out var arr) && arr.ValueKind == JsonValueKind.Array
                ? arr.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : [];
            var areas = Areas();
            var mine = areas.Length == 0 ? cities : cities.Where(c => areas.Any(a => c.Contains(a) || a.Contains(c))).ToList();
            if (mine.Count == 0) { Idle(); return; }
            Show(title, mine, desc, id != _lastId);
            _lastId = id;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { _failed = true; Idle(); }
        catch (Exception ex) { Context.Log.Info("פיקוד העורף: " + ex.Message); }
        finally { _busy = false; }
    }

    private void Show(string title, List<string> cities, string desc, bool isNew)
    {
        _lastAlertAt = DateTime.Now;
        _frame.Background = new SolidColorBrush(Color.FromArgb(0xC0, 0xC6, 0x28, 0x28));
        _icon.Text = "🚨";
        _title.Text = title;
        Ui.Paint(_title, TextBlock.ForegroundProperty, Brushes.White);
        var list = string.Join(", ", cities.Take(6)) + (cities.Count > 6 ? $" ועוד {cities.Count - 6}" : "");
        _sub.Text = list + (desc.Length > 0 ? "\n" + desc : "");
        if (!isNew) return;
        SystemSounds.Hand.Play();
        Popup(title, list, desc);
    }

    private void Popup(string title, string cities, string desc)
    {
        _popup?.Close();
        var body = new StackPanel { Margin = new Thickness(22, 16, 22, 16), FlowDirection = FlowDirection.RightToLeft };
        body.Children.Add(new TextBlock { Text = "🚨 " + title, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = cities, FontSize = 16, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        if (desc.Length > 0) body.Children.Add(new TextBlock { Text = desc, FontSize = 14, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        var close = new Button { Content = "הבנתי", Padding = new Thickness(18, 4, 18, 4), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        body.Children.Add(close);
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false, SizeToContent = SizeToContent.Height,
            Width = 420, Background = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28)), WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new Border { Child = body },
        };
        close.Click += (_, _) => w.Close();
        w.MouseLeftButtonDown += (_, _) => { try { w.DragMove(); } catch { } };
        w.Closed += (_, _) => { if (_popup == w) _popup = null; };
        _popup = w;
        w.Show();
    }

    public override void Dispose() { _timer?.Stop(); _popup?.Close(); base.Dispose(); }
}

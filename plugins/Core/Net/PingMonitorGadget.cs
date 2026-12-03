using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Net;

/// <summary>
/// ניטור פינג: בודק כל שנייה את זמן התגובה לכתובת (ברירת מחדל 8.8.8.8), עם גרף של הדקה האחרונה
/// ואחוז איבוד חבילות. מעולה לזהות "לאגים" במשחקים ובשיחות וידאו.
/// </summary>
public sealed class PingMonitorGadget : GadgetBase
{
    private readonly Queue<long?> _hist = new();
    private Sparkline _graph = null!;
    private TextBlock _now = null!, _stats = null!;
    private TextBox _host = null!;
    private DispatcherTimer _timer = null!;
    private bool _busy;

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel();
        var top = new DockPanel();
        _now = Ui.Label("—", 20, null, FontWeights.SemiBold, ltr: true);
        DockPanel.SetDock(_now, Dock.Left);
        top.Children.Add(_now);
        _stats = Ui.Label("", 11, Ui.Subtle);
        _stats.HorizontalAlignment = HorizontalAlignment.Right;
        _stats.Margin = new Thickness(0, 0, 6, 0);
        top.Children.Add(_stats);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        _host = Ui.NoDrag(Ui.Input(Context.Settings.Get("host", "8.8.8.8"), ltr: true));
        _host.ToolTip = "כתובת לבדיקה (למשל 8.8.8.8 או google.com)";
        _host.LostFocus += (_, _) => { Context.Settings.Set("host", _host.Text.Trim()); _hist.Clear(); };
        DockPanel.SetDock(_host, Dock.Bottom);
        root.Children.Add(Ui.Reveal(_host));
        _graph = new Sparkline(60) { Min = 0, Margin = new Thickness(0, 4, 0, 4) };
        _graph.AddSeries(Ui.Accent);
        root.Children.Add(_graph);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await Tick();
        _timer.Start();
        return root;
    }

    private async Task Tick()
    {
        if (_busy || Context.IsHostHidden) return;
        _busy = true;
        long? ms = null;
        try
        {
            using var p = new Ping();
            var r = await p.SendPingAsync(_host.Text.Trim(), 2000);
            if (r.Status == IPStatus.Success) ms = r.RoundtripTime;
        }
        catch { }
        _busy = false;
        if (_hist.Count >= 60) _hist.Dequeue();
        _hist.Enqueue(ms);
        _graph.Push(0, ms);
        _now.Text = ms is long v ? $"{v} ms" : "✕ אין תגובה";
        Ui.Paint(_now, TextBlock.ForegroundProperty, ms is null ? Ui.Danger : ms > 150 ? Ui.Warn : Ui.Text);
        var ok = _hist.OfType<long>().ToList();
        var loss = 100.0 * (_hist.Count - ok.Count) / _hist.Count;
        _stats.Text = ok.Count == 0 ? $"איבוד {loss:0}%" : $"ממוצע {ok.Average():0} · מקס׳ {ok.Max()} · איבוד {loss:0}%";
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

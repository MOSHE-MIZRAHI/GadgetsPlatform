using System.Diagnostics;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Time;

/// <summary>
/// טיימר וסטופר: סטופר עם הקפות, וטיימרים במקביל (1/5/10/25 דקות או מספר חופשי).
/// כשטיימר מסתיים נשמע צליל והשורה שלו מהבהבת עד שלוחצים עליה.
/// </summary>
public sealed class TimerGadget : GadgetBase
{
    private sealed class Countdown { public string Label = ""; public DateTime End; public bool Done; }
    private readonly Stopwatch _sw = new();
    private readonly List<TimeSpan> _laps = [];
    private readonly List<Countdown> _timers = [];
    private TextBlock _swText = null!, _lapText = null!;
    private Button _swStart = null!;
    private StackPanel _list = null!;
    private DispatcherTimer _tick = null!;
    private bool _blink;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        // סטופר
        _swText = Ui.Label("00:00.0", 24, null, FontWeights.SemiBold, ltr: true);
        _swText.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_swText);
        var swRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _swStart = Chip("▶ סטופר", () => { if (_sw.IsRunning) _sw.Stop(); else _sw.Start(); Update(); });
        swRow.Children.Add(_swStart);
        swRow.Children.Add(Chip("הקפה", () => { if (_sw.IsRunning) { _laps.Add(_sw.Elapsed); Update(); } }));
        swRow.Children.Add(Chip("⟲", () => { _sw.Reset(); _laps.Clear(); Update(); }));
        root.Children.Add(swRow);
        _lapText = Ui.Label("", 10.5, Ui.Subtle, ltr: true);
        _lapText.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_lapText);

        // טיימרים
        var add = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 2) };
        add.Children.Add(Ui.Label("⏱ ", 13));
        foreach (var m in new[] { 1, 5, 10, 25 }) { var mm = m; add.Children.Add(Chip($"{m}", () => AddTimer(mm))); }
        var custom = Ui.NoDrag(Ui.Input("", ltr: true));
        custom.Width = 40;
        custom.ToolTip = "דקות (Enter)";
        custom.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && double.TryParse(custom.Text, out var v) && v > 0 && v <= 1440) { AddTimer(v); custom.Text = ""; } };
        add.Children.Add(custom);
        root.Children.Add(add);
        _list = new StackPanel();
        root.Children.Add(_list);

        _tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _tick.Tick += (_, _) => Update();
        _tick.Start();
        Update();
        return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly };
    }

    private static Button Chip(string text, Action click)
    {
        var c = Ui.NoDrag(Ui.Chip(text));
        c.Margin = new Thickness(2, 0, 2, 0);
        c.Click += (_, _) => click();
        return c;
    }

    private void AddTimer(double minutes)
    {
        _timers.Add(new Countdown { Label = minutes >= 1 ? $"{minutes:0.#} דק׳" : $"{minutes * 60:0} שנ׳", End = DateTime.Now.AddMinutes(minutes) });
        BuildList();
    }

    private void BuildList()
    {
        _list.Children.Clear();
        foreach (var t in _timers.ToList())
        {
            var row = new DockPanel { Margin = new Thickness(6, 2, 6, 2), Tag = t };
            var x = Chip("✕", () => { _timers.Remove(t); BuildList(); });
            DockPanel.SetDock(x, Dock.Left);
            row.Children.Add(x);
            var left = Ui.Label("", 15, null, FontWeights.SemiBold, ltr: true);
            DockPanel.SetDock(left, Dock.Left);
            row.Children.Add(left);
            row.Children.Add(Ui.Label(t.Label, 12, Ui.Subtle));
            _list.Children.Add(row);
        }
        Update();
    }

    private void Update()
    {
        var e = _sw.Elapsed;
        _swText.Text = e.TotalHours >= 1 ? e.ToString(@"h\:mm\:ss") : e.ToString(@"mm\:ss\.f");
        _swStart.Content = _sw.IsRunning ? "⏸ עצירה" : "▶ סטופר";
        _lapText.Text = string.Join("   ", _laps.TakeLast(3).Select((l, i) => $"#{_laps.Count - Math.Min(3, _laps.Count) + i + 1} {l:mm\\:ss\\.f}"));
        _blink = !_blink;
        foreach (DockPanel row in _list.Children)
        {
            var t = (Countdown)row.Tag;
            var left = t.End - DateTime.Now;
            if (left <= TimeSpan.Zero && !t.Done) { t.Done = true; try { SystemSounds.Exclamation.Play(); } catch { } }
            ((TextBlock)row.Children[1]).Text = t.Done ? "הסתיים!" : left.TotalHours >= 1 ? left.ToString(@"h\:mm\:ss") : left.ToString(@"mm\:ss");
            row.Opacity = t.Done ? (_blink ? 1 : 0.4) : 1;
        }
    }

    public override void Dispose() { _tick?.Stop(); base.Dispose(); }
}

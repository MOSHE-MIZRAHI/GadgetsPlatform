using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.SysTools;

/// <summary>
/// תהליכים כבדים: 5 התוכנות שהכי מעמיסות עכשיו על המעבד או על הזיכרון (מקובץ לפי שם, כך שכל לשוניות
/// הדפדפן נספרות יחד). כפתור ✕ סוגר את התוכנה (שתי לחיצות לאישור).
/// </summary>
public sealed class HeavyProcessesGadget : GadgetBase
{
    private readonly Dictionary<int, TimeSpan> _lastCpu = [];
    private DateTime _lastAt;
    private bool _byRam;
    private string? _armed;
    private DateTime _armedAt;
    private StackPanel _list = null!;
    private Button _mode = null!;
    private DispatcherTimer _timer = null!;
    private bool _busy;

    public override FrameworkElement CreateView()
    {
        _byRam = Context.Settings.Get("byRam", false);
        var root = new DockPanel();
        _mode = Ui.NoDrag(Ui.Chip(""));
        _mode.HorizontalAlignment = HorizontalAlignment.Left;
        _mode.Click += (_, _) => { _byRam = !_byRam; Context.Settings.Set("byRam", _byRam); Sample(); };
        var head = new DockPanel();
        DockPanel.SetDock(_mode, Dock.Left);
        head.Children.Add(_mode);
        head.Children.Add(Ui.Label("🔥 תהליכים כבדים", 12, Ui.Subtle, FontWeights.SemiBold));
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        _list = new StackPanel { Margin = new Thickness(0, 3, 0, 0) };
        root.Children.Add(_list);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => { if (!Context.IsHostHidden) Sample(); };
        _timer.Start();
        Sample();
        return root;
    }

    private record Row(string Name, double Cpu, long Ram);

    private void Sample()
    {
        ((TextBlock)_mode.Content).Text = _byRam ? "לפי זיכרון" : "לפי מעבד";
        if (_busy) return;
        _busy = true;
        var byRam = _byRam;
        Task.Run(() =>
        {
            var now = DateTime.UtcNow;
            var elapsed = (now - _lastAt).TotalMilliseconds * Environment.ProcessorCount;
            var rows = new Dictionary<string, (double cpu, long ram)>();
            var seen = new HashSet<int>();
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    if (p.Id is 0 or 4) continue;
                    double cpu = 0;
                    try
                    {
                        var t = p.TotalProcessorTime;
                        seen.Add(p.Id);
                        if (_lastCpu.TryGetValue(p.Id, out var prev) && elapsed > 0) cpu = (t - prev).TotalMilliseconds / elapsed * 100;
                        _lastCpu[p.Id] = t;
                    }
                    catch { }
                    long ram = 0;
                    try { ram = p.WorkingSet64; } catch { }
                    var r = rows.GetValueOrDefault(p.ProcessName);
                    rows[p.ProcessName] = (r.cpu + cpu, r.ram + ram);
                }
            }
            foreach (var id in _lastCpu.Keys.Where(k => !seen.Contains(k)).ToList()) _lastCpu.Remove(id);
            _lastAt = now;
            return rows.Where(r => r.Key != "Idle").Select(r => new Row(r.Key, r.Value.cpu, r.Value.ram))
                .OrderByDescending(r => byRam ? r.Ram : r.Cpu).Take(5).ToList();
        }).ContinueWith(t => { _busy = false; if (!t.IsFaulted) Show(t.Result); }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void Show(List<Row> rows)
    {
        if (_armed != null && DateTime.UtcNow - _armedAt > TimeSpan.FromSeconds(5)) _armed = null;
        _list.Children.Clear();
        foreach (var r in rows)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var kill = Ui.NoDrag(Ui.Chip(_armed == r.Name ? "סגירה?" : "✕"));
            kill.Padding = new Thickness(5, 0, 5, 0);
            kill.ToolTip = "סגירת " + r.Name;
            if (_armed == r.Name) Ui.Paint((TextBlock)kill.Content, TextBlock.ForegroundProperty, Ui.Danger);
            var name = r.Name;
            kill.Click += (_, _) => Kill(name);
            DockPanel.SetDock(kill, Dock.Left);
            row.Children.Add(Ui.Reveal(kill));
            var val = Ui.Label(_byRam ? Format.Size(r.Ram) : $"{r.Cpu:0.0}%", 11.5, r.Cpu >= 50 && !_byRam ? Ui.Warn : Ui.Subtle, ltr: true);
            val.Width = 62;
            DockPanel.SetDock(val, Dock.Left);
            row.Children.Add(val);
            row.Children.Add(Ui.Label(r.Name, 12));
            _list.Children.Add(row);
        }
    }

    private void Kill(string name)
    {
        if (_armed != name) { _armed = name; _armedAt = DateTime.UtcNow; Sample(); return; }
        _armed = null;
        foreach (var p in Process.GetProcessesByName(name))
            using (p) try { p.Kill(true); } catch (Exception ex) { Context.Log.Info($"סגירת {name}: {ex.Message}"); }
        Sample();
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Time;

/// <summary>
/// כיבוי מתוזמן: בוחרים פעולה (שינה, כיבוי, נעילה) ובעוד כמה דקות. דקה לפני מופיעה אזהרה בבועה,
/// ולחיצה על "ביטול" עוצרת. שימושי למשל כשנרדמים מול סרט.
/// </summary>
public sealed class SleepTimerGadget : GadgetBase
{
    [DllImport("powrprof.dll")] private static extern bool SetSuspendState(bool hibernate, bool force, bool wakeupEventsDisabled);
    private static readonly (string id, string label)[] Actions = [("sleep", "😴 שינה"), ("shutdown", "⏻ כיבוי"), ("lock", "🔒 נעילה")];
    private string _action = "sleep";
    private DateTime? _at;
    private TextBlock _big = null!, _sub = null!;
    private StackPanel _actions = null!;
    private Button _cancel = null!;
    private DispatcherTimer _timer = null!;

    public override FrameworkElement CreateView()
    {
        _action = Context.Settings.Get("action", "sleep");
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        root.Children.Add(_actions);
        _big = Ui.Label("", 26, null, FontWeights.SemiBold, ltr: true);
        _big.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_big);
        _sub = Ui.Label("", 11, Ui.Subtle);
        _sub.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_sub);
        var mins = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var m in new[] { 15, 30, 60, 90, 120 })
        {
            var c = Ui.NoDrag(Ui.Chip(m >= 60 ? $"{m / 60.0:0.#} ש׳" : $"{m} ד׳"));
            c.Margin = new Thickness(2, 0, 2, 0);
            var mm = m;
            c.Click += (_, _) => { _at = DateTime.Now.AddMinutes(mm); Tick(); };
            mins.Children.Add(c);
        }
        root.Children.Add(mins);
        _cancel = Ui.NoDrag(Ui.Chip("✕ ביטול"));
        _cancel.HorizontalAlignment = HorizontalAlignment.Center;
        _cancel.Margin = new Thickness(0, 6, 0, 0);
        _cancel.Click += (_, _) => { _at = null; Tick(); };
        root.Children.Add(_cancel);
        BuildActions();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
        return root;
    }

    private void BuildActions()
    {
        _actions.Children.Clear();
        foreach (var (id, label) in Actions)
        {
            var c = Ui.NoDrag(Ui.Chip(label));
            c.Opacity = _action == id ? 1 : 0.45;
            c.Margin = new Thickness(2, 0, 2, 0);
            var a = id;
            c.Click += (_, _) => { _action = a; Context.Settings.Set("action", a); BuildActions(); Tick(); };
            _actions.Children.Add(c);
        }
    }

    private void Tick()
    {
        var name = Actions.First(a => a.id == _action).label[2..];
        _cancel.Visibility = _at is null ? Visibility.Collapsed : Visibility.Visible;
        if (_at is not DateTime at) { _big.Text = "—"; _sub.Text = $"בחרו בעוד כמה זמן ל{name}"; return; }
        var left = at - DateTime.Now;
        if (left <= TimeSpan.Zero) { _at = null; Run(); Tick(); return; }
        _big.Text = left.TotalHours >= 1 ? left.ToString(@"h\:mm\:ss") : left.ToString(@"mm\:ss");
        _sub.Text = left.TotalSeconds <= 60 ? $"⚠ {name} בעוד פחות מדקה" : $"{name} ב-{at:HH:mm}";
        Ui.Paint(_big, TextBlock.ForegroundProperty, left.TotalSeconds <= 60 ? Ui.Warn : Ui.Text);
    }

    private void Run()
    {
        try
        {
            switch (_action)
            {
                case "shutdown": Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
                case "lock": Native.LockWorkStation(); break;
                default: SetSuspendState(false, false, false); break;
            }
        }
        catch (Exception ex) { Context.Log.Info("כיבוי מתוזמן: " + ex.Message); }
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

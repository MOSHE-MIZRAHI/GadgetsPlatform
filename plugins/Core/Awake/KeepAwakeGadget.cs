using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Awake;

/// <summary>
/// "קפאין": מונע מ-Windows להירדם ולכבות את המסך, ללא הגבלה או לזמן קצוב.
/// משתמש ב-SetThreadExecutionState (אותו מנגנון שנגני וידאו משתמשים בו), בלי להזיז עכבר או ללחוץ מקשים.
/// </summary>
public sealed class KeepAwakeGadget : GadgetBase
{
    private const string DurationKey = "durationMinutes";
    private static readonly (int minutes, string label)[] Presets = [(0, "∞"), (30, "30 ד׳"), (60, "שעה"), (120, "שעתיים")];

    private Button _toggle = null!;
    private TextBlock _status = null!;
    private readonly List<(Button button, int minutes)> _chips = [];
    private DispatcherTimer _timer = null!;
    private int _durationMinutes;
    private DateTime? _until;
    private bool _active;

    public override FrameworkElement CreateView()
    {
        _durationMinutes = Context.Settings.Get(DurationKey, 0);
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        _toggle = Ui.RoundButton("", "הפעלה / כיבוי", 52);
        _toggle.Content = new TextBlock { Text = "☕", FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center };
        _toggle.HorizontalAlignment = HorizontalAlignment.Center;
        _toggle.Click += (_, _) => { if (_active) Stop(); else Start(); };
        root.Children.Add(_toggle);

        _status = Ui.Label("", 11.5, Ui.Subtle);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.Margin = new Thickness(0, 6, 0, 4);
        root.Children.Add(_status);

        var chips = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (minutes, label) in Presets)
        {
            var chip = Ui.Chip(label);
            var m = minutes;
            chip.Click += (_, _) =>
            {
                _durationMinutes = m;
                Context.Settings.Set(DurationKey, m);
                Start(); // בחירת זמן מפעילה מיד
            };
            _chips.Add((chip, minutes));
            chips.Children.Add(chip);
        }
        root.Children.Add(chips);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += (_, _) => Tick();
        UpdateUi();
        return root;
    }

    private void Start()
    {
        // ES_CONTINUOUS: המצב נשאר בתוקף עד שמבטלים אותו (או עד שהתוכנה נסגרת)
        Native.SetThreadExecutionState(Native.ExecutionState.Continuous | Native.ExecutionState.SystemRequired | Native.ExecutionState.DisplayRequired);
        _active = true;
        _until = _durationMinutes > 0 ? DateTime.Now.AddMinutes(_durationMinutes) : null;
        _timer.Start();
        Context.Log.Info(_until is null ? "שומר ער: ללא הגבלה" : $"שומר ער עד {_until:HH:mm}");
        UpdateUi();
    }

    private void Stop()
    {
        Native.SetThreadExecutionState(Native.ExecutionState.Continuous);
        _active = false;
        _until = null;
        _timer.Stop();
        UpdateUi();
    }

    private void Tick()
    {
        if (_until is DateTime t && DateTime.Now >= t) Stop();
        else UpdateUi();
    }

    private void UpdateUi()
    {
        _toggle.Background = _active ? Ui.Warn : null;
        if (!_active) _toggle.ClearValue(Control.BackgroundProperty);
        _status.Text = !_active
            ? "כבוי · המחשב יכול להירדם"
            : _until is DateTime t
                ? $"ער עוד {Remaining(t)}"
                : "ער ללא הגבלה";
        foreach (var (button, minutes) in _chips)
            button.Opacity = minutes == _durationMinutes ? 1.0 : 0.6;
    }

    private static string Remaining(DateTime until)
    {
        var left = until - DateTime.Now;
        if (left.TotalMinutes < 1) return "פחות מדקה";
        return left.TotalHours >= 1 ? $"{(int)left.TotalHours}:{left.Minutes:00} ש׳" : $"{(int)Math.Ceiling(left.TotalMinutes)} ד׳";
    }

    public override void Dispose()
    {
        if (_active) Stop(); // לעולם לא משאירים את המחשב "תקוע" ער אחרי הסרת הבועה
        _timer?.Stop();
        base.Dispose();
    }
}

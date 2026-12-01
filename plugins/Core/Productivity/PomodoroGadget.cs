using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Productivity;

/// <summary>
/// טיימר פומודורו: טבעת שמתמלאת עם הזמן. לחיצה על הטבעת מתחילה/עוצרת,
/// וכשהבועה ערה מופיעים איפוס ובחירת משך (25/5, 50/10, 15/3).
/// בסוף שלב נשמע צליל, והטיימר עובר לשלב הבא (עבודה ↔ הפסקה).
/// </summary>
public sealed class PomodoroGadget : GadgetBase, IHasGadgetOptions
{
    private static readonly (int work, int rest)[] Presets = [(25, 5), (50, 10), (15, 3)];
    private const string PresetKey = "preset";
    private const string AutoKey = "autoStart";
    private const string SoundKey = "sound";

    private Ring _ring = null!;
    private TextBlock _status = null!;
    private readonly List<Button> _chips = [];
    private DispatcherTimer _timer = null!;
    private int _preset;
    private bool _isBreak, _running;
    private TimeSpan _remaining;
    private DateTime _endsAt;
    private int _completed;

    public IReadOnlyList<GadgetToggleOption> Options { get; } =
    [
        new(AutoKey, "התחלה אוטומטית של השלב הבא"),
        new(SoundKey, "צליל בסוף כל שלב", true),
    ];

    public void OnOptionChanged(string key, bool value) { }

    private TimeSpan PhaseLength => TimeSpan.FromMinutes(_isBreak ? Presets[_preset].rest : Presets[_preset].work);

    public override FrameworkElement CreateView()
    {
        _preset = Math.Clamp(Context.Settings.Get(PresetKey, 0), 0, Presets.Length - 1);
        _remaining = PhaseLength;

        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _ring = new Ring { Width = 104, Height = 104, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "התחלה / עצירה", CenterScale = 0.22 };
        _ring.MouseLeftButtonUp += (_, _) => { if (_running) Pause(); else Start(); };
        root.Children.Add(Ui.NoDrag(_ring));

        _status = Ui.Label("", 11.5, Ui.Subtle);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.Margin = new Thickness(0, 4, 0, 2);
        root.Children.Add(_status);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var reset = Ui.Chip("איפוס");
        reset.Click += (_, _) => Reset();
        controls.Children.Add(reset);
        for (var i = 0; i < Presets.Length; i++)
        {
            var idx = i;
            var chip = Ui.Chip($"{Presets[i].work}/{Presets[i].rest}");
            chip.ToolTip = $"{Presets[i].work} דקות עבודה, {Presets[i].rest} דקות הפסקה";
            chip.Click += (_, _) => { _preset = idx; Context.Settings.Set(PresetKey, idx); Reset(); };
            _chips.Add(chip);
            controls.Children.Add(chip);
        }
        root.Children.Add(Ui.Reveal(controls));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        Render();
        return root;
    }

    private void Start()
    {
        _running = true;
        _endsAt = DateTime.UtcNow + _remaining;
        _timer.Start();
        Render();
    }

    private void Pause()
    {
        _running = false;
        _remaining = _endsAt - DateTime.UtcNow;
        _timer.Stop();
        Render();
    }

    private void Reset()
    {
        _timer.Stop();
        _running = false;
        _isBreak = false;
        _remaining = PhaseLength;
        Render();
    }

    private void Tick()
    {
        _remaining = _endsAt - DateTime.UtcNow;
        if (_remaining <= TimeSpan.Zero)
        {
            if (!_isBreak) _completed++;
            if (Context.Settings.Get(SoundKey, true)) SystemSounds.Asterisk.Play();
            _isBreak = !_isBreak;
            _remaining = PhaseLength;
            _timer.Stop();
            _running = false;
            if (Context.Settings.Get(AutoKey, false)) { Start(); return; }
        }
        Render();
    }

    private void Render()
    {
        var total = PhaseLength.TotalSeconds;
        var left = Math.Max(0, _remaining.TotalSeconds);
        _ring.Value = 100 * (total - left) / total;
        _ring.CenterText = $"{(int)left / 60:00}:{(int)left % 60:00}";
        _ring.SubText = _isBreak ? "הפסקה" : "עבודה";
        _ring.ArcBrush = _isBreak ? Ui.Good : _running ? null : Ui.Warn;
        _status.Text = (_running ? "רץ" : left < total ? "מושהה" : "לחצו על הטבעת להתחלה")
                       + (_completed > 0 ? $" · {_completed} 🍅" : "");
        for (var i = 0; i < _chips.Count; i++) _chips[i].Opacity = i == _preset ? 1 : 0.6;
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

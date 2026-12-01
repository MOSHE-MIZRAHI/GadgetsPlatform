using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Display;

/// <summary>
/// בהירות מסך אוניברסלית: מחוון אחד שמשנה את המסך המובנה ואת המסכים החיצוניים יחד.
/// השינוי נשלח רק אחרי שהמחוון נעצר לרגע (debounce), כי DDC/CI איטי.
/// </summary>
public sealed class BrightnessGadget : GadgetBase
{
    private Slider _slider = null!;
    private TextBlock _value = null!;
    private TextBlock _monitors = null!;
    private DispatcherTimer _debounce = null!;
    private bool _updating;
    private DateTime _lastRead = DateTime.MinValue;
    private int _pendingLevel = -1;
    private Task _worker = Task.CompletedTask;
    private bool _disposed;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };

        var header = new DockPanel();
        _value = Ui.Label("…", 12.5, ltr: true);
        DockPanel.SetDock(_value, Dock.Right); // צד שמאל ב-RTL
        header.Children.Add(_value);
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(Ui.Glyph(Ui.IcoBrightness, 15));
        var t = Ui.Label("בהירות", 12.5, weight: FontWeights.SemiBold);
        t.Margin = new Thickness(0, 0, 6, 0);
        title.Children.Add(t);
        header.Children.Add(title);
        root.Children.Add(header);

        _slider = Ui.Slider();
        _slider.FlowDirection = FlowDirection.LeftToRight;
        _slider.Margin = new Thickness(0, 6, 0, 2);
        _slider.IsEnabled = false;
        _slider.ValueChanged += (_, e) =>
        {
            _value.Text = $"{e.NewValue:0}%";
            if (_updating) return;
            _pendingLevel = (int)Math.Round(e.NewValue);
            _debounce.Stop();
            _debounce.Start();
        };
        root.Children.Add(_slider);

        _monitors = Ui.Label("מחפש מסכים…", 10.5, Ui.Subtle);
        root.Children.Add(_monitors);

        root.MouseWheel += (_, e) => { if (_slider.IsEnabled) _slider.Value = Math.Clamp(_slider.Value + Math.Sign(e.Delta) * 5, 0, 100); e.Handled = true; };

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); ApplyPending(); };

        ReadAsync();
        return root;
    }

    private void ReadAsync()
    {
        _lastRead = DateTime.Now;
        Task.Run(BrightnessControl.Read).ContinueWith(t =>
        {
            if (_disposed) return;
            if (t.IsFaulted) { _monitors.Text = "קריאת הבהירות נכשלה"; Context.Log.Error("קריאת בהירות נכשלה", t.Exception); return; }
            var snap = t.Result;
            if (snap.Level is int lvl)
            {
                _updating = true;
                _slider.Value = lvl;
                _value.Text = $"{lvl}%";
                _updating = false;
                _slider.IsEnabled = true;
            }
            else _value.Text = "—";
            _monitors.Text = Describe(snap);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static string Describe(BrightnessControl.Snapshot s)
    {
        if (s.InternalCount + s.ExternalCount == 0)
            return "אין מסך שתומך בשליטה (במסך חיצוני: להפעיל DDC/CI בתפריט שלו)";
        var parts = new List<string>();
        if (s.InternalCount > 0) parts.Add("מסך מובנה");
        if (s.ExternalCount == 1) parts.Add("מסך חיצוני");
        else if (s.ExternalCount > 1) parts.Add($"{s.ExternalCount} מסכים חיצוניים");
        return string.Join(" + ", parts);
    }

    /// <summary>שולח לחוט רקע רק את הערך האחרון, ולא כל ערך ביניים בזמן גרירה.</summary>
    private void ApplyPending()
    {
        if (_pendingLevel < 0) return;
        _worker = _worker.ContinueWith(_ =>
        {
            var level = Interlocked.Exchange(ref _pendingLevel, -1);
            if (level >= 0) BrightnessControl.Set(level);
        }, TaskScheduler.Default);
    }

    // בכל התעוררות מרעננים (אם עברו 20 שניות), כי מקשי הבהירות של המחשב יכולים לשנות את הערך
    public override void OnActivated()
    {
        if (DateTime.Now - _lastRead > TimeSpan.FromSeconds(20)) ReadAsync();
    }

    public override void Dispose()
    {
        _disposed = true;
        _debounce?.Stop();
        base.Dispose();
    }
}

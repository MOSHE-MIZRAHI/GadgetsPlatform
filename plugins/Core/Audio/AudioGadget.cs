using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Audio;

/// <summary>
/// התקן שמע ועוצמה: מציג את התקן הפלט הנוכחי (אוזניות/רמקולים),
/// לחיצה על השם עוברת להתקן הבא, ומחוון לעוצמה הראשית עם כפתור השתקה.
/// </summary>
public sealed class AudioGadget : GadgetBase
{
    private TextBlock _deviceGlyph = null!;
    private TextBlock _deviceName = null!;
    private TextBlock _volumeText = null!;
    private Slider _slider = null!;
    private Button _mute = null!;
    private DispatcherTimer _poll = null!;
    private bool _updating;
    private bool _dragging;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };

        // התקן: לחיצה מחליפה
        var deviceButton = Ui.Chip("");
        var deviceRow = new StackPanel { Orientation = Orientation.Horizontal };
        _deviceGlyph = Ui.Glyph(Ui.IcoSpeaker, 15);
        _deviceName = Ui.Label("", 12.5, weight: FontWeights.SemiBold);
        _deviceName.MaxWidth = 170;
        _deviceName.Margin = new Thickness(0, 0, 8, 0);
        deviceRow.Children.Add(_deviceGlyph);
        deviceRow.Children.Add(_deviceName);
        deviceButton.Content = deviceRow;
        deviceButton.ToolTip = "לחיצה: מעבר להתקן הפלט הבא";
        deviceButton.HorizontalAlignment = HorizontalAlignment.Center;
        deviceButton.Padding = new Thickness(10, 5, 10, 5);
        deviceButton.Click += (_, _) => NextDevice();
        root.Children.Add(deviceButton);

        // עוצמה
        var volRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        _mute = Ui.RoundButton(Ui.IcoSpeaker, "השתקה", 28, 12);
        _mute.Click += (_, _) => ToggleMute();
        DockPanel.SetDock(_mute, Dock.Left);
        _volumeText = Ui.Label("", 11.5, Ui.Subtle, ltr: true);
        _volumeText.Width = 34;
        _volumeText.TextAlignment = TextAlignment.Center;
        DockPanel.SetDock(_volumeText, Dock.Right);
        volRow.Children.Add(_mute);
        volRow.Children.Add(_volumeText);
        _slider = Ui.Slider();
        _slider.FlowDirection = FlowDirection.LeftToRight; // עוצמה עולה משמאל לימין, כמו ב-Windows
        _slider.VerticalAlignment = VerticalAlignment.Center;
        _slider.ValueChanged += (_, e) =>
        {
            _volumeText.Text = $"{e.NewValue:0}";
            if (!_updating) CoreAudio.SetVolume(CoreAudio.Flow.Render, (float)(e.NewValue / 100));
        };
        _slider.PreviewMouseDown += (_, _) => _dragging = true;
        _slider.PreviewMouseUp += (_, _) => _dragging = false;
        _slider.PreviewTouchDown += (_, _) => _dragging = true;
        _slider.PreviewTouchUp += (_, _) => _dragging = false;
        volRow.Children.Add(_slider);
        root.Children.Add(volRow);

        // גלגלת העכבר מעל הבועה משנה עוצמה בקפיצות של 2
        root.MouseWheel += (_, e) => { _slider.Value = Math.Clamp(_slider.Value + Math.Sign(e.Delta) * 2, 0, 100); e.Handled = true; };

        // רענון כל 1.5 שניות: שינוי עוצמה או התקן מחוץ לגאדג'ט
        _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1500) };
        _poll.Tick += (_, _) => { if (!_dragging) Refresh(); };
        _poll.Start();
        Refresh();
        return root;
    }

    private void Refresh()
    {
        try
        {
            var dev = CoreAudio.GetDefault(CoreAudio.Flow.Render);
            _deviceName.Text = dev?.Name ?? "אין התקן פלט";
            _deviceGlyph.Text = dev?.IsHeadphones == true ? Ui.IcoHeadphones : Ui.IcoSpeaker;

            var muted = CoreAudio.GetMute(CoreAudio.Flow.Render) == true;
            ((TextBlock)_mute.Content).Text = muted ? Ui.IcoMute : Ui.IcoSpeaker;
            _mute.Background = muted ? Ui.Danger : null;
            if (!muted) _mute.ClearValue(Control.BackgroundProperty);

            _updating = true;
            _slider.Value = Math.Round((CoreAudio.GetVolume(CoreAudio.Flow.Render) ?? 0) * 100);
            _volumeText.Text = $"{_slider.Value:0}";
            _updating = false;
        }
        catch (Exception ex)
        {
            _updating = false;
            Context.Log.Warn($"קריאת מצב השמע נכשלה: {ex.Message}");
        }
    }

    /// <summary>מעבר להתקן הפלט הפעיל הבא ברשימה.</summary>
    private void NextDevice()
    {
        try
        {
            var all = CoreAudio.ListDevices(CoreAudio.Flow.Render);
            if (all.Count < 2) return;
            var cur = CoreAudio.GetDefault(CoreAudio.Flow.Render);
            var idx = all.FindIndex(d => d.Id == cur?.Id);
            var next = all[(idx + 1) % all.Count];
            if (!CoreAudio.SetDefault(next.Id)) Context.Log.Warn($"החלפת התקן ל-{next.Name} נכשלה");
        }
        catch (Exception ex)
        {
            Context.Log.Error("החלפת התקן שמע נכשלה", ex);
        }
        Refresh();
    }

    private void ToggleMute()
    {
        CoreAudio.SetMute(CoreAudio.Flow.Render, CoreAudio.GetMute(CoreAudio.Flow.Render) != true);
        Refresh();
    }

    public override void Dispose()
    {
        _poll?.Stop();
        base.Dispose();
    }
}

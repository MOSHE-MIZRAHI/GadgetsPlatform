using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Power;

/// <summary>
/// מחליף מצב צריכת חשמל: מציג את המצב ואת מקור החשמל (חשמל/סוללה),
/// ולחיצה על אחד המצבים מחילה אותו על המקור הנוכחי בלבד (ב-Windows 11).
/// </summary>
public sealed class PowerModeGadget : GadgetBase
{
    private TextBlock _modeText = null!;
    private TextBlock _sourceGlyph = null!;
    private TextBlock _sourceText = null!;
    private TextBlock _pctText = null!;
    private readonly Dictionary<PowerMode, RadioButton> _buttons = [];
    private DispatcherTimer _poll = null!;
    private bool _updating;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 2, 8, 2) };

        // מקור חשמל
        var source = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _sourceGlyph = Ui.Glyph(Ui.IcoPlug, 13, Ui.Subtle);
        _sourceText = Ui.Label("", 11.5, Ui.Subtle);
        _sourceText.Margin = new Thickness(0, 0, 6, 0);
        source.Children.Add(_sourceGlyph);
        source.Children.Add(_sourceText);
        root.Children.Add(source);

        // אחוז הסוללה בגדול (מוסתר במחשב בלי סוללה)
        _pctText = Ui.Label("", 26, weight: FontWeights.Bold, ltr: true);
        _pctText.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_pctText);

        _modeText = Ui.Label("", 15, weight: FontWeights.SemiBold);
        _modeText.HorizontalAlignment = HorizontalAlignment.Center;
        _modeText.Margin = new Thickness(0, 2, 0, 8);
        root.Children.Add(_modeText);

        var pills = new UniformGrid { Columns = 3 };
        foreach (var mode in new[] { PowerMode.Saver, PowerMode.Balanced, PowerMode.Performance })
        {
            var rb = new RadioButton { Content = PowerModes.Name(mode), GroupName = "pm-" + Context.InstanceId };
            if (Ui.HostStyle("BubblePill") is Style st) rb.Style = st;
            var m = mode;
            rb.Checked += (_, _) => { if (!_updating) Apply(m); };
            _buttons[mode] = rb;
            pills.Children.Add(rb);
        }
        root.Children.Add(pills);

        // בדיקה כל 3 שניות: מקור חשמל או שינוי מצב מחוץ לגאדג'ט (פעולה זולה מאוד)
        _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        _poll.Tick += (_, _) => Refresh();
        _poll.Start();
        Refresh();
        return root;
    }

    private void Apply(PowerMode mode)
    {
        var how = PowerModes.Apply(mode);
        Context.Log.Info($"מצב חשמל → {mode} ({how})");
        Refresh();
    }

    private void Refresh()
    {
        var (onAc, pct) = PowerModes.Source();
        _sourceGlyph.Text = onAc ? Ui.IcoPlug : Ui.IcoBattery;
        _sourceText.Text = onAc ? "מחובר לחשמל" : "על סוללה";
        _pctText.Text = pct is int p1 ? $"{p1}%" : "";
        _pctText.Visibility = pct is null ? Visibility.Collapsed : Visibility.Visible;
        Ui.Paint(_pctText, TextBlock.ForegroundProperty, pct is int p2 && p2 <= 15 && !onAc ? Ui.Warn : Ui.Text);

        var mode = PowerModes.Current();
        _modeText.Text = PowerModes.Name(mode);
        _updating = true;
        _buttons[mode].IsChecked = true;
        _updating = false;
    }

    public override void Dispose()
    {
        _poll?.Stop();
        base.Dispose();
    }
}

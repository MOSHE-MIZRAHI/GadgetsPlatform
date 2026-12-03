using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Gadgets.Sdk.Services;

namespace Gadgets.Plugins.Core.Desk;

/// <summary>
/// מצב ריכוז: סשן עבודה מתוזמן שמנקה את המסך. מסתיר את שאר הבועות ואת אייקוני שולחן העבודה,
/// ובסוף הזמן מחזיר הכל ומשמיע צליל. כפתור נוסף פותח את "נא לא להפריע" של Windows.
/// </summary>
public sealed class FocusModeGadget : GadgetBase
{
    private DateTime? _end;
    private TextBlock _big = null!, _sub = null!;
    private StackPanel _pick = null!;
    private Button _stop = null!;
    private DispatcherTimer _timer = null!;
    private bool _iconsWereVisible;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _big = Ui.Label("🎯", 24, null, FontWeights.SemiBold, ltr: true);
        _big.HorizontalAlignment = HorizontalAlignment.Center;
        _sub = Ui.Label("", 11, Ui.Subtle);
        _sub.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_big); root.Children.Add(_sub);
        _pick = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var m in new[] { 25, 45, 60, 90 })
        {
            var c = Ui.NoDrag(Ui.Chip($"{m} ד׳"));
            var mm = m;
            c.Click += (_, _) => Start(mm);
            _pick.Children.Add(c);
        }
        root.Children.Add(_pick);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _stop = Ui.NoDrag(Ui.Chip("■ סיום"));
        _stop.Click += (_, _) => Stop(false);
        var dnd = Ui.NoDrag(Ui.Chip("🔕 נא לא להפריע"));
        dnd.ToolTip = "פותח את הגדרות ההתראות של Windows";
        dnd.Click += (_, _) => DeskNative.Shell(Environment.OSVersion.Version.Build >= 22000 ? "ms-settings:notifications" : "ms-settings:quiethours");
        bar.Children.Add(_stop); bar.Children.Add(Ui.Reveal(dnd));
        root.Children.Add(bar);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        Tick();
        return root;
    }

    private void Start(int minutes)
    {
        _end = DateTime.Now.AddMinutes(minutes);
        _iconsWereVisible = DeskNative.DesktopIconsVisible();
        DeskNative.SetDesktopIcons(false);
        Context.GetService<IBubblesService>()?.HideOthers(Context.InstanceId);
        _timer.Start();
        Tick();
    }

    private void Stop(bool finished)
    {
        if (_end is null) return;
        _end = null;
        _timer.Stop();
        if (_iconsWereVisible) DeskNative.SetDesktopIcons(true);
        Context.GetService<IBubblesService>()?.HideOthers(null);
        if (finished) { SystemSounds.Asterisk.Play(); _sub.Text = "✓ כל הכבוד, הסשן הסתיים"; _big.Text = "🎉"; return; }
        Tick();
    }

    private void Tick()
    {
        var on = _end is not null;
        _pick.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        _stop.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (_end is not DateTime end) { _big.Text = "🎯"; _sub.Text = "סשן ריכוז: מסתיר בועות ואייקונים"; return; }
        var left = end - DateTime.Now;
        if (left <= TimeSpan.Zero) { Stop(true); return; }
        _big.Text = left.ToString(left.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");
        _sub.Text = $"בריכוז עד {end:HH:mm}";
    }

    public override void Dispose() { Stop(false); _timer?.Stop(); base.Dispose(); }
}

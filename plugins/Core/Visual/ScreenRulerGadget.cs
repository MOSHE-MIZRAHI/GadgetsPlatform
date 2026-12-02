using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.VisualTools;

/// <summary>
/// סרגל מסך: מציג בזמן אמת את המרחק בפיקסלים מקצה הבועה לסמן העכבר (רוחב × גובה).
/// "מדידה בין 2 נקודות": לוחצים על נקודה ראשונה ושנייה במסך, ומקבלים רוחב, גובה ומרחק באלכסון.
/// </summary>
public sealed class ScreenRulerGadget : GadgetBase
{
    private TextBlock _big = null!, _sub = null!;
    private Button _measure = null!;
    private DispatcherTimer _timer = null!;
    private ScreenTools.POINT? _first;
    private bool _measuring, _sawUp;
    private string? _result;
    private DateTime _resultAt;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _big = Ui.Label("", 22, null, FontWeights.SemiBold, ltr: true);
        _big.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_big);
        _sub = Ui.Label("", 11, Ui.Subtle);
        _sub.HorizontalAlignment = HorizontalAlignment.Center;
        _sub.TextWrapping = TextWrapping.Wrap;
        _sub.TextAlignment = TextAlignment.Center;
        root.Children.Add(_sub);
        _measure = Ui.NoDrag(Ui.Chip("📏 מדידה בין 2 נקודות"));
        _measure.HorizontalAlignment = HorizontalAlignment.Center;
        _measure.Margin = new Thickness(0, 6, 0, 0);
        _measure.Click += (_, _) => { _measuring = true; _sawUp = false; _first = null; _result = null; };
        root.Children.Add(_measure);
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        return root;
    }

    private void Tick()
    {
        if (Context.IsHostHidden) return;
        var p = ScreenTools.Cursor();
        if (_measuring) { Measure(p); return; }
        if (_result != null && DateTime.Now - _resultAt < TimeSpan.FromSeconds(10)) return; // התוצאה נשארת 10 שניות
        _result = null;
        if (ScreenTools.HostRect(_big) is not { } r) return;
        // המרחק מהקצה הקרוב של הבועה (0 אם הסמן בתוך הטווח באותו ציר)
        var dx = p.X < r.Left ? r.Left - p.X : p.X >= r.Right ? p.X - r.Right : 0;
        var dy = p.Y < r.Top ? r.Top - p.Y : p.Y >= r.Bottom ? p.Y - r.Bottom : 0;
        _big.Text = $"{dx} × {dy} px";
        _sub.Text = $"מהבועה לסמן · הסמן ב-{p.X},{p.Y}";
    }

    private void Measure(ScreenTools.POINT p)
    {
        if (ScreenTools.IsDown(ScreenTools.VK_ESCAPE)) { _measuring = false; _first = null; return; }
        if (_first is { } a)
        {
            int w = Math.Abs(p.X - a.X) + 1, h = Math.Abs(p.Y - a.Y) + 1;
            _big.Text = $"{w} × {h} px";
            _sub.Text = $"אלכסון {Math.Sqrt((w - 1) * (w - 1) + (h - 1) * (h - 1)):0} px · לחצו על הנקודה השנייה";
        }
        else
        {
            _big.Text = $"{p.X}, {p.Y}";
            _sub.Text = "לחצו על הנקודה הראשונה במסך (Esc לביטול)";
        }
        var down = ScreenTools.IsDown(ScreenTools.VK_LBUTTON);
        if (!down) { _sawUp = true; return; }
        if (!_sawUp) return;
        _sawUp = false;
        if (_first is null) { _first = p; return; }
        _measuring = false;
        _result = _big.Text;
        _resultAt = DateTime.Now;
        _sub.Text = _sub.Text.Replace(" · לחצו על הנקודה השנייה", "") + " · הועתק ללוח";
        ClipboardWatcher.SetText(_result.Replace(" px", "").Replace(" × ", "x"));
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

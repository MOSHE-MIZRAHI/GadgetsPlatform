using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.VisualTools;

/// <summary>
/// סרגל מסך בשלושה מצבים:
/// "קצה הבועה": המרחק בזמן אמת מקצה הבועה לסמן העכבר.
/// "קו": לוחצים על נקודה ראשונה, קו גלוי עם מידות עוקב אחרי הסמן, ולחיצה שנייה מסיימת.
/// "מלבן": גוררים מלבן על המסך ורואים רוחב, גובה ושטח.
/// התוצאה מוצגת בבועה ומועתקת ללוח. Esc מבטל.
/// </summary>
public sealed class ScreenRulerGadget : GadgetBase
{
    private static readonly (string id, string label)[] Modes = [("edge", "קצה הבועה"), ("line", "קו"), ("box", "מלבן")];
    private TextBlock _big = null!, _sub = null!;
    private StackPanel _modes = null!;
    private Button _measure = null!;
    private DispatcherTimer _timer = null!;
    private string _mode = "edge";
    private string? _result;
    private DateTime _resultAt;
    private MeasureOverlay? _overlay;

    public override FrameworkElement CreateView()
    {
        _mode = Context.Settings.Get("mode", "edge");
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _modes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
        root.Children.Add(_modes);
        _big = Ui.Label("", 22, null, FontWeights.SemiBold, ltr: true);
        _big.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_big);
        _sub = Ui.Label("", 11, Ui.Subtle);
        _sub.HorizontalAlignment = HorizontalAlignment.Center;
        _sub.TextWrapping = TextWrapping.Wrap;
        _sub.TextAlignment = TextAlignment.Center;
        root.Children.Add(_sub);
        _measure = Ui.NoDrag(Ui.Chip("📏 התחלת מדידה"));
        _measure.HorizontalAlignment = HorizontalAlignment.Center;
        _measure.Margin = new Thickness(0, 6, 0, 0);
        _measure.Click += (_, _) => StartOverlay();
        root.Children.Add(_measure);
        BuildModes();
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        return root;
    }

    private void BuildModes()
    {
        _modes.Children.Clear();
        foreach (var (id, label) in Modes)
        {
            var chip = Ui.NoDrag(Ui.Chip(label));
            chip.Opacity = _mode == id ? 1 : 0.45;
            chip.Margin = new Thickness(2, 0, 2, 0);
            var m = id;
            chip.Click += (_, _) =>
            {
                _mode = m; Context.Settings.Set("mode", m); _result = null; BuildModes();
                if (m != "edge") StartOverlay();
            };
            _modes.Children.Add(chip);
        }
        _measure.Visibility = _mode == "edge" ? Visibility.Collapsed : Visibility.Visible;
        if (_mode != "edge" && _result is null)
        {
            _big.Text = "—";
            _sub.Text = _mode == "line" ? "לחצו \"התחלת מדידה\" ואז על שתי נקודות במסך" : "לחצו \"התחלת מדידה\" וגררו מלבן על המסך";
        }
    }

    private void StartOverlay()
    {
        _overlay?.Close();
        _overlay = new MeasureOverlay(_mode == "box");
        _overlay.Done += (big, sub) =>
        {
            _result = big;
            _resultAt = DateTime.Now;
            _big.Text = big;
            _sub.Text = sub + " · הועתק ללוח";
            ClipboardWatcher.SetText(big.Replace(" px", "").Replace(" × ", "x"));
        };
        _overlay.Closed += (_, _) => _overlay = null;
        _overlay.Show();
    }

    private void Tick()
    {
        if (Context.IsHostHidden || _mode != "edge") return;
        if (_result != null && DateTime.Now - _resultAt < TimeSpan.FromSeconds(10)) return;
        _result = null;
        var p = ScreenTools.Cursor();
        if (ScreenTools.HostRect(_big) is not { } r) return;
        // המרחק מהקצה הקרוב של הבועה (0 אם הסמן בתוך הטווח באותו ציר)
        var dx = p.X < r.Left ? r.Left - p.X : p.X >= r.Right ? p.X - r.Right : 0;
        var dy = p.Y < r.Top ? r.Top - p.Y : p.Y >= r.Bottom ? p.Y - r.Bottom : 0;
        _big.Text = $"{dx} × {dy} px";
        _sub.Text = $"מהבועה לסמן · אלכסון {Math.Sqrt(dx * dx + dy * dy):0} px";
    }

    public override void Dispose()
    {
        _timer?.Stop();
        _overlay?.Close();
        base.Dispose();
    }

    /// <summary>
    /// שכבה שקופה על כל המסכים: מציירת קו או מלבן גלויים עם תווית מידות שעוקבת אחרי הסמן.
    /// המידות מחושבות בפיקסלים פיזיים (PointToScreen), כך שהן נכונות גם בהגדלת תצוגה.
    /// </summary>
    private sealed class MeasureOverlay : Window
    {
        public event Action<string, string>? Done;
        private readonly bool _box;
        private readonly Canvas _canvas = new() { Background = new SolidColorBrush(Color.FromArgb(0x18, 0, 0, 0)) };
        private readonly Line _line = new() { Stroke = Brushes.DeepSkyBlue, StrokeThickness = 2, Visibility = Visibility.Collapsed };
        private readonly Line _guide = new() { Stroke = Brushes.White, StrokeThickness = 1, StrokeDashArray = [4, 3], Visibility = Visibility.Collapsed };
        private readonly Rectangle _rect = new() { Stroke = Brushes.DeepSkyBlue, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(0x26, 0x6E, 0xC6, 0xFF)), Visibility = Visibility.Collapsed };
        private readonly Ellipse _dot = new() { Width = 8, Height = 8, Fill = Brushes.DeepSkyBlue, Visibility = Visibility.Collapsed };
        private readonly Border _tag;
        private readonly TextBlock _tagText = new() { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold, FlowDirection = FlowDirection.LeftToRight };
        private Point? _start;
        private bool _dragging;

        public MeasureOverlay(bool box)
        {
            _box = box;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
            _tag = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x20, 0x20, 0x24)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 4, 8, 4),
                Child = _tagText,
                IsHitTestVisible = false,
            };
            _tagText.Text = box ? "גררו מלבן · Esc לביטול" : "לחצו על הנקודה הראשונה · Esc לביטול";
            _tagText.FlowDirection = FlowDirection.RightToLeft;
            foreach (UIElement e in new UIElement[] { _rect, _guide, _line, _dot, _tag }) { e.IsHitTestVisible = false; _canvas.Children.Add(e); }
            Content = _canvas;
            KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
            MouseLeftButtonDown += (_, e) => Down(e.GetPosition(this));
            MouseMove += (_, e) => Move(e.GetPosition(this));
            MouseLeftButtonUp += (_, e) => { if (_box && _dragging) Finish(e.GetPosition(this)); };
            Loaded += (_, _) => { Activate(); Focus(); };
        }

        private void Down(Point p)
        {
            if (_box) { _start = p; _dragging = true; CaptureMouse(); Move(p); return; }
            if (_start is null)
            {
                _start = p;
                Canvas.SetLeft(_dot, p.X - 4); Canvas.SetTop(_dot, p.Y - 4);
                _dot.Visibility = _line.Visibility = _guide.Visibility = Visibility.Visible;
                Move(p);
            }
            else Finish(p);
        }

        private void Move(Point p)
        {
            Canvas.SetLeft(_tag, p.X + 16);
            Canvas.SetTop(_tag, p.Y + 18);
            if (_start is not Point s) return;
            var (w, h, d) = Measure(s, p);
            _tagText.FlowDirection = FlowDirection.LeftToRight;
            if (_box)
            {
                Canvas.SetLeft(_rect, Math.Min(s.X, p.X)); Canvas.SetTop(_rect, Math.Min(s.Y, p.Y));
                _rect.Width = Math.Abs(p.X - s.X); _rect.Height = Math.Abs(p.Y - s.Y);
                _rect.Visibility = Visibility.Visible;
                _tagText.Text = $"{w} × {h} px   ({(long)w * h:N0} px²)";
            }
            else
            {
                _line.X1 = s.X; _line.Y1 = s.Y; _line.X2 = p.X; _line.Y2 = p.Y;
                // קווי עזר: הרוחב והגובה בקו מקווקו
                _guide.X1 = s.X; _guide.Y1 = s.Y; _guide.X2 = p.X; _guide.Y2 = s.Y;
                _tagText.Text = $"{w} × {h} px   ↘ {d:0} px";
            }
        }

        private (int w, int h, double d) Measure(Point a, Point b)
        {
            var pa = PointToScreen(a);
            var pb = PointToScreen(b);
            int w = (int)Math.Round(Math.Abs(pb.X - pa.X)), h = (int)Math.Round(Math.Abs(pb.Y - pa.Y));
            return (w, h, Math.Sqrt((double)w * w + (double)h * h));
        }

        private void Finish(Point p)
        {
            if (_start is not Point s) return;
            if (IsMouseCaptured) ReleaseMouseCapture();
            var (w, h, d) = Measure(s, p);
            Close();
            if (_box) Done?.Invoke($"{w} × {h} px", $"שטח {(long)w * h:N0} px²");
            else Done?.Invoke($"{w} × {h} px", $"אלכסון {d:0} px");
        }
    }
}

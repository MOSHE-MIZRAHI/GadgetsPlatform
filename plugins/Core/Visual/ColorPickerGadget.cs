using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.VisualTools;

/// <summary>
/// דוגם צבעים: לוחצים "דגימה", מזיזים את העכבר מעל כל מקום במסך (בבועה מופיעה זכוכית מגדלת חיה),
/// ולוחצים כדי לבחור. ה-HEX מועתק ללוח, ואפשר להעתיק גם RGB. Esc מבטל.
/// </summary>
public sealed class ColorPickerGadget : GadgetBase
{
    private const int Area = 15; // פיקסלים סביב הסמן בזכוכית המגדלת

    private Image _zoom = null!;
    private Border _swatch = null!;
    private TextBlock _hex = null!, _rgb = null!;
    private Button _pick = null!;
    private StackPanel _recent = null!;
    private DispatcherTimer _timer = null!;
    private Color _color = Colors.Transparent;
    private bool _picking, _sawUp;

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel();
        var lens = new Grid { Width = 84, Height = 84, Margin = new Thickness(0, 0, 8, 0) };
        _zoom = new Image { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_zoom, BitmapScalingMode.NearestNeighbor);
        lens.Children.Add(_zoom);
        lens.Clip = new EllipseGeometry(new Point(42, 42), 42, 42);
        lens.Children.Add(new Ellipse { Stroke = Brushes.White, StrokeThickness = 2 });
        lens.Children.Add(new Rectangle { Width = 6, Height = 6, Stroke = Brushes.Red, StrokeThickness = 1 });
        DockPanel.SetDock(lens, Dock.Left);
        root.Children.Add(lens);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var top = new DockPanel();
        _swatch = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = Ui.Faint, Margin = new Thickness(0, 0, 6, 0) };
        DockPanel.SetDock(_swatch, Dock.Right);
        top.Children.Add(_swatch);
        _hex = Ui.Label("#------", 17, null, FontWeights.SemiBold, ltr: true);
        top.Children.Add(_hex);
        info.Children.Add(top);
        _rgb = Ui.Label("", 11, Ui.Subtle, ltr: true);
        info.Children.Add(_rgb);

        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        _pick = Ui.NoDrag(Ui.Chip("🎯 דגימה"));
        _pick.Click += (_, _) => StartPick();
        buttons.Children.Add(_pick);
        var copyHex = Ui.NoDrag(Ui.Chip("HEX"));
        copyHex.Click += (_, _) => Copy(ScreenTools.Hex(_color));
        var copyRgb = Ui.NoDrag(Ui.Chip("RGB"));
        copyRgb.Click += (_, _) => Copy($"rgb({_color.R}, {_color.G}, {_color.B})");
        buttons.Children.Add(copyHex);
        buttons.Children.Add(copyRgb);
        info.Children.Add(buttons);
        _recent = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 4, 0, 0) };
        info.Children.Add(_recent);
        root.Children.Add(info);

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += (_, _) => Tick();
        foreach (var hex in Context.Settings.Get<List<string>>("recent", []) ?? []) AddRecent(hex, save: false);
        if (_recent.Children.Count > 0 && _recent.Children[0] is Border { Tag: string first }) Show((Color)ColorConverter.ConvertFromString(first));
        return root;
    }

    private void StartPick()
    {
        _picking = true;
        _sawUp = false;
        _pick.Content = Ui.Label("לחצו על צבע · Esc", 11);
        _timer.Start();
    }

    private void Tick()
    {
        var p = ScreenTools.Cursor();
        _zoom.Source = ScreenTools.Capture(p.X - Area / 2, p.Y - Area / 2, Area, Area);
        Show(ScreenTools.PixelAt(p.X, p.Y));

        if (ScreenTools.IsDown(ScreenTools.VK_ESCAPE)) { StopPick(); return; }
        var down = ScreenTools.IsDown(ScreenTools.VK_LBUTTON);
        if (!down) { _sawUp = true; return; }
        if (!_sawUp) return; // הלחיצה על "דגימה" עצמה
        var r = ScreenTools.HostRect(_zoom);
        if (r is { } b && p.X >= b.Left && p.X < b.Right && p.Y >= b.Top && p.Y < b.Bottom) return; // לחיצה בתוך הבועה
        Copy(ScreenTools.Hex(_color));
        AddRecent(ScreenTools.Hex(_color), save: true);
        StopPick();
    }

    private void StopPick()
    {
        _picking = false;
        _timer.Stop();
        _pick.Content = Ui.Label("🎯 דגימה", 11);
    }

    private void Show(Color c)
    {
        _color = c;
        _swatch.Background = new SolidColorBrush(c);
        _hex.Text = ScreenTools.Hex(c);
        _rgb.Text = $"RGB {c.R}, {c.G}, {c.B}";
    }

    private void AddRecent(string hex, bool save)
    {
        Color c;
        try { c = (Color)ColorConverter.ConvertFromString(hex); } catch { return; }
        foreach (var old in _recent.Children.OfType<Border>().Where(b => (string)b.Tag == hex).ToList()) _recent.Children.Remove(old);
        var dot = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 4, 0), Tag = hex, ToolTip = hex, Cursor = System.Windows.Input.Cursors.Hand };
        dot.MouseLeftButtonUp += (_, _) => { Show(c); Copy(hex); };
        _recent.Children.Insert(0, Ui.NoDrag(dot));
        while (_recent.Children.Count > 6) _recent.Children.RemoveAt(_recent.Children.Count - 1);
        if (save) Context.Settings.Set("recent", _recent.Children.OfType<Border>().Select(b => (string)b.Tag).ToList());
    }

    private void Copy(string text)
    {
        if (_color == Colors.Transparent) return;
        ClipboardWatcher.SetText(text);
        _rgb.Text = "הועתק: " + text;
    }

    public override void Dispose()
    {
        if (_picking) StopPick();
        base.Dispose();
    }
}

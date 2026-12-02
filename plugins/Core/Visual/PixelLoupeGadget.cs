using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.VisualTools;

/// <summary>
/// זכוכית מגדלת לפיקסלים: מגדילה פי 2, 4 או 8 את מה שנמצא מתחת לבועה (גוררים את הבועה מעל האזור),
/// או את מה שסביב סמן העכבר. הבועה עצמה לא מופיעה בצילום, כי Windows לא כולל חלונות שקופים בו.
/// </summary>
public sealed class PixelLoupeGadget : GadgetBase
{
    private static readonly int[] Zooms = [2, 4, 8];
    private Image _image = null!;
    private TextBlock _info = null!;
    private DispatcherTimer _timer = null!;
    private int _zoom;
    private bool _followCursor;
    private readonly List<Button> _zoomChips = [];
    private Button _mode = null!;
    private FrameworkElement? _rootEl;

    public override FrameworkElement CreateView()
    {
        _zoom = Context.Settings.Get("zoom", 4);
        _followCursor = Context.Settings.Get("cursor", false);
        var root = new Grid();
        _image = new Image { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        root.Children.Add(new Border { Child = _image, CornerRadius = new CornerRadius(10), ClipToBounds = true });
        root.Children.Add(new System.Windows.Shapes.Rectangle { Width = 1, Height = 12, Fill = Brushes.Red, IsHitTestVisible = false });
        root.Children.Add(new System.Windows.Shapes.Rectangle { Width = 12, Height = 1, Fill = Brushes.Red, IsHitTestVisible = false });

        var bar = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4) };
        var chips = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var z in Zooms)
        {
            var chip = Ui.NoDrag(Ui.Chip($"×{z}"));
            var zz = z;
            chip.Click += (_, _) => { _zoom = zz; Context.Settings.Set("zoom", zz); UpdateChips(); };
            _zoomChips.Add(chip);
            chips.Children.Add(chip);
        }
        _mode = Ui.NoDrag(Ui.Chip(""));
        _mode.Click += (_, _) => { _followCursor = !_followCursor; Context.Settings.Set("cursor", _followCursor); UpdateChips(); };
        chips.Children.Add(_mode);
        DockPanel.SetDock(chips, Dock.Right);
        bar.Children.Add(chips);
        _info = Ui.Label("", 10.5, null, ltr: true);
        bar.Children.Add(_info);
        root.Children.Add(Ui.Reveal(bar));

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(60) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        UpdateChips();
        // הבועה לא תופיע בצילום של עצמה (אחרת במצב "מתחת" היא מצלמת את עצמה בלולאה)
        root.Loaded += (_, _) => ScreenTools.ExcludeFromCapture(root, true);
        _rootEl = root;
        return root;
    }

    private void UpdateChips()
    {
        for (var i = 0; i < Zooms.Length; i++) _zoomChips[i].Opacity = Zooms[i] == _zoom ? 1 : 0.5;
        _mode.Content = Ui.Label(_followCursor ? "🖱 סמן" : "🔲 מתחת", 11);
        _mode.ToolTip = _followCursor ? "מגדיל סביב סמן העכבר. לחיצה: מתחת לבועה" : "מגדיל את מה שמתחת לבועה. לחיצה: סביב הסמן";
    }

    private void Tick()
    {
        if (Context.IsHostHidden || ScreenTools.HostRect(_image) is not { } r) return;
        int w = Math.Max(4, r.Width / _zoom), h = Math.Max(4, r.Height / _zoom);
        int cx, cy;
        if (_followCursor) { var p = ScreenTools.Cursor(); (cx, cy) = (p.X, p.Y); }
        else (cx, cy) = ((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        _image.Source = ScreenTools.Capture(cx - w / 2, cy - h / 2, w, h);
        var c = ScreenTools.PixelAt(cx, cy);
        _info.Text = $"{cx},{cy}  {ScreenTools.Hex(c)}";
    }

    public override void Dispose()
    {
        _timer?.Stop();
        if (_rootEl != null) ScreenTools.ExcludeFromCapture(_rootEl, false);
        base.Dispose();
    }
}

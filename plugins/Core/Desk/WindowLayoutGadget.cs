using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Desk;

/// <summary>
/// סידור חלונות: מצמיד את החלון האחרון שעבדתם בו לחצי, רבע או שליש מהמסך,
/// או מסדר את כל החלונות הפתוחים ברשת אחת.
/// </summary>
public sealed class WindowLayoutGadget : GadgetBase
{
    private IntPtr _last;
    private TextBlock _target = null!;
    private DispatcherTimer _timer = null!;

    // (תווית, x, y, רוחב, גובה) כשברים של אזור העבודה
    private static readonly (string label, double x, double y, double w, double h)[] Zones =
    [
        ("◧ שמאל", 0, 0, .5, 1), ("◨ ימין", .5, 0, .5, 1), ("⬒ למעלה", 0, 0, 1, .5), ("⬓ למטה", 0, .5, 1, .5),
        ("◰", 0, 0, .5, .5), ("◳", .5, 0, .5, .5), ("◱", 0, .5, .5, .5), ("◲", .5, .5, .5, .5),
        ("⅓ א", 0, 0, 1 / 3.0, 1), ("⅓ ב", 1 / 3.0, 0, 1 / 3.0, 1), ("⅓ ג", 2 / 3.0, 0, 1 / 3.0, 1), ("▣ מרכז", .15, .1, .7, .8),
    ];

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel();
        _target = Ui.Label("", 11, Ui.Subtle);
        root.Children.Add(_target);
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var z in Zones)
        {
            var c = Ui.NoDrag(Ui.Chip(z.label));
            c.Padding = new Thickness(4, 3, 4, 3);
            var zz = z;
            c.Click += (_, _) => Apply(zz.x, zz.y, zz.w, zz.h);
            grid.Children.Add(c);
        }
        root.Children.Add(grid);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var max = Ui.NoDrag(Ui.Chip("⬜ הגדלה"));
        max.Click += (_, _) => { if (Valid()) DeskNative.Maximize(_last); };
        var tile = Ui.NoDrag(Ui.Chip("▦ סידור הכל"));
        tile.ToolTip = "מסדר את כל החלונות הפתוחים במסך הנוכחי ברשת";
        tile.Click += (_, _) => TileAll();
        bar.Children.Add(max); bar.Children.Add(tile);
        root.Children.Add(bar);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _timer.Tick += (_, _) => Track();
        _timer.Start();
        Track();
        return root;
    }

    /// <summary>זוכר את החלון האחרון שהיה פעיל (שאינו בועה), כי לחיצה על הבועה לא אמורה להיחשב.</summary>
    private void Track()
    {
        var fg = DeskNative.GetForegroundWindow();
        if (fg != _last && DeskNative.IsAppWindow(fg)) _last = fg;
        _target.Text = Valid() ? "החלון: " + Title(_last) : "לחצו על חלון ואז על מיקום";
    }

    private bool Valid() => _last != IntPtr.Zero && DeskNative.IsWindowVisible(_last);

    private static string Title(IntPtr h)
    {
        var sb = new System.Text.StringBuilder(128);
        GetWindowText(h, sb, sb.Capacity);
        return sb.ToString();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder sb, int max);

    private void Apply(double x, double y, double w, double h)
    {
        if (!Valid()) return;
        var wa = DeskNative.WorkAreaOf(_last);
        DeskNative.Snap(_last, wa.Left + (int)(wa.W * x), wa.Top + (int)(wa.H * y), (int)(wa.W * w), (int)(wa.H * h));
        DeskNative.Focus(_last);
    }

    private void TileAll()
    {
        var anchor = Valid() ? _last : DeskNative.GetForegroundWindow();
        var wa = DeskNative.WorkAreaOf(anchor);
        var wins = DeskNative.AppWindows().Where(h => DeskNative.WorkAreaOf(h).Equals(wa)).Take(9).ToList();
        if (wins.Count == 0) return;
        var cols = (int)Math.Ceiling(Math.Sqrt(wins.Count));
        var rows = (int)Math.Ceiling(wins.Count / (double)cols);
        for (var i = 0; i < wins.Count; i++)
        {
            var r = i / cols; var c = i % cols;
            var inRow = r == rows - 1 ? wins.Count - r * cols : cols; // השורה האחרונה ממלאת את הרוחב
            var w = wa.W / inRow; var h = wa.H / rows;
            DeskNative.Snap(wins[i], wa.Left + c * w, wa.Top + r * h, w, h);
        }
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

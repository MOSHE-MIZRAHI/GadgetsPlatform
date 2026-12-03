using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Desk;

/// <summary>
/// מסך שחור: מכסה מסכים בשחור מלא (למשל את המסכים האחרים בזמן סרט או משחק, או כדי לנקות מסך).
/// לחיצה, Esc או כל מקש מחזירים.
/// </summary>
public sealed class BlackoutGadget : GadgetBase
{
    private readonly List<Window> _windows = [];
    private FrameworkElement _root = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _root = root;
        var all = Ui.NoDrag(Ui.Tile("", "כל המסכים", out _));
        all.Click += (_, _) => Black(othersOnly: false);
        var others = Ui.NoDrag(Ui.Tile("", "רק המסכים האחרים", out _));
        others.Click += (_, _) => Black(othersOnly: true);
        var row = new UniformGrid { Columns = 2 };
        row.Children.Add(all); row.Children.Add(others);
        root.Children.Add(row);
        var hint = Ui.Label("לחיצה או מקש כלשהו מחזירים", 10.5, Ui.Subtle);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(hint);
        return root;
    }

    private void Black(bool othersOnly)
    {
        Close();
        var mons = DeskNative.Monitors();
        // "המסך הנוכחי" הוא המסך שעליו הבועה הזו נמצאת
        DeskNative.RECT? mine = null;
        if (Window.GetWindow(_root) is Window bubble)
            mine = DeskNative.WorkAreaOf(new WindowInteropHelper(bubble).Handle);
        foreach (var m in mons)
        {
            if (othersOnly && (mine is DeskNative.RECT r ? m.Work.Equals(r) : m.Primary)) continue;
            var w = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
                Background = Brushes.Black, Cursor = Cursors.None, ShowActivated = true, Left = 0, Top = 0, Width = 10, Height = 10,
            };
            var b = m.Bounds;
            w.SourceInitialized += (_, _) => DeskNative.Place(new WindowInteropHelper(w).Handle, b.Left, b.Top, b.W, b.H, topmost: true);
            w.MouseDown += (_, _) => Close();
            w.KeyDown += (_, _) => Close();
            _windows.Add(w);
            w.Show();
        }
        _windows.FirstOrDefault()?.Activate();
    }

    private void Close()
    {
        foreach (var w in _windows.ToList()) w.Close();
        _windows.Clear();
    }

    public override void Dispose() { Close(); base.Dispose(); }
}

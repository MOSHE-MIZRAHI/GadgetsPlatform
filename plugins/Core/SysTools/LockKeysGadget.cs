using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.SysTools;

/// <summary>
/// מקשי נעילה: מראה אם Caps Lock, Num Lock ו-Scroll Lock דולקים (שימושי במקלדות בלי נורות).
/// Caps Lock דולק מודגש בכתום. כשמצב משתנה קופצת הודעה קטנה במרכז המסך. לחיצה על מקש בבועה מחליפה את מצבו.
/// </summary>
public sealed class LockKeysGadget : GadgetBase
{
    [DllImport("user32.dll")] private static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    private static readonly (int vk, string label)[] Keys = [(0x14, "Caps"), (0x90, "Num"), (0x91, "Scroll")];
    private readonly List<(Button btn, TextBlock text, int vk)> _items = [];
    private DispatcherTimer _timer = null!;
    private readonly Dictionary<int, bool> _prev = [];
    private Window? _osd;
    private DispatcherTimer? _osdTimer;

    public override FrameworkElement CreateView()
    {
        var grid = new UniformGrid { Columns = 3, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (vk, label) in Keys)
        {
            var btn = Ui.NoDrag(Ui.Tile("", label, out var tb));
            var k = vk;
            btn.Click += (_, _) =>
            {
                keybd_event((byte)k, 0x45, 0x1, UIntPtr.Zero);
                keybd_event((byte)k, 0x45, 0x1 | 0x2, UIntPtr.Zero);
            };
            _items.Add((btn, tb, vk));
            grid.Children.Add(btn);
        }
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
        return grid;
    }

    private void Refresh()
    {
        foreach (var (btn, text, vk) in _items)
        {
            var on = (GetKeyState(vk) & 1) != 0;
            var label0 = Keys.First(k => k.vk == vk).label;
            if (_prev.TryGetValue(vk, out var was) && was != on && Context.Settings.Get("osd", true)) Osd($"{label0} Lock {(on ? "פועל" : "כבוי")}", on);
            _prev[vk] = on;
            btn.Opacity = on ? 1 : 0.4;
            var label = Keys.First(k => k.vk == vk).label;
            text.Text = on ? $"{label} ●" : label;
            Ui.Paint(text, TextBlock.ForegroundProperty, on ? (vk == 0x14 ? Ui.Warn : Ui.Good) : Ui.Subtle);
        }
    }

    /// <summary>הודעה קטנה וחולפת בתחתית המסך (בלי לקחת פוקוס).</summary>
    private void Osd(string text, bool on)
    {
        if (_osd == null)
        {
            _osd = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
                Topmost = true, ShowInTaskbar = false, ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight, IsHitTestVisible = false,
            };
            _osdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
            _osdTimer.Tick += (_, _) => { _osdTimer.Stop(); _osd?.Hide(); };
        }
        var tb = new TextBlock { Text = text, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = on ? Ui.Warn : System.Windows.Media.Brushes.White, FlowDirection = FlowDirection.LeftToRight };
        _osd.Content = new Border { Child = tb, Padding = new Thickness(22, 10, 22, 10), CornerRadius = new CornerRadius(14), Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0xD8, 0x20, 0x20, 0x24)) };
        _osd.Show();
        _osd.UpdateLayout();
        var wa = SystemParameters.WorkArea;
        _osd.Left = wa.Left + (wa.Width - _osd.ActualWidth) / 2;
        _osd.Top = wa.Bottom - _osd.ActualHeight - 80;
        _osdTimer!.Stop(); _osdTimer.Start();
    }

    public override void Dispose() { _timer?.Stop(); _osdTimer?.Stop(); _osd?.Close(); base.Dispose(); }
}

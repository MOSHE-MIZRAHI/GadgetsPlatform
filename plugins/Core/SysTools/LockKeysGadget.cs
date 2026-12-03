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
/// Caps Lock דולק מודגש בכתום. לחיצה על מקש בבועה מחליפה את מצבו.
/// </summary>
public sealed class LockKeysGadget : GadgetBase
{
    [DllImport("user32.dll")] private static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    private static readonly (int vk, string label)[] Keys = [(0x14, "Caps"), (0x90, "Num"), (0x91, "Scroll")];
    private readonly List<(Button btn, TextBlock text, int vk)> _items = [];
    private DispatcherTimer _timer = null!;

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
            btn.Opacity = on ? 1 : 0.4;
            var label = Keys.First(k => k.vk == vk).label;
            text.Text = on ? $"{label} ●" : label;
            Ui.Paint(text, TextBlock.ForegroundProperty, on ? (vk == 0x14 ? Ui.Warn : Ui.Good) : Ui.Subtle);
        }
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

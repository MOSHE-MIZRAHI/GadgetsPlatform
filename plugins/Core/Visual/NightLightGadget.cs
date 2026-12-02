using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.VisualTools;

/// <summary>
/// אור לילה: מחוון חום שמפחית אור כחול בכל המסכים דרך טבלת הגמא של כרטיס המסך (SetDeviceGammaRamp).
/// 0 = צבעים רגילים. Windows מגביל את הטווח, ולכן בערכים גבוהים מאוד חלק מהמסכים יישארו בגבול המותר.
/// בסגירת הבועה או בכיבוי, הצבעים חוזרים לרגיל.
/// </summary>
public sealed class NightLightGadget : GadgetBase
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateDC(string driver, string device, string? output, IntPtr init);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool SetDeviceGammaRamp(IntPtr dc, ushort[] ramp);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string? device, uint index, ref DISPLAY_DEVICE dd, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    private Slider _slider = null!;
    private TextBlock _value = null!;
    private Button _toggle = null!;
    private DispatcherTimer _keep = null!;
    private bool _on, _warned;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var head = new DockPanel();
        _toggle = Ui.NoDrag(Ui.RoundButton("", "הפעלה / כיבוי", 40));
        _toggle.Content = new TextBlock { Text = "🌙", FontSize = 18 };
        _toggle.Click += (_, _) => { _on = !_on; Context.Settings.Set("on", _on); Apply(); };
        DockPanel.SetDock(_toggle, Dock.Right);
        head.Children.Add(_toggle);
        _value = Ui.Label("", 16, null, FontWeights.SemiBold);
        head.Children.Add(_value);
        root.Children.Add(head);
        _slider = Ui.NoDrag(Ui.Slider(0, 100));
        _slider.Value = Context.Settings.Get("warmth", 40);
        _slider.Margin = new Thickness(0, 8, 0, 0);
        _slider.ValueChanged += (_, e) => { Context.Settings.Set("warmth", (int)e.NewValue); if (!_on) { _on = true; Context.Settings.Set("on", true); } Apply(); };
        root.Children.Add(_slider);
        _on = Context.Settings.Get("on", false);
        // Windows מאפס את טבלת הגמא בשינוי תצוגה או בהתעוררות מהשינה: מחילים מחדש מדי פעם
        _keep = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _keep.Tick += (_, _) => { if (_on) Apply(); };
        _keep.Start();
        Apply();
        return root;
    }

    private void Apply()
    {
        var k = _on ? _slider.Value / 100 : 0;
        _value.Text = _on ? $"חום {_slider.Value:0}%" : "כבוי";
        _toggle.Opacity = _on ? 1 : 0.55;
        // ירוק יורד מעט, כחול יורד הרבה, ואדום נשאר: כמו "אור לילה" של Windows
        SetRamp(1.0, 1.0 - 0.30 * k, 1.0 - 0.65 * k);
    }

    private void SetRamp(double r, double g, double b)
    {
        var ramp = new ushort[256 * 3];
        for (var i = 0; i < 256; i++)
        {
            ramp[i] = (ushort)Math.Min(65535, i * 256 * r);
            ramp[256 + i] = (ushort)Math.Min(65535, i * 256 * g);
            ramp[512 + i] = (ushort)Math.Min(65535, i * 256 * b);
        }
        var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++, dd.cb = Marshal.SizeOf<DISPLAY_DEVICE>())
        {
            if ((dd.StateFlags & 1) == 0) continue; // DISPLAY_DEVICE_ATTACHED_TO_DESKTOP
            var dc = CreateDC("DISPLAY", dd.DeviceName, null, IntPtr.Zero);
            if (dc == IntPtr.Zero) continue;
            try { if (!SetDeviceGammaRamp(dc, ramp) && !_warned) { _warned = true; Context.Log.Info($"טבלת הגמא נדחתה ב-{dd.DeviceName}"); } }
            finally { DeleteDC(dc); }
        }
    }

    public override void Dispose()
    {
        _keep?.Stop();
        try { SetRamp(1, 1, 1); } catch { }
        base.Dispose();
    }
}

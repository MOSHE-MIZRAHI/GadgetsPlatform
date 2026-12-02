using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Hardware;

/// <summary>
/// קצב הרענון של המסך שעליו נמצאת הבועה (60Hz / 120Hz / 144Hz...). לחיצה עוברת לקצב הבא שהמסך תומך בו
/// ברזולוציה הנוכחית (ChangeDisplaySettingsEx), כמו בהגדרות התצוגה של Windows.
/// </summary>
public sealed class RefreshRateGadget : GadgetBase
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
    private const int ENUM_CURRENT_SETTINGS = -1, DM_DISPLAYFREQUENCY = 0x400000, CDS_UPDATEREGISTRY = 0x1;

    private TextBlock _hz = null!, _info = null!;
    private StackPanel _chips = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _hz = Ui.Label("", 30, null, FontWeights.SemiBold, ltr: true);
        _hz.HorizontalAlignment = HorizontalAlignment.Center;
        var big = Ui.RowButton(_hz, "לחיצה עוברת לקצב הרענון הבא");
        big.Click += (_, _) => Cycle();
        root.Children.Add(big);
        _info = Ui.Label("", 11, Ui.Subtle, ltr: true);
        _info.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_info);
        _chips = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        root.Children.Add(Ui.Reveal(_chips));
        root.Loaded += (_, _) => Update();
        return root;
    }

    public override void OnActivated() => Update();

    private string Device() =>
        ScreenTools.MonitorOf(ScreenTools.HostHandle(_hz)).device;

    private static DEVMODE NewMode() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    /// <summary>הקצבים שהמסך תומך בהם ברזולוציה ובעומק הצבע הנוכחיים.</summary>
    private static (DEVMODE current, List<int> rates) Read(string device)
    {
        var cur = NewMode();
        EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref cur);
        var rates = new SortedSet<int>();
        var m = NewMode();
        for (var i = 0; EnumDisplaySettings(device, i, ref m); i++)
            if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmBitsPerPel == cur.dmBitsPerPel && m.dmDisplayFrequency > 1)
                rates.Add(m.dmDisplayFrequency);
        return (cur, rates.ToList());
    }

    private void Update()
    {
        try
        {
            var (cur, rates) = Read(Device());
            _hz.Text = $"{cur.dmDisplayFrequency}Hz";
            _info.Text = $"{cur.dmPelsWidth}×{cur.dmPelsHeight}" + (rates.Count > 1 ? $" · {string.Join(" / ", rates)}" : "");
            _chips.Children.Clear();
            foreach (var r in rates)
            {
                var chip = Ui.NoDrag(Ui.Chip($"{r}"));
                var rate = r;
                chip.Click += (_, _) => SetRate(rate);
                chip.Opacity = r == cur.dmDisplayFrequency ? 1 : 0.6;
                _chips.Children.Add(chip);
            }
        }
        catch (Exception ex) { _info.Text = "לא ניתן לקרוא את המסך: " + ex.Message; }
    }

    private void Cycle()
    {
        var (cur, rates) = Read(Device());
        if (rates.Count < 2) { _info.Text = "המסך תומך בקצב אחד בלבד"; return; }
        var i = rates.IndexOf(cur.dmDisplayFrequency);
        SetRate(rates[(i + 1) % rates.Count]);
    }

    private void SetRate(int rate)
    {
        var device = Device();
        var (cur, _) = Read(device);
        cur.dmDisplayFrequency = rate;
        cur.dmFields = DM_DISPLAYFREQUENCY;
        var result = ChangeDisplaySettingsEx(device, ref cur, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        if (result != 0) _info.Text = $"השינוי נכשל (קוד {result})";
        else Context.Log.Info($"קצב רענון: {rate}Hz");
        Update();
    }
}

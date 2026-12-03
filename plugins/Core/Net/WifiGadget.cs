using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using QRCoder;

namespace Gadgets.Plugins.Core.Net;

/// <summary>
/// Wi-Fi: לאיזו רשת מחוברים, עוצמת הקליטה ומהירות החיבור. כפתור "שיתוף" מציג את הסיסמה וקוד QR
/// שאורחים סורקים בטלפון ומתחברים מיד (Windows מגלה את הסיסמה רק כשהתוכנה רצה כמנהל).
/// </summary>
public sealed class WifiGadget : GadgetBase
{
    [DllImport("wlanapi.dll")] private static extern uint WlanOpenHandle(uint ver, IntPtr res, out uint negotiated, out IntPtr handle);
    [DllImport("wlanapi.dll")] private static extern uint WlanCloseHandle(IntPtr handle, IntPtr res);
    [DllImport("wlanapi.dll")] private static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr res, out IntPtr list);
    [DllImport("wlanapi.dll")] private static extern uint WlanQueryInterface(IntPtr handle, ref Guid iface, int opcode, IntPtr res, out int size, out IntPtr data, IntPtr type);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern uint WlanGetProfile(IntPtr handle, ref Guid iface, string profile, IntPtr res, out IntPtr xml, ref uint flags, out uint access);
    [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(IntPtr p);

    private record Conn(Guid Iface, string Profile, string Ssid, int Signal, double RxMbps);

    private TextBlock _ssid = null!, _info = null!, _pwd = null!;
    private StackPanel _bars = null!;
    private Image _qr = null!;
    private DispatcherTimer _timer = null!;
    private Conn? _conn;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel();
        var top = new DockPanel();
        _bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 0, 8, 2) };
        for (var i = 0; i < 4; i++) _bars.Children.Add(new Border { Width = 5, Height = 5 + i * 4, Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(1), VerticalAlignment = VerticalAlignment.Bottom });
        DockPanel.SetDock(_bars, Dock.Left);
        top.Children.Add(_bars);
        var txt = new StackPanel();
        _ssid = Ui.Label("", 15, null, FontWeights.SemiBold);
        _info = Ui.Label("", 11, Ui.Subtle);
        txt.Children.Add(_ssid); txt.Children.Add(_info);
        top.Children.Add(txt);
        root.Children.Add(top);
        var share = Ui.NoDrag(Ui.Chip("🔑 שיתוף הרשת (סיסמה + QR)"));
        share.HorizontalAlignment = HorizontalAlignment.Center;
        share.Margin = new Thickness(0, 6, 0, 0);
        share.Click += (_, _) => Share();
        root.Children.Add(Ui.Reveal(share));
        _pwd = Ui.Label("", 12, null, ltr: true);
        _pwd.HorizontalAlignment = HorizontalAlignment.Center;
        _pwd.TextWrapping = TextWrapping.Wrap;
        _pwd.Visibility = Visibility.Collapsed;
        root.Children.Add(_pwd);
        _qr = new Image { Width = 120, Height = 120, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        RenderOptions.SetBitmapScalingMode(_qr, BitmapScalingMode.NearestNeighbor);
        root.Children.Add(_qr);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => { if (!Context.IsHostHidden) Refresh(); };
        _timer.Start();
        Refresh();
        return root;
    }

    private static Conn? Query()
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var h) != 0) return null;
        try
        {
            if (WlanEnumInterfaces(h, IntPtr.Zero, out var list) != 0) return null;
            try
            {
                var n = Marshal.ReadInt32(list);
                for (var i = 0; i < n; i++)
                {
                    var item = list + 8 + i * 532;
                    var guid = Marshal.PtrToStructure<Guid>(item);
                    if (Marshal.ReadInt32(item + 528) != 1) continue; // wlan_interface_state_connected
                    if (WlanQueryInterface(h, ref guid, 7, IntPtr.Zero, out _, out var a, IntPtr.Zero) != 0) continue;
                    try
                    {
                        var profile = Marshal.PtrToStringUni(a + 8) ?? "";
                        var len = Math.Min(32, Marshal.ReadInt32(a + 520));
                        var bytes = new byte[len];
                        Marshal.Copy(a + 524, bytes, 0, len);
                        var ssid = System.Text.Encoding.UTF8.GetString(bytes);
                        var signal = Marshal.ReadInt32(a + 576);
                        var rx = Marshal.ReadInt32(a + 580) / 1000.0;
                        return new Conn(guid, profile, ssid, signal, rx);
                    }
                    finally { WlanFreeMemory(a); }
                }
            }
            finally { WlanFreeMemory(list); }
            return null;
        }
        catch { return null; }
        finally { WlanCloseHandle(h, IntPtr.Zero); }
    }

    private void Refresh()
    {
        _conn = Query();
        var bars = _conn is null ? 0 : _conn.Signal >= 75 ? 4 : _conn.Signal >= 50 ? 3 : _conn.Signal >= 25 ? 2 : 1;
        for (var i = 0; i < 4; i++)
            Ui.Paint((Border)_bars.Children[i], Border.BackgroundProperty, i < bars ? (bars == 1 ? Ui.Warn : Ui.Accent) : Ui.Faint);
        if (_conn is null) { _ssid.Text = "לא מחובר ל-Wi-Fi"; _info.Text = "אולי מחובר בכבל, או שה-Wi-Fi כבוי"; return; }
        _ssid.Text = _conn.Ssid;
        _info.Text = $"קליטה {_conn.Signal}% · {_conn.RxMbps:0} Mbps";
    }

    private void Share()
    {
        if (_conn is null) return;
        string? key = null;
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var h) == 0)
        {
            try
            {
                var g = _conn.Iface;
                uint flags = 4; // WLAN_PROFILE_GET_PLAINTEXT_KEY
                if (WlanGetProfile(h, ref g, _conn.Profile, IntPtr.Zero, out var xmlPtr, ref flags, out _) == 0)
                {
                    var xml = Marshal.PtrToStringUni(xmlPtr) ?? "";
                    WlanFreeMemory(xmlPtr);
                    var prot = Regex.Match(xml, "<protected>(.*?)</protected>").Groups[1].Value;
                    var m = Regex.Match(xml, "<keyMaterial>(.*?)</keyMaterial>");
                    if (m.Success && prot != "true") key = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
                    else if (!m.Success) key = ""; // רשת פתוחה
                }
            }
            catch { }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
        }
        _pwd.Visibility = Visibility.Visible;
        if (key is null)
        {
            _pwd.Text = "Windows מסתיר את הסיסמה. כדי לראות אותה, הפעילו את התוכנה כמנהל (קליק ימני ← הפעל כמנהל)";
            _pwd.FlowDirection = FlowDirection.RightToLeft;
            _qr.Visibility = Visibility.Collapsed;
            return;
        }
        _pwd.FlowDirection = FlowDirection.LeftToRight;
        _pwd.Text = key.Length == 0 ? "רשת פתוחה (בלי סיסמה)" : key;
        static string Esc(string s) => Regex.Replace(s, @"([\;,:""])", @"\$1");
        var payload = key.Length == 0 ? $"WIFI:T:nopass;S:{Esc(_conn.Ssid)};;" : $"WIFI:T:WPA;S:{Esc(_conn.Ssid)};P:{Esc(key)};;";
        try
        {
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data).GetGraphic(8, [0, 0, 0], [255, 255, 255], true);
            var bmp = new BitmapImage();
            bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = new System.IO.MemoryStream(png); bmp.EndInit(); bmp.Freeze();
            _qr.Source = bmp;
            _qr.Visibility = Visibility.Visible;
            Context.RequestSize(260, 310);
        }
        catch { }
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

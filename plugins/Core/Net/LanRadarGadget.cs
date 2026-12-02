using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Net;

/// <summary>
/// מכ"ם רשת: לחיצה סורקת את הרשת המקומית (עד 254 כתובות סביב המחשב, בפינג ובבקשת ARP)
/// ומציגה את ההתקנים הפעילים: כתובת IP, שם ההתקן (אם ידוע) וכתובת ה-MAC.
/// </summary>
public sealed class LanRadarGadget : GadgetBase
{
    [DllImport("iphlpapi.dll")] private static extern int SendARP(uint destIp, uint srcIp, byte[] mac, ref int len);

    private StackPanel _list = null!;
    private TextBlock _status = null!;
    private Button _scan = null!;
    private bool _busy;

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel();
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        _scan = Ui.NoDrag(Ui.Chip("📡 סריקה"));
        _scan.Click += async (_, _) => await ScanAsync();
        DockPanel.SetDock(_scan, Dock.Right);
        bar.Children.Add(_scan);
        _status = Ui.Label("לחצו כדי לסרוק את הרשת המקומית", 11, Ui.Subtle);
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        _list = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly });
        return root;
    }

    /// <summary>כתובת ה-IPv4 של הממשק הפעיל שיש לו שער ברירת מחדל.</summary>
    private static (IPAddress ip, IPAddress? gateway)? LocalNetwork()
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var props = ni.GetIPProperties();
            var gw = props.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            var ip = props.UnicastAddresses.Select(u => u.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (ip != null && gw != null) return (ip, gw);
        }
        return null;
    }

    private async Task ScanAsync()
    {
        if (_busy) return;
        if (LocalNetwork() is not var (ip, gw)) { _status.Text = "לא נמצא חיבור לרשת מקומית"; return; }
        _busy = true;
        _list.Children.Clear();
        var b = ip.GetAddressBytes();
        var prefix = $"{b[0]}.{b[1]}.{b[2]}.";
        _status.Text = $"סורק {prefix}0/24...";
        var found = new List<(int last, string ip, string mac)>();
        using var gate = new SemaphoreSlim(48);
        var tasks = Enumerable.Range(1, 254).Select(async i =>
        {
            await gate.WaitAsync();
            try
            {
                var addr = IPAddress.Parse(prefix + i);
                var mac = await Task.Run(() => Arp(addr));
                var alive = mac != null;
                if (!alive)
                {
                    using var ping = new Ping();
                    alive = (await ping.SendPingAsync(addr, 400)).Status == IPStatus.Success;
                }
                if (alive) lock (found) found.Add((i, addr.ToString(), mac ?? ""));
            }
            catch { }
            finally { gate.Release(); }
        });
        await Task.WhenAll(tasks);
        found.Sort((x, y) => x.last.CompareTo(y.last));
        _status.Text = $"{found.Count} התקנים פעילים";
        foreach (var (_, addr, mac) in found)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var ipText = Ui.Label(addr, 12, null, FontWeights.SemiBold, ltr: true);
            DockPanel.SetDock(ipText, Dock.Left);
            row.Children.Add(ipText);
            var tag = addr == ip.ToString() ? "המחשב הזה" : addr == gw?.ToString() ? "נתב" : "";
            var name = Ui.Label(tag.Length > 0 ? tag : "…", 11.5, Ui.Subtle);
            name.ToolTip = mac;
            row.Children.Add(name);
            _list.Children.Add(row);
            if (tag.Length == 0) _ = ResolveAsync(addr, name);
        }
        _busy = false;
    }

    private static async Task ResolveAsync(string addr, TextBlock target)
    {
        try
        {
            var lookup = Dns.GetHostEntryAsync(addr);
            if (await Task.WhenAny(lookup, Task.Delay(2500)) == lookup && lookup.Result.HostName != addr)
                target.Text = lookup.Result.HostName.Split('.')[0];
            else target.Text = target.ToolTip as string ?? "";
        }
        catch { target.Text = target.ToolTip as string ?? ""; }
    }

    private static string? Arp(IPAddress addr)
    {
        var mac = new byte[6];
        var len = mac.Length;
        if (SendARP(BitConverter.ToUInt32(addr.GetAddressBytes(), 0), 0, mac, ref len) != 0 || len == 0) return null;
        return string.Join(":", mac.Take(len).Select(x => x.ToString("X2")));
    }
}

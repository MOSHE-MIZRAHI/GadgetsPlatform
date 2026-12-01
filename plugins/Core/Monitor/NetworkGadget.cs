using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Monitor;

/// <summary>
/// מד מהירות רשת: הורדה/העלאה בזמן אמת (סכום כל כרטיסי הרשת הפעילים) ופינג לשרת לבחירה.
/// הדגימה פעם בשנייה קוראת רק מוני בתים של Windows; פינג נשלח פעם ב-3 שניות.
/// </summary>
public sealed class NetworkGadget : GadgetBase
{
    private const string HostKey = "pingHost";
    private const string DefaultHost = "1.1.1.1";

    private TextBlock _down = null!, _up = null!, _ping = null!, _hostLabel = null!;
    private System.Windows.Shapes.Ellipse _dot = null!;
    private DispatcherTimer _timer = null!;
    private readonly Ping _pinger = new();
    private long _lastRx = -1, _lastTx = -1;
    private DateTime _lastSample;
    private int _tick;
    private bool _pingBusy;
    private string _host = DefaultHost;

    public override FrameworkElement CreateView()
    {
        _host = Context.Settings.Get(HostKey, DefaultHost);
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };

        _down = Row(root, "↓", "הורדה", Ui.Good);
        _up = Row(root, "↑", "העלאה", Ui.Accent);

        var pingRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        _dot = Ui.Dot(Ui.Faint);
        _dot.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(_dot, Dock.Left);
        pingRow.Children.Add(_dot);
        _ping = Ui.Label("— ms", 13, null, FontWeights.SemiBold, ltr: true);
        DockPanel.SetDock(_ping, Dock.Right);
        pingRow.Children.Add(_ping);
        _hostLabel = Ui.Label("פינג ל-" + _host, 11.5, Ui.Subtle);
        pingRow.Children.Add(_hostLabel);
        root.Children.Add(pingRow);

        // עריכת שרת הפינג (מופיע רק כשהבועה ערה)
        var edit = Ui.Input(_host, ltr: true);
        edit.Margin = new Thickness(0, 6, 0, 0);
        edit.ToolTip = "שרת לפינג (Enter לשמירה)";
        edit.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            var h = edit.Text.Trim();
            if (h.Length == 0) h = DefaultHost;
            _host = h;
            edit.Text = h;
            Context.Settings.Set(HostKey, h);
            _hostLabel.Text = "פינג ל-" + h;
            _ = DoPing();
        };
        root.Children.Add(Ui.Reveal(edit));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Sample();
        _timer.Start();
        Sample();
        _ = DoPing();
        return root;
    }

    private static TextBlock Row(Panel parent, string arrow, string label, System.Windows.Media.Brush color)
    {
        var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
        var a = Ui.Label(arrow, 16, color, FontWeights.Bold);
        a.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(a, Dock.Left);
        row.Children.Add(a);
        var value = Ui.Label("—", 15, null, FontWeights.SemiBold, ltr: true);
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        row.Children.Add(Ui.Label(label, 12, Ui.Subtle));
        parent.Children.Add(row);
        return value;
    }

    private void Sample()
    {
        if (Context.IsHostHidden) return; // הבועות מוסתרות: לא דוגמים
        long rx = 0, tx = 0;
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var st = nic.GetIPv4Statistics();
                rx += st.BytesReceived;
                tx += st.BytesSent;
            }
        }
        catch (NetworkInformationException) { return; }

        var now = DateTime.UtcNow;
        if (_lastRx >= 0)
        {
            var secs = Math.Max(0.2, (now - _lastSample).TotalSeconds);
            _down.Text = Format.Rate(Math.Max(0, rx - _lastRx) / secs);
            _up.Text = Format.Rate(Math.Max(0, tx - _lastTx) / secs);
        }
        _lastRx = rx; _lastTx = tx; _lastSample = now;

        if (++_tick % 3 == 0) _ = DoPing();
    }

    private async Task DoPing()
    {
        if (_pingBusy) return;
        _pingBusy = true;
        try
        {
            var reply = await _pinger.SendPingAsync(_host, 1500);
            if (reply.Status == IPStatus.Success)
            {
                var ms = reply.RoundtripTime;
                _ping.Text = $"{ms} ms";
                _dot.Fill = ms < 60 ? Ui.Good : ms < 150 ? Ui.Warn : Ui.Danger;
            }
            else
            {
                _ping.Text = "אין תגובה";
                _dot.Fill = Ui.Danger;
            }
        }
        catch (Exception)
        {
            _ping.Text = "שגיאה";
            _dot.Fill = Ui.Danger;
        }
        finally { _pingBusy = false; }
    }

    public override void Dispose()
    {
        _timer?.Stop();
        _pinger.Dispose();
        base.Dispose();
    }
}

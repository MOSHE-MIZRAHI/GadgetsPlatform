using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Gadgets.Plugins.Core.Hardware;

/// <summary>
/// התקני Bluetooth מחוברים ואחוז הסוללה שלהם (כמו שמופיע בהגדרות של Windows).
/// לחיצה על התקן פותחת את הגדרות ה-Bluetooth, כי Windows לא מאפשר לתוכנות לנתק ולחבר התקנים ישירות.
/// </summary>
public sealed class BluetoothBatteryGadget : GadgetBase
{
    private const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2"; // DEVPKEY_Bluetooth_Battery
    private const string ConnectedKey = "System.Devices.Aep.IsConnected";
    private const string ContainerKey = "System.Devices.Aep.ContainerId";

    private StackPanel _list = null!;
    private TextBlock _status = null!;
    private DispatcherTimer _timer = null!;
    private bool _busy;

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel();
        _status = Ui.Label("מחפש התקנים...", 11, Ui.Subtle);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(_status);
        _list = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly });
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
        return root;
    }

    public override void OnActivated() => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var devices = new List<(string name, bool connected, int? battery)>();
            foreach (var selector in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(true), BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) })
            {
                var found = await DeviceInformation.FindAllAsync(selector, [ConnectedKey, ContainerKey]);
                foreach (var d in found)
                {
                    if (string.IsNullOrWhiteSpace(d.Name) || devices.Any(x => x.name == d.Name)) continue;
                    var connected = d.Properties.TryGetValue(ConnectedKey, out var c) && c is true;
                    int? battery = null;
                    if (d.Properties.TryGetValue(ContainerKey, out var cid) && cid is Guid g) battery = await BatteryOf(g);
                    devices.Add((d.Name, connected, battery));
                }
            }
            Show(devices.OrderByDescending(d => d.connected).ThenBy(d => d.name).ToList());
        }
        catch (Exception ex)
        {
            _status.Text = "Bluetooth לא זמין במחשב הזה";
            Context.Log.Info("Bluetooth: " + ex.Message);
        }
        finally { _busy = false; }
    }

    /// <summary>הסוללה נשמרת על התקן ה-PnP שבאותו "מיכל" (ContainerId) של ההתקן.</summary>
    private static async Task<int?> BatteryOf(Guid container)
    {
        try
        {
            var aqs = $"System.Devices.ContainerId:=\"{{{container}}}\"";
            var parts = await DeviceInformation.FindAllAsync(aqs, [BatteryKey], DeviceInformationKind.Device);
            foreach (var p in parts)
                if (p.Properties.TryGetValue(BatteryKey, out var v) && v is byte b) return b;
        }
        catch { }
        return null;
    }

    private void Show(List<(string name, bool connected, int? battery)> devices)
    {
        _list.Children.Clear();
        foreach (var (name, connected, battery) in devices)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Opacity = connected ? 1 : 0.55 };
            var pct = Ui.Label(battery is int b ? $"{b}%" : connected ? "—" : "מנותק", 12.5, battery is < 20 ? Ui.Danger : null, FontWeights.SemiBold, ltr: true);
            DockPanel.SetDock(pct, Dock.Left);
            row.Children.Add(pct);
            row.Children.Add(Ui.Label((connected ? "🔵 " : "⚪ ") + name, 12.5));
            var btn = Ui.RowButton(row, "פתיחת הגדרות Bluetooth לחיבור או ניתוק");
            btn.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); } catch { } };
            _list.Children.Add(btn);
        }
        var on = devices.Count(d => d.connected);
        _status.Text = devices.Count == 0 ? "אין התקני Bluetooth מותאמים" : $"{on} מחוברים מתוך {devices.Count}";
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

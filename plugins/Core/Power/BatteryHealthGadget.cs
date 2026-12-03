using System.Management;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Power;

/// <summary>
/// בריאות הסוללה: הקיבולת המלאה היום לעומת הקיבולת המקורית מהמפעל (באחוזים), קיבולת ב-Wh,
/// מחזורי טעינה (כשהסוללה מדווחת עליהם) וקצב הטעינה או הפריקה בוואט.
/// הנתונים מ-Windows.Devices.Power (WinRT), ומחזורי הטעינה מ-WMI (root\WMI, BatteryCycleCount).
/// </summary>
public sealed class BatteryHealthGadget : GadgetBase
{
    private Ring _ring = null!;
    private TextBlock _verdict = null!, _details = null!, _rate = null!;
    private DispatcherTimer _timer = null!;
    private int? _cycles;
    private bool _cyclesRead;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _ring = new Ring { Width = 92, Height = 92, Stroke = 8, HorizontalAlignment = HorizontalAlignment.Center };
        root.Children.Add(_ring);
        _verdict = Ui.Label("", 13, null, FontWeights.SemiBold);
        _verdict.HorizontalAlignment = HorizontalAlignment.Center;
        _verdict.Margin = new Thickness(0, 6, 0, 0);
        root.Children.Add(_verdict);
        _details = Ui.Label("", 11, Ui.Subtle);
        _details.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_details);
        _rate = Ui.Label("", 11, Ui.Subtle);
        _rate.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_rate);
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(20) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
        return root;
    }

    private void Refresh()
    {
        try
        {
            var r = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
            if (r.Status == Windows.System.Power.BatteryStatus.NotPresent || r.DesignCapacityInMilliwattHours is not int design || design <= 0 || r.FullChargeCapacityInMilliwattHours is not int full)
            {
                _ring.Value = 0; _ring.CenterText = "—"; _ring.SubText = "";
                _verdict.Text = "לא נמצאה סוללה";
                _details.Text = "נראה שזה מחשב נייח";
                _rate.Text = "";
                return;
            }
            var health = Math.Clamp(full * 100.0 / design, 0, 100);
            _ring.Value = health;
            _ring.CenterText = $"{health:0}%";
            _ring.SubText = "בריאות";
            _ring.ArcBrush = health >= 80 ? Ui.Good : health >= 60 ? Ui.Warn : Ui.Danger;
            _verdict.Text = health >= 80 ? "הסוללה במצב טוב" : health >= 60 ? "שחיקה בינונית" : "כדאי לשקול החלפה";
            if (!_cyclesRead) { _cyclesRead = true; _cycles = ReadCycles(); }
            _details.Text = $"{full / 1000.0:0.0} מתוך {design / 1000.0:0.0} Wh" + (_cycles is int c && c > 0 ? $" · {c} מחזורי טעינה" : "");
            var mw = r.ChargeRateInMilliwatts ?? 0;
            _rate.Text = mw > 50 ? $"⚡ נטען ב-{mw / 1000.0:0.0}W" : mw < -50 ? $"🔋 פורק {-mw / 1000.0:0.0}W" : "";
            _ring.ToolTip = "הקיבולת המלאה היום לעומת הקיבולת המקורית מהמפעל";
        }
        catch (Exception ex)
        {
            _verdict.Text = "לא ניתן לקרוא את נתוני הסוללה";
            Context.Log.Info("בריאות סוללה: " + ex.Message);
        }
    }

    /// <summary>מחזורי טעינה: לא כל הסוללות מדווחות, ולפעמים דרוש מנהל. אם אין, פשוט לא מציגים.</summary>
    private static int? ReadCycles()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CycleCount FROM BatteryCycleCount");
            foreach (ManagementBaseObject o in s.Get())
                using (o)
                    if (o["CycleCount"] is { } v) return Convert.ToInt32(v);
        }
        catch { }
        return null;
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Monitor;

/// <summary>
/// טבעות שטח דיסק: טבעת לכל כונן (קבוע או נשלף), בצבע אזהרה כשנשאר פחות מ-10% פנוי.
/// מתעדכן פעם בדקה ובכל התעוררות של הבועה. לחיצה על טבעת פותחת את הכונן בסייר הקבצים.
/// </summary>
public sealed class DiskGadget : GadgetBase
{
    private WrapPanel _panel = null!;
    private DispatcherTimer _timer = null!;
    private int _lastCount = -1;

    public override FrameworkElement CreateView()
    {
        _panel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
        return _panel;
    }

    public override void OnActivated() => Refresh();

    private void Refresh()
    {
        if (Context.IsHostHidden) return;
        _panel.Children.Clear();
        var count = 0;
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
                if (d.TotalSize <= 0) continue;
                var usedPct = 100.0 * (d.TotalSize - d.AvailableFreeSpace) / d.TotalSize;
                var freePct = 100 - usedPct;
                var letter = d.Name.TrimEnd('\\');
                var ring = new Ring
                {
                    Width = 70,
                    Height = 70,
                    Value = usedPct,
                    CenterText = letter,
                    SubText = Format.Size(d.AvailableFreeSpace) + " פנוי",
                    CenterScale = 0.26,
                    ArcBrush = freePct < 10 ? Ui.Danger : null,
                    Margin = new Thickness(5),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = $"{(string.IsNullOrEmpty(d.VolumeLabel) ? letter : d.VolumeLabel)} · {Format.Size(d.TotalSize)} · {freePct:0}% פנוי",
                };
                var path = d.RootDirectory.FullName;
                ring.MouseLeftButtonUp += (_, _) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
                    catch (Exception ex) { Context.Log.Warn("פתיחת כונן נכשלה: " + ex.Message); }
                };
                _panel.Children.Add(ring);
                count++;
            }
            catch (IOException) { } // כונן שנותק באמצע
            catch (UnauthorizedAccessException) { }
        }

        if (count == 0) _panel.Children.Add(Ui.Label("לא נמצאו כוננים", 12, Ui.Subtle));

        // מתאימים את רוחב הבועה למספר הכוננים (עד 4 בשורה)
        if (count != _lastCount && count > 0)
        {
            _lastCount = count;
            var perRow = Math.Min(count, 4);
            var rows = (int)Math.Ceiling(count / 4.0);
            double w = Math.Max(170, perRow * 80 + 40), h = rows * 82 + 50;
            Context.Dispatcher.BeginInvoke(() => Context.RequestSize(w, h)); // אחרי שהתצוגה כבר בבועה
        }
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

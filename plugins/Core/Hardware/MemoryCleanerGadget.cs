using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Hardware;

/// <summary>
/// מנקה זיכרון: מציג זיכרון בשימוש וגודל תיקיית הקבצים הזמניים. לחיצה מצמצמת את הזיכרון של התהליכים
/// (EmptyWorkingSet), מרוקנת את רשימת ההמתנה של Windows (רק כשהתוכנה רצה כמנהל), ומוחקת קבצים זמניים
/// ישנים מיממה שלא בשימוש. בסוף מוצג כמה התפנה.
/// </summary>
public sealed class MemoryCleanerGadget : GadgetBase
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("psapi.dll")] private static extern bool EmptyWorkingSet(IntPtr process);
    [DllImport("ntdll.dll")] private static extern int NtSetSystemInformation(int infoClass, ref int info, int length);

    private Ring _ring = null!;
    private TextBlock _status = null!;
    private DispatcherTimer _timer = null!;
    private bool _busy;
    private long _tempBytes;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _ring = new Ring { Width = 92, Height = 92, Stroke = 7 };
        var btn = Ui.RowButton(_ring, "לחיצה מנקה זיכרון וקבצים זמניים");
        btn.HorizontalContentAlignment = HorizontalAlignment.Center;
        btn.Click += async (_, _) => await CleanAsync();
        root.Children.Add(btn);
        _status = Ui.Label("", 11.5, Ui.Subtle);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.TextWrapping = TextWrapping.Wrap;
        _status.TextAlignment = TextAlignment.Center;
        root.Children.Add(_status);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => UpdateRing();
        _timer.Start();
        UpdateRing();
        _ = Task.Run(() => _tempBytes = TempSize()).ContinueWith(_ => Context.Dispatcher.BeginInvoke(UpdateStatus));
        return root;
    }

    private static MEMORYSTATUSEX Mem() { var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() }; GlobalMemoryStatusEx(ref m); return m; }

    private void UpdateRing()
    {
        if (Context.IsHostHidden) return;
        var m = Mem();
        _ring.Value = m.dwMemoryLoad;
        _ring.CenterText = $"{m.dwMemoryLoad}%";
        _ring.SubText = Format.Size(m.ullTotalPhys - m.ullAvailPhys);
        _ring.ArcBrush = m.dwMemoryLoad > 85 ? Ui.Danger : m.dwMemoryLoad > 70 ? Ui.Warn : null;
    }

    private void UpdateStatus()
    {
        if (!_busy) _status.Text = $"קבצים זמניים: {Format.Bytes(_tempBytes)} · לחצו לניקוי";
    }

    private async Task CleanAsync()
    {
        if (_busy) return;
        _busy = true;
        _status.Text = "מנקה...";
        var before = Mem().ullAvailPhys;
        var (deleted, trimmed) = await Task.Run(() =>
        {
            var n = 0;
            foreach (var p in Process.GetProcesses())
            {
                try { if (EmptyWorkingSet(p.Handle)) n++; } catch { /* תהליך מוגן */ }
                finally { p.Dispose(); }
            }
            // ריקון רשימת ההמתנה (Standby): עובד רק בהרשאות מנהל, אחרת נכשל בשקט
            try { var cmd = 4; NtSetSystemInformation(80, ref cmd, sizeof(int)); } catch { }
            return (DeleteOldTemp(), n);
        });
        await Task.Delay(800);
        var freedRam = (long)Mem().ullAvailPhys - (long)before;
        _tempBytes = await Task.Run(TempSize);
        _busy = false;
        _status.Text = $"התפנו {Format.Bytes(Math.Max(0, freedRam))} זיכרון ו-{Format.Bytes(deleted)} קבצים זמניים";
        Context.Log.Info($"ניקוי: {trimmed} תהליכים, {deleted} בתים זמניים");
        UpdateRing();
    }

    private static long TempSize()
    {
        long total = 0;
        try
        {
            foreach (var f in new DirectoryInfo(Path.GetTempPath()).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                total += f.Length;
        }
        catch { }
        return total;
    }

    /// <summary>מוחק רק קבצים שלא שונו ביממה האחרונה, ומדלג על קבצים נעולים.</summary>
    private static long DeleteOldTemp()
    {
        long freed = 0;
        var limit = DateTime.Now.AddDays(-1);
        try
        {
            foreach (var f in new DirectoryInfo(Path.GetTempPath()).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                try
                {
                    if (f.LastWriteTime > limit) continue;
                    var len = f.Length;
                    f.Delete();
                    freed += len;
                }
                catch { /* בשימוש */ }
            }
        }
        catch { }
        return freed;
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

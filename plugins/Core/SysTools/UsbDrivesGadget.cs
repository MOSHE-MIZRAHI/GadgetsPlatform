using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Microsoft.Win32.SafeHandles;

namespace Gadgets.Plugins.Core.SysTools;

/// <summary>
/// התקני USB: כל דיסק-און-קי או כונן חיצוני שמחובר, עם נפח פנוי, פתיחה בלחיצה והוצאה בטוחה (⏏).
/// </summary>
public sealed class UsbDrivesGadget : GadgetBase
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[]? inBuf, int inSize, byte[]? outBuf, int outSize, out int returned, IntPtr overlapped);

    private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x2D1400, FSCTL_LOCK_VOLUME = 0x90018, FSCTL_DISMOUNT_VOLUME = 0x90020,
        IOCTL_STORAGE_MEDIA_REMOVAL = 0x2D4804, IOCTL_STORAGE_EJECT_MEDIA = 0x2D4808;

    private StackPanel _list = null!;
    private TextBlock _msg = null!;
    private DispatcherTimer _timer = null!;
    private string _lastKey = "";

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel();
        var head = Ui.Label("🔌 התקני USB", 12, Ui.Subtle, FontWeights.SemiBold);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        _msg = Ui.Label("", 11, Ui.Subtle);
        DockPanel.SetDock(_msg, Dock.Bottom);
        root.Children.Add(_msg);
        _list = new StackPanel { Margin = new Thickness(0, 3, 0, 0) };
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => { if (!Context.IsHostHidden) Refresh(); };
        _timer.Start();
        Refresh(force: true);
        return root;
    }

    /// <summary>שם המוצר אם הכונן מחובר ב-USB, אחרת null.</summary>
    private static string? UsbProduct(char letter)
    {
        try
        {
            using var h = CreateFile($@"\\.\{letter}:", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) return null;
            var query = new byte[12]; // PropertyId=StorageDeviceProperty(0), QueryType=Standard(0)
            var buf = new byte[1024];
            if (!DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, query, query.Length, buf, buf.Length, out _, IntPtr.Zero)) return null;
            if (BitConverter.ToInt32(buf, 28) != 7) return null; // BusTypeUsb
            string Str(int off) { var o = BitConverter.ToInt32(buf, off); if (o <= 0 || o >= buf.Length) return ""; var e = Array.IndexOf(buf, (byte)0, o); return System.Text.Encoding.ASCII.GetString(buf, o, (e < 0 ? buf.Length : e) - o).Trim(); }
            var name = $"{Str(12)} {Str(16)}".Trim();
            return name.Length > 0 ? name : "USB";
        }
        catch { return null; }
    }

    private void Refresh(bool force = false)
    {
        var drives = DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Removable or DriveType.Fixed && d.Name[0] != 'C').ToList();
        var items = new List<(DriveInfo d, string product)>();
        foreach (var d in drives)
        {
            var p = UsbProduct(d.Name[0]);
            if (p != null || d.DriveType == DriveType.Removable) items.Add((d, p ?? ""));
        }
        var key = string.Join("|", items.Select(i => i.d.Name + (i.d.IsReady ? i.d.AvailableFreeSpace / 10_000_000 : -1)));
        if (!force && key == _lastKey) return;
        _lastKey = key;
        _list.Children.Clear();
        if (items.Count == 0) { _list.Children.Add(Ui.Label("אין התקן USB מחובר", 11.5, Ui.Subtle)); return; }
        foreach (var (d, product) in items)
        {
            var row = new DockPanel();
            var eject = Ui.NoDrag(Ui.Chip("⏏"));
            eject.ToolTip = "הוצאה בטוחה";
            eject.Padding = new Thickness(6, 1, 6, 1);
            var letter = d.Name[0];
            eject.Click += (_, _) => Eject(letter);
            DockPanel.SetDock(eject, Dock.Left);
            row.Children.Add(eject);
            var info = new StackPanel();
            string label = "", space = "";
            try { label = d.IsReady ? d.VolumeLabel : ""; space = d.IsReady ? $"{Format.Size(d.AvailableFreeSpace)} פנויים מתוך {Format.Size(d.TotalSize)}" : "לא מוכן"; } catch { }
            info.Children.Add(Ui.Label($"{letter}: {(label.Length > 0 ? label : product)}", 12.5));
            info.Children.Add(Ui.Label(space, 10.5, Ui.Subtle));
            row.Children.Add(info);
            var btn = Ui.RowButton(row, product);
            btn.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(d.Name) { UseShellExecute = true }); } catch { } };
            _list.Children.Add(btn);
        }
    }

    /// <summary>הוצאה בטוחה: נעילה, ניתוק מערכת הקבצים ושליחת "הוצא" להתקן.</summary>
    private void Eject(char letter)
    {
        var ok = false;
        try
        {
            using var h = CreateFile($@"\\.\{letter}:", 0x80000000 | 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (!h.IsInvalid)
            {
                var locked = false;
                for (var i = 0; i < 10 && !locked; i++) { locked = DeviceIoControl(h, FSCTL_LOCK_VOLUME, null, 0, null, 0, out _, IntPtr.Zero); if (!locked) Thread.Sleep(100); }
                if (locked && DeviceIoControl(h, FSCTL_DISMOUNT_VOLUME, null, 0, null, 0, out _, IntPtr.Zero))
                {
                    DeviceIoControl(h, IOCTL_STORAGE_MEDIA_REMOVAL, [0], 1, null, 0, out _, IntPtr.Zero);
                    DeviceIoControl(h, IOCTL_STORAGE_EJECT_MEDIA, null, 0, null, 0, out _, IntPtr.Zero);
                    ok = true;
                }
            }
        }
        catch { }
        _msg.Text = ok ? $"✓ אפשר לנתק את {letter}:" : $"⚠ {letter}: בשימוש. סגרו קבצים פתוחים ונסו שוב";
        Ui.Paint(_msg, TextBlock.ForegroundProperty, ok ? Ui.Good : Ui.Warn);
        Refresh(force: true);
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

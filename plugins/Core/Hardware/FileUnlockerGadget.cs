using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Hardware;

/// <summary>
/// משחרר קבצים נעולים: גוררים קובץ או תיקייה לבועה, והיא מציגה אילו תוכנות מחזיקות אותם
/// (Restart Manager, אותו מנגנון שבו משתמש Windows Installer). לחיצה על "סגירה" סוגרת את התוכנה.
/// </summary>
public sealed class FileUnlockerGadget : GadgetBase
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS { public int dwProcessId; public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
        public int ApplicationType, AppStatus, TSSessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern int RmStartSession(out uint handle, int flags, string key);
    [DllImport("rstrtmgr.dll")] private static extern int RmEndSession(uint handle);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern int RmRegisterResources(uint handle, uint nFiles, string[] files, uint nApps, IntPtr apps, uint nServices, IntPtr services);
    [DllImport("rstrtmgr.dll")] private static extern int RmGetList(uint handle, out uint needed, ref uint count, [In, Out] RM_PROCESS_INFO[]? info, ref uint reasons);

    private StackPanel _list = null!;
    private TextBlock _status = null!;
    private string? _target;

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel { AllowDrop = true, Background = System.Windows.Media.Brushes.Transparent };
        _status = Ui.Label("גררו לכאן קובץ או תיקייה נעולים", 12, Ui.Subtle);
        _status.TextWrapping = TextWrapping.Wrap;
        _status.Margin = new Thickness(2, 0, 2, 6);
        DockPanel.SetDock(_status, Dock.Top);
        root.Children.Add(_status);
        _list = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly });
        root.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
        root.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) { _target = f[0]; Scan(); }
        };
        return root;
    }

    private void Scan()
    {
        _list.Children.Clear();
        if (_target is null) return;
        var name = Path.GetFileName(_target.TrimEnd('\\'));
        var holders = Lockers(_target);
        if (holders.Count == 0)
        {
            _status.Text = $"✓ {name} לא נעול על ידי אף תוכנה";
            return;
        }
        _status.Text = $"{name} נעול על ידי {holders.Count} תוכנות:";
        foreach (var (pid, app) in holders)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var kill = Ui.NoDrag(Ui.Chip("סגירה"));
            var id = pid;
            kill.Click += (_, _) =>
            {
                try { using var p = Process.GetProcessById(id); p.Kill(); p.WaitForExit(3000); }
                catch (Exception ex) { _status.Text = "לא ניתן לסגור: " + ex.Message; return; }
                Scan();
            };
            DockPanel.SetDock(kill, Dock.Left);
            row.Children.Add(kill);
            row.Children.Add(Ui.Label($"{app} ({pid})", 12));
            _list.Children.Add(row);
        }
    }

    /// <summary>התהליכים שמחזיקים את הקובץ, או קבצים בתיקייה (עד 1000 קבצים).</summary>
    private static List<(int pid, string app)> Lockers(string path)
    {
        var files = Directory.Exists(path)
            ? Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Take(1000).ToArray()
            : [path];
        var result = new List<(int, string)>();
        if (files.Length == 0 || RmStartSession(out var h, 0, Guid.NewGuid().ToString("N")) != 0) return result;
        try
        {
            if (RmRegisterResources(h, (uint)files.Length, files, 0, IntPtr.Zero, 0, IntPtr.Zero) != 0) return result;
            uint count = 0, reasons = 0;
            var rc = RmGetList(h, out var needed, ref count, null, ref reasons);
            if (rc != 234 /* ERROR_MORE_DATA */ || needed == 0) return result;
            var info = new RM_PROCESS_INFO[needed];
            count = needed;
            if (RmGetList(h, out _, ref count, info, ref reasons) != 0) return result;
            foreach (var i in info.Take((int)count))
                if (result.All(r => r.Item1 != i.Process.dwProcessId))
                    result.Add((i.Process.dwProcessId, string.IsNullOrWhiteSpace(i.strAppName) ? "תהליך" : i.strAppName));
        }
        finally { RmEndSession(h); }
        return result;
    }
}

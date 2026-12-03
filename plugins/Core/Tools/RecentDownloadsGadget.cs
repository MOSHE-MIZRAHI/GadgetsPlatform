using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Tools;

/// <summary>
/// הורדות אחרונות: הקבצים החדשים בתיקיית ההורדות. לחיצה פותחת, גרירה מוציאה את הקובץ לכל מקום
/// (צ'אט, מייל, תיקייה), והכפתור הקטן מראה את הקובץ בסייר.
/// </summary>
public sealed class RecentDownloadsGadget : GadgetBase
{
    private StackPanel _list = null!;
    private FileSystemWatcher? _watcher;
    private string _dir = "";

    public override FrameworkElement CreateView()
    {
        _dir = DownloadsFolder();
        var root = new DockPanel();
        var head = new DockPanel();
        var open = Ui.NoDrag(Ui.Chip("📂"));
        open.ToolTip = "פתיחת תיקיית ההורדות";
        open.Click += (_, _) => Shell(_dir);
        DockPanel.SetDock(open, Dock.Left);
        head.Children.Add(Ui.Reveal(open));
        head.Children.Add(Ui.Label("⬇ הורדות אחרונות", 12, Ui.Subtle, FontWeights.SemiBold));
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        _list = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        try
        {
            _watcher = new FileSystemWatcher(_dir) { EnableRaisingEvents = true };
            FileSystemEventHandler h = (_, _) => Context.Dispatcher.BeginInvoke(Refresh);
            _watcher.Created += h; _watcher.Deleted += h; _watcher.Renamed += (_, _) => Context.Dispatcher.BeginInvoke(Refresh);
        }
        catch { }
        Refresh();
        return root;
    }

    private static string DownloadsFolder()
    {
        try
        {
            var v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders",
                "{374DE290-123F-4565-9164-39C4925E467B}", null) as string;
            if (!string.IsNullOrEmpty(v) && Directory.Exists(v)) return v;
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    private void Refresh()
    {
        _list.Children.Clear();
        FileInfo[] files;
        try
        {
            files = new DirectoryInfo(_dir).GetFiles()
                .Where(f => !f.Attributes.HasFlag(FileAttributes.Hidden) && !f.Name.EndsWith(".crdownload") && !f.Name.EndsWith(".part") && !f.Name.EndsWith(".tmp"))
                .OrderByDescending(f => f.LastWriteTime).Take(8).ToArray();
        }
        catch { files = []; }
        if (files.Length == 0) { _list.Children.Add(Ui.Label("אין קבצים", 11, Ui.Subtle)); return; }
        foreach (var f in files)
        {
            var row = new DockPanel();
            var show = Ui.NoDrag(Ui.Chip("↗"));
            show.ToolTip = "הצגה בסייר";
            show.Padding = new Thickness(5, 1, 5, 1);
            var path = f.FullName;
            show.Click += (_, _) => { try { Process.Start("explorer.exe", $"/select,\"{path}\""); } catch { } };
            DockPanel.SetDock(show, Dock.Left);
            row.Children.Add(Ui.Reveal(show));
            var size = Ui.Label(Format.Size(f.Length), 10, Ui.Subtle, ltr: true);
            DockPanel.SetDock(size, Dock.Left);
            size.Margin = new Thickness(4, 0, 4, 0);
            row.Children.Add(size);
            row.Children.Add(Ui.Label(f.Name, 11.5));
            var btn = Ui.RowButton(row, $"{f.Name}\n{f.LastWriteTime:dd/MM HH:mm} · לחיצה פותחת, גרירה מוציאה");
            btn.Click += (_, _) => Shell(path);
            Point? down = null;
            btn.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(btn);
            btn.PreviewMouseMove += (_, e) =>
            {
                if (down is not Point d || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(btn);
                if (Math.Abs(p.X - d.X) < 6 && Math.Abs(p.Y - d.Y) < 6) return;
                down = null;
                if (File.Exists(path)) DragDrop.DoDragDrop(btn, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy | DragDropEffects.Move);
            };
            _list.Children.Add(btn);
        }
    }

    private static void Shell(string p) { try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch { } }

    public override void Dispose() { _watcher?.Dispose(); base.Dispose(); }
}

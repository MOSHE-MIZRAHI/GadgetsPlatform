using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.SysTools;

/// <summary>
/// סל המחזור: כמה קבצים ומה הנפח, פתיחה, וריקון (שתי לחיצות לאישור, כדי שלא ימחק בטעות).
/// אפשר גם לגרור קבצים לבועה כדי למחוק אותם לסל.
/// </summary>
public sealed class RecycleBinGadget : GadgetBase
{
    [StructLayout(LayoutKind.Sequential)] private struct SHQUERYRBINFO { public int cbSize; public long i64Size, i64NumItems; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT { public IntPtr hwnd; public uint wFunc; public string pFrom; public string? pTo; public ushort fFlags; public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string? lpszProgressTitle; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    /// <summary>מעביר קבצים לסל המחזור (FO_DELETE עם ALLOWUNDO), כמו מחיקה רגילה בסייר.</summary>
    private static void ToRecycleBin(string[] files)
    {
        var op = new SHFILEOPSTRUCT { wFunc = 3, pFrom = string.Join("\0", files) + "\0\0", fFlags = 0x40 | 0x10 | 0x400 };
        try { SHFileOperation(ref op); } catch { }
    }

    private TextBlock _icon = null!, _count = null!, _size = null!;
    private Button _empty = null!;
    private DispatcherTimer _timer = null!, _confirm = null!;
    private bool _armed;

    public override FrameworkElement CreateView()
    {
        var root = new Grid { AllowDrop = true, Background = System.Windows.Media.Brushes.Transparent };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        _icon = Ui.Label("🗑", 34);
        _icon.Margin = new Thickness(4, 0, 10, 0);
        root.Children.Add(_icon);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _count = Ui.Label("", 15, null, FontWeights.SemiBold);
        _size = Ui.Label("", 11.5, Ui.Subtle);
        info.Children.Add(_count); info.Children.Add(_size);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var open = Ui.NoDrag(Ui.Chip("📂 פתיחה"));
        open.Click += (_, _) => Shell("shell:RecycleBinFolder");
        _empty = Ui.NoDrag(Ui.Chip("ריקון"));
        _empty.Click += (_, _) => Empty();
        bar.Children.Add(open); bar.Children.Add(_empty);
        info.Children.Add(Ui.Reveal(bar));
        Grid.SetColumn(info, 1);
        root.Children.Add(info);
        root.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            ToRecycleBin(files);
            Refresh();
        };
        _confirm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _confirm.Tick += (_, _) => { _confirm.Stop(); _armed = false; Refresh(); };
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _timer.Tick += (_, _) => { if (!Context.IsHostHidden) Refresh(); };
        _timer.Start();
        Refresh();
        return root;
    }

    private void Empty()
    {
        if (!_armed) { _armed = true; _confirm.Start(); Refresh(); return; }
        _armed = false; _confirm.Stop();
        SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
        Refresh();
    }

    private void Refresh()
    {
        var q = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        var ok = SHQueryRecycleBin(null, ref q) == 0;
        var n = ok ? q.i64NumItems : 0;
        _icon.Text = n > 0 ? "🗑" : "♻";
        _count.Text = !ok ? "סל המחזור" : n == 0 ? "הסל ריק" : $"{n:N0} פריטים";
        _size.Text = ok && n > 0 ? Format.Size(q.i64Size) : "גררו לכאן קבצים למחיקה";
        _empty.IsEnabled = n > 0;
        ((TextBlock)_empty.Content).Text = _armed ? "⚠ בטוחים? לחצו שוב" : "🧹 ריקון";
        Ui.Paint((TextBlock)_empty.Content, TextBlock.ForegroundProperty, _armed ? Ui.Danger : Ui.Text);
    }

    private static void Shell(string t) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", t)); } catch { } }

    public override void Dispose() { _timer?.Stop(); _confirm?.Stop(); base.Dispose(); }
}

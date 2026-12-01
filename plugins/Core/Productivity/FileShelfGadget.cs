using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Productivity;

/// <summary>
/// מדף קבצים: גוררים קבצים ותיקיות מהסייר אל הבועה כדי "להחזיק" אותם,
/// עוברים לחלון או לתיקייה אחרת, וגוררים אותם החוצה ליעד. הקבצים עצמם לא זזים ולא מועתקים
/// עד שגוררים אותם החוצה; הבועה שומרת רק את הנתיבים.
/// </summary>
public sealed class FileShelfGadget : GadgetBase
{
    private const string ItemsKey = "items";
    private const int MaxItems = 30;

    private readonly List<string> _items = [];
    private StackPanel _list = null!;
    private Border _drop = null!;
    private TextBlock _count = null!;
    private Point _pressPoint;
    private string? _pressPath;

    public override FrameworkElement CreateView()
    {
        _items.AddRange(Context.Settings.Get(ItemsKey, new List<string>()).Where(Exists));

        var root = new DockPanel { Margin = new Thickness(2) };
        var head = new DockPanel { Margin = new Thickness(2, 0, 2, 4) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var all = Ui.Chip("גרירת הכל");
        all.ToolTip = "גררו מכאן כדי להעביר את כל הקבצים בבת אחת";
        all.PreviewMouseLeftButtonDown += (_, e) => { _pressPoint = e.GetPosition(null); _pressPath = "*"; };
        all.PreviewMouseMove += OnItemMouseMove;
        buttons.Children.Add(all);
        var clear = Ui.Chip("ניקוי");
        clear.Click += (_, _) => { _items.Clear(); Save(); Render(); };
        buttons.Children.Add(clear);
        DockPanel.SetDock(buttons, Dock.Right);
        head.Children.Add(Ui.Reveal(Ui.NoDrag(buttons)));
        _count = Ui.Label("", 12, Ui.Subtle);
        head.Children.Add(_count);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        _list = new StackPanel();
        var scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly };
        _drop = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), Child = scroll, Padding = new Thickness(4) };
        _drop.BorderBrush = Brushes.Transparent;
        _drop.Background = Brushes.Transparent; // כדי שאפשר יהיה לשחרר קבצים גם על שטח ריק
        root.Children.Add(_drop);

        root.AllowDrop = true;
        root.DragEnter += OnDragOver;
        root.DragOver += OnDragOver;
        root.DragLeave += (_, _) => _drop.BorderBrush = Brushes.Transparent;
        root.Drop += OnDrop;

        Render();
        return root;
    }

    private static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);

    private void OnDragOver(object sender, DragEventArgs e)
    {
        var ok = e.Data.GetDataPresent(DataFormats.FileDrop) && !ReferenceEquals(e.Data.GetData("GadgetsShelf"), this);
        e.Effects = ok ? DragDropEffects.Link : DragDropEffects.None;
        if (ok) _drop.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Accent);
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        _drop.BorderBrush = Brushes.Transparent;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        if (ReferenceEquals(e.Data.GetData("GadgetsShelf"), this)) return; // גרירה מהמדף אל עצמו
        foreach (var p in paths)
        {
            _items.Remove(p);
            _items.Insert(0, p);
        }
        if (_items.Count > MaxItems) _items.RemoveRange(MaxItems, _items.Count - MaxItems);
        Save();
        Render();
        e.Handled = true;
    }

    private void Save() => Context.Settings.Set(ItemsKey, _items);

    private void Render()
    {
        _list.Children.Clear();
        _count.Text = _items.Count == 0 ? "📥 מדף קבצים" : $"📥 {_items.Count} פריטים";
        if (_items.Count == 0)
        {
            var hint = Ui.Label("גררו לכאן קבצים מהסייר,\nואחר כך גררו אותם החוצה ליעד", 12, Ui.Subtle);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.TextAlignment = TextAlignment.Center;
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.Margin = new Thickness(0, 10, 0, 0);
            _list.Children.Add(hint);
            return;
        }

        foreach (var path in _items)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = path };
            var remove = Ui.RoundButton("\uE711", "הסרה מהמדף", 20, 9);
            var p = path;
            remove.Click += (_, _) => { _items.Remove(p); Save(); Render(); };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(Ui.Reveal(remove));

            var icon = new Image { Width = 18, Height = 18, Margin = new Thickness(0, 0, 6, 0), Source = IconFor(path) };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(Ui.Label(Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path, 12));

            row.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _pressPoint = e.GetPosition(null);
                _pressPath = p;
                if (e.ClickCount == 2) Open(p);
            };
            row.PreviewMouseMove += OnItemMouseMove;
            _list.Children.Add(Ui.NoDrag(row));
        }
    }

    private void OnItemMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pressPath == null) return;
        var d = e.GetPosition(null) - _pressPoint;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var paths = (_pressPath == "*" ? _items.ToArray() : [_pressPath]).Where(Exists).ToArray();
        _pressPath = null;
        if (paths.Length == 0) return;

        var data = new DataObject(DataFormats.FileDrop, paths);
        data.SetData("GadgetsShelf", this);
        var result = DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);

        // אם הקבצים הועברו (ולא הועתקו), מסירים מהמדף את מה שכבר לא קיים במקום המקורי
        if (result.HasFlag(DragDropEffects.Move) || paths.Any(p => !Exists(p)))
        {
            _items.RemoveAll(p => !Exists(p));
            Save();
            Render();
        }
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Context.Log.Warn("פתיחה נכשלה: " + ex.Message); }
    }

    // ---------- אייקון הקובץ מהמערכת ----------
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO info, uint size, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    private const uint SHGFI_ICON = 0x100, SHGFI_SMALLICON = 0x1;

    private static ImageSource? IconFor(string path)
    {
        try
        {
            var info = new SHFILEINFO();
            if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_SMALLICON) == IntPtr.Zero || info.hIcon == IntPtr.Zero)
                return null;
            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally { DestroyIcon(info.hIcon); }
        }
        catch (Exception) { return null; }
    }
}

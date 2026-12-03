using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.VisualTools;

/// <summary>
/// צילום מהיר: אזור ללוח (סימון בגרירה), החלון הפעיל ללוח, והקלטת אזור ל-GIF
/// (עד 6 שניות, 10 תמונות בשנייה) שמועתק ללוח כקובץ.
/// בריחוף: "שמירה אוטומטית" שומרת כל צילום כקובץ PNG בתיקייה לבחירה (בנוסף להעתקה ללוח), ושם נשמרים גם קובצי ה-GIF.
/// </summary>
public sealed class QuickCaptureGadget : GadgetBase
{
    private TextBlock _status = null!;
    private IntPtr _lastForeign;
    private DispatcherTimer _watch = null!;
    private bool _recording;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(Tile("✂", "אזור", RegionSnip));
        row.Children.Add(Tile("🪟", "חלון", WindowSnip));
        row.Children.Add(Tile("🎞", "GIF", RecordGif));
        root.Children.Add(row);
        _status = Ui.Label("", 11, Ui.Subtle);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.Margin = new Thickness(0, 4, 0, 0);
        root.Children.Add(_status);
        _saveRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        BuildSaveRow();
        root.Children.Add(Ui.Reveal(_saveRow));
        // זוכרים את החלון האחרון שהיה פעיל ושאינו הבועה, בשביל "חלון"
        _watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _watch.Tick += (_, _) =>
        {
            var fg = ScreenTools.GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != ScreenTools.HostHandle(_status)) _lastForeign = fg;
        };
        _watch.Start();
        return root;
    }

    private StackPanel _saveRow = null!;
    private bool AutoSave => Context.Settings.Get("autoSave", false);
    private string SaveDir => Context.Settings.Get("saveDir", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "צילומי מסך"));

    /// <summary>שורת ההגדרות שמופיעה בריחוף: מתג שמירה אוטומטית, בחירת תיקייה ופתיחתה.</summary>
    private void BuildSaveRow()
    {
        _saveRow.Children.Clear();
        var toggle = Ui.NoDrag(Ui.Chip(AutoSave ? "💾 שמירה: פועלת" : "💾 שמירה: כבויה"));
        toggle.Opacity = AutoSave ? 1 : 0.6;
        toggle.ToolTip = "שמירה אוטומטית של כל צילום כקובץ PNG, בנוסף להעתקה ללוח";
        toggle.Click += (_, _) => { Context.Settings.Set("autoSave", !AutoSave); BuildSaveRow(); };
        _saveRow.Children.Add(toggle);
        var folder = Ui.NoDrag(Ui.Chip("📁 " + System.IO.Path.GetFileName(SaveDir.TrimEnd('\\'))));
        folder.ToolTip = "תיקיית השמירה: " + SaveDir + "\nלחיצה לבחירת תיקייה אחרת";
        folder.Margin = new Thickness(4, 0, 0, 0);
        folder.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "בחירת תיקייה לשמירת צילומים", InitialDirectory = Directory.Exists(SaveDir) ? SaveDir : "" };
            if (dlg.ShowDialog() == true) { Context.Settings.Set("saveDir", dlg.FolderName); Context.Settings.Set("autoSave", true); BuildSaveRow(); }
        };
        _saveRow.Children.Add(folder);
        var open = Ui.NoDrag(Ui.Chip("↗"));
        open.ToolTip = "פתיחת התיקייה";
        open.Margin = new Thickness(4, 0, 0, 0);
        open.Click += (_, _) => { try { Directory.CreateDirectory(SaveDir); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SaveDir}\"") { UseShellExecute = true }); } catch (Exception ex) { _status.Text = "שגיאה: " + ex.Message; } };
        _saveRow.Children.Add(open);
    }

    /// <summary>אם השמירה האוטומטית פועלת: שומר PNG בתיקייה ומחזיר את הנתיב.</summary>
    private async Task<string?> SaveIfEnabled(BitmapSource img)
    {
        if (!AutoSave) return null;
        var dir = SaveDir;
        Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, $"צילום {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
        var frozen = Detach(img);
        await Task.Run(() =>
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(frozen));
            using var fs = File.Create(path);
            enc.Save(fs);
        });
        return path;
    }

    private static Button Tile(string icon, string text, Action onClick)
    {
        var b = Ui.Tile("", text, out _);
        { var sp = (StackPanel)b.Content; sp.Children.RemoveAt(0); sp.Children.Insert(0, new TextBlock { Text = icon, FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center }); }
        b.Width = 62;
        b.Click += (_, _) => onClick();
        return Ui.NoDrag(b);
    }

    /// <summary>מריץ פעולה ומציג שגיאה בבועה במקום לקרוס.</summary>
    private async Task Safe(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex)
        {
            _recording = false;
            _status.Text = "שגיאה: " + ex.Message;
            Context.Log.Info("צילום מהיר: " + ex);
        }
    }

    /// <summary>הלוח עלול להיות תפוס לרגע על ידי תוכנה אחרת: מנסים כמה פעמים.</summary>
    private static async Task ClipboardRetry(Action set)
    {
        for (var i = 0; ; i++)
        {
            try { set(); return; }
            catch (System.Runtime.InteropServices.COMException) when (i < 8) { await Task.Delay(60); }
        }
    }

    /// <summary>אזור: סימון בגרירה על המסך, והתמונה מועתקת ללוח.</summary>
    private void RegionSnip()
    {
        var pick = new RegionPicker();
        pick.Picked += r => _ = Safe(async () =>
        {
            await Task.Delay(180); // שהחלון השקוף של הסימון ייעלם מהמסך לפני הצילום
            var img = ScreenTools.Capture(r.X, r.Y, r.Width, r.Height);
            await ClipboardRetry(() => Clipboard.SetImage(img));
            var saved = await SaveIfEnabled(img);
            _status.Text = saved is null ? $"האזור הועתק ללוח ({r.Width}×{r.Height})" : "הועתק ללוח ונשמר בתיקייה";
        });
        pick.Show();
        _status.Text = "סמנו אזור בגרירה (Esc לביטול)";
    }

    private void WindowSnip() => _ = Safe(async () =>
    {
        if (_lastForeign == IntPtr.Zero) { _status.Text = "לחצו קודם על החלון שרוצים לצלם"; return; }
        var r = ScreenTools.WindowBounds(_lastForeign);
        if (r.Width < 2 || r.Height < 2) { _status.Text = "החלון ממוזער"; return; }
        var img = ScreenTools.Capture(r.Left, r.Top, r.Width, r.Height);
        await ClipboardRetry(() => Clipboard.SetImage(img));
        var saved = await SaveIfEnabled(img);
        _status.Text = saved is null ? $"החלון הועתק ללוח ({r.Width}×{r.Height})" : "הועתק ללוח ונשמר בתיקייה";
    });

    // ---------- GIF ----------

    private void RecordGif()
    {
        if (_recording) { _recording = false; return; }
        var pick = new RegionPicker();
        pick.Picked += r => _ = Safe(() => RecordAsync(r));
        pick.Show();
        _status.Text = "סמנו אזור בגרירה (Esc לביטול)";
    }

    private async Task RecordAsync(Int32Rect r)
    {
        _recording = true;
        await Task.Delay(180); // שהחלון השקוף של הסימון ייעלם לפני התמונה הראשונה
        var frames = new List<BitmapSource>();
        var until = DateTime.Now.AddSeconds(6);
        // אזור גדול מוקטן לרוחב 640 כדי שהקובץ לא יהיה כבד
        var scale = Math.Min(1.0, 640.0 / r.Width);
        while (_recording && DateTime.Now < until)
        {
            _status.Text = $"מקליט... {(until - DateTime.Now).TotalSeconds:0} (לחיצה על GIF עוצרת)";
            BitmapSource f = ScreenTools.Capture(r.X, r.Y, r.Width, r.Height);
            if (scale < 1) f = new TransformedBitmap(f, new ScaleTransform(scale, scale));
            frames.Add(Detach(f));
            await Task.Delay(100);
        }
        _recording = false;
        _status.Text = "שומר...";
        var dir = AutoSave ? SaveDir : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var path = System.IO.Path.Combine(dir, $"הקלטה {DateTime.Now:yyyy-MM-dd HH-mm-ss}.gif");
        Directory.CreateDirectory(dir);
        await Task.Run(() => GifWriter.Write(path, frames, 10));
        var list = new System.Collections.Specialized.StringCollection { path };
        await ClipboardRetry(() => Clipboard.SetFileDropList(list));
        _status.Text = AutoSave ? "נשמר בתיקייה והועתק ללוח" : "נשמר בתמונות והועתק ללוח";
        Context.Log.Info("GIF: " + path);
    }

    /// <summary>עותק עצמאי של הפיקסלים (BGRA), שאפשר לקודד בחוט רקע בלי תלות בחלון או ב-GDI.</summary>
    private static BitmapSource Detach(BitmapSource src)
    {
        var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var stride = conv.PixelWidth * 4;
        var pixels = new byte[stride * conv.PixelHeight];
        conv.CopyPixels(pixels, stride, 0);
        var copy = BitmapSource.Create(conv.PixelWidth, conv.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        copy.Freeze();
        return copy;
    }

    public override void Dispose()
    {
        _recording = false;
        _watch?.Stop();
        base.Dispose();
    }

    /// <summary>חלון שקוף על כל שולחן העבודה לבחירת אזור בגרירה.</summary>
    private sealed class RegionPicker : Window
    {
        public event Action<Int32Rect>? Picked;
        private readonly Canvas _canvas = new() { Background = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)) };
        private readonly Rectangle _rect = new() { Stroke = Brushes.DeepSkyBlue, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(0x20, 0x6E, 0xC6, 0xFF)) };
        private Point? _start;

        public RegionPicker()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
            _canvas.Children.Add(_rect);
            Content = _canvas;
            KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
            MouseLeftButtonDown += (_, e) => { _start = e.GetPosition(this); CaptureMouse(); };
            MouseMove += (_, e) =>
            {
                if (_start is not Point s) return;
                var p = e.GetPosition(this);
                Canvas.SetLeft(_rect, Math.Min(s.X, p.X)); Canvas.SetTop(_rect, Math.Min(s.Y, p.Y));
                _rect.Width = Math.Abs(p.X - s.X); _rect.Height = Math.Abs(p.Y - s.Y);
            };
            MouseLeftButtonUp += (_, e) =>
            {
                if (_start is not Point s) return;
                ReleaseMouseCapture();
                var p = e.GetPosition(this);
                // המרה לפיקסלים פיזיים
                var a = PointToScreen(new Point(Math.Min(s.X, p.X), Math.Min(s.Y, p.Y)));
                var b = PointToScreen(new Point(Math.Max(s.X, p.X), Math.Max(s.Y, p.Y)));
                Close();
                if (b.X - a.X >= 8 && b.Y - a.Y >= 8) Picked?.Invoke(new Int32Rect((int)a.X, (int)a.Y, (int)(b.X - a.X), (int)(b.Y - a.Y)));
            };
            Loaded += (_, _) => Activate();
        }
    }
}

/// <summary>
/// כותב GIF מונפש: כל תמונה מקודדת בנפרד ב-GifBitmapEncoder של WPF, ואז הבלוקים מורכבים לקובץ אחד
/// עם השהיה בין תמונות ולולאה אינסופית. לוח הצבעים של כל תמונה נשמר כלוח מקומי שלה.
/// </summary>
internal static class GifWriter
{
    public static void Write(string path, IReadOnlyList<BitmapSource> frames, int fps)
    {
        var delay = (ushort)Math.Max(2, 100 / fps); // ביחידות של 1/100 שנייה
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        var first = true;
        foreach (var f in frames)
        {
            var enc = new GifBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(f));
            using var ms = new MemoryStream();
            enc.Save(ms);
            var g = ms.ToArray();
            // מבנה הפלט של WPF: כותרת (6) + תיאור מסך (7) + לוח צבעים גלובלי, ואז בלוקים
            var packed = g[10];
            var hasGct = (packed & 0x80) != 0;
            var gctSize = hasGct ? 3 * (1 << ((packed & 7) + 1)) : 0;
            var pos = 13 + gctSize;
            if (first)
            {
                w.Write(g, 0, 13); // GIF89a + תיאור מסך (כולל דגל הלוח הגלובלי)
                if (hasGct) w.Write(g, 13, gctSize);
                // NETSCAPE2.0: לולאה אינסופית
                w.Write(new byte[] { 0x21, 0xFF, 0x0B, (byte)'N', (byte)'E', (byte)'T', (byte)'S', (byte)'C', (byte)'A', (byte)'P', (byte)'E', (byte)'2', (byte)'.', (byte)'0', 0x03, 0x01, 0x00, 0x00, 0x00 });
            }
            // מדלגים על הרחבות קיימות עד תיאור התמונה (0x2C)
            while (pos < g.Length && g[pos] == 0x21)
            {
                pos += 2;
                while (pos < g.Length && g[pos] != 0) pos += g[pos] + 1;
                pos++;
            }
            if (pos >= g.Length || g[pos] != 0x2C) continue;
            // הרחבת בקרה גרפית עם השהיה
            w.Write(new byte[] { 0x21, 0xF9, 0x04, 0x04, (byte)(delay & 0xFF), (byte)(delay >> 8), 0x00, 0x00 });
            // תיאור התמונה: אם לתמונה אין לוח מקומי, משתמשים בלוח הגלובלי שלה כלוח מקומי
            var desc = g.AsSpan(pos, 10).ToArray();
            var localPacked = desc[9];
            if ((localPacked & 0x80) == 0 && hasGct && !first)
            {
                desc[9] = (byte)(0x80 | (localPacked & 0x40) | (packed & 7));
                w.Write(desc);
                w.Write(g, 13, gctSize);
            }
            else w.Write(desc);
            pos += 10;
            // הנתונים עד לסיום הקובץ (0x3B)
            var end = g.Length - 1;
            while (end > pos && g[end] != 0x3B) end--;
            w.Write(g, pos, end - pos);
            first = false;
        }
        w.Write((byte)0x3B);
    }
}

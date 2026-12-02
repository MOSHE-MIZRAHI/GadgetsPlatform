using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Gadgets.Plugins.Core.Text;

/// <summary>
/// זיהוי טקסט בתמונה (OCR) במחשב עצמו, בלי אינטרנט, דרך מנוע ה-OCR של Windows.
/// גוררים תמונה לבועה או לוחצים "הדבקת תמונה" (למשל אחרי צילום מסך), והטקסט מועתק ללוח.
/// השפות הן שפות ה-OCR שמותקנות ב-Windows (עברית נוספת דרך "שפה" בהגדרות).
/// </summary>
public sealed class ImageOcrGadget : GadgetBase
{
    private TextBox _text = null!;
    private TextBlock _status = null!;

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel { AllowDrop = true, Background = System.Windows.Media.Brushes.Transparent };
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var paste = Ui.NoDrag(Ui.Chip("📋 הדבקת תמונה"));
        paste.Click += async (_, _) =>
        {
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } img) await Recognize(img);
            else if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is { Count: > 0 } files) await RecognizeFile(files[0]!);
            else _status.Text = "אין תמונה בלוח";
        };
        DockPanel.SetDock(paste, Dock.Right);
        bar.Children.Add(paste);
        _status = Ui.Label("גררו תמונה או הדביקו מהלוח", 11, Ui.Subtle);
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        _text = Ui.NoDrag(Ui.Input(multiline: true));
        _text.IsReadOnly = true;
        root.Children.Add(_text);
        root.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        root.Drop += async (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) await RecognizeFile(f[0]); };
        return root;
    }

    private async Task RecognizeFile(string path)
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.UriSource = new Uri(path);
            img.EndInit();
            img.Freeze();
            await Recognize(img);
        }
        catch (Exception ex) { _status.Text = "לא ניתן לפתוח את הקובץ: " + ex.Message; }
    }

    private async Task Recognize(BitmapSource img)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null) { _status.Text = "אין שפת OCR מותקנת ב-Windows"; return; }
        _status.Text = "מזהה...";
        try
        {
            // WPF → PNG בזיכרון → SoftwareBitmap של Windows
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
            using var ms = new MemoryStream();
            enc.Save(ms);
            ms.Position = 0;
            using var stream = ms.AsRandomAccessStream();
            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            using var bmp = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            var result = await engine.RecognizeAsync(bmp);
            var text = string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));
            _text.Text = text;
            if (text.Length > 0) { ClipboardWatcher.SetText(text); _status.Text = $"{result.Lines.Count} שורות · הועתק ללוח"; }
            else _status.Text = "לא נמצא טקסט";
        }
        catch (Exception ex) { _status.Text = "הזיהוי נכשל: " + ex.Message; }
    }
}

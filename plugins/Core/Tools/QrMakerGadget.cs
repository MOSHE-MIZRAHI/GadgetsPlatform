using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Microsoft.Win32;
using QRCoder;

namespace Gadgets.Plugins.Core.Tools;

/// <summary>
/// יוצר QR: מקלידים טקסט או קישור (או לוקחים מהלוח) ומקבלים קוד QR. אפשר להעתיק את התמונה או לשמור PNG.
/// </summary>
public sealed class QrMakerGadget : GadgetBase
{
    private TextBox _input = null!;
    private Image _img = null!;
    private byte[]? _png;

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel { LastChildFill = true };
        _input = Ui.NoDrag(Ui.Input(Context.Settings.Get("text", "https://"), ltr: true));
        _input.TextChanged += (_, _) => { Context.Settings.Set("text", _input.Text); Render(); };
        DockPanel.SetDock(_input, Dock.Top);
        root.Children.Add(_input);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        var paste = Ui.NoDrag(Ui.Chip("📋 מהלוח"));
        paste.Click += (_, _) => { try { if (Clipboard.ContainsText()) _input.Text = Clipboard.GetText(); } catch { } };
        var copy = Ui.NoDrag(Ui.Chip("⧉ העתקה"));
        copy.Click += (_, _) => { if (_img.Source is BitmapSource b) try { Clipboard.SetImage(b); } catch { } };
        var save = Ui.NoDrag(Ui.Chip("💾 שמירה"));
        save.Click += (_, _) => Save();
        bar.Children.Add(paste); bar.Children.Add(copy); bar.Children.Add(save);
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(Ui.Reveal(bar));

        _img = new Image { Margin = new Thickness(0, 6, 0, 0), Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(_img, BitmapScalingMode.NearestNeighbor);
        root.Children.Add(_img);
        Render();
        return root;
    }

    private void Render()
    {
        var text = _input.Text.Trim();
        if (text.Length == 0) { _img.Source = null; _png = null; return; }
        try
        {
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
            _png = new PngByteQRCode(data).GetGraphic(10, [0, 0, 0], [255, 255, 255], true);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = new MemoryStream(_png);
            bmp.EndInit();
            bmp.Freeze();
            _img.Source = bmp;
        }
        catch (Exception ex) { Context.Log.Info("QR: " + ex.Message); _img.Source = null; }
    }

    private void Save()
    {
        if (_png is null) return;
        var dlg = new SaveFileDialog { Filter = "PNG|*.png", FileName = "qr.png" };
        if (dlg.ShowDialog() == true) try { File.WriteAllBytes(dlg.FileName, _png); } catch { }
    }
}

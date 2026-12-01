using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gadgets.Host;

/// <summary>הלוגו של התוכנה ("בועה ומד"), מוטמע כמשאב: אייקון למגש ולחלונות.</summary>
internal static class AppIcon
{
    private const string ResourceName = "Gadgets.AppIcon.ico";
    private static ImageSource? s_image;

    public static Stream OpenStream() =>
        typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName)
        ?? throw new InvalidOperationException("אייקון התוכנה חסר");

    /// <summary>האייקון לחלונות WPF (כל הגדלים, Windows בוחר את המתאים).</summary>
    public static ImageSource Image
    {
        get
        {
            if (s_image != null) return s_image;
            using var stream = OpenStream();
            var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
            frame.Freeze();
            return s_image = frame;
        }
    }
}

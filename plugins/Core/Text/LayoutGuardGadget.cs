using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Text;

/// <summary>
/// שומר שפת מקלדת: מציג את שפת ההקלדה בחלון הפעיל (עב / EN) ומתריע כש-Caps Lock דולק.
/// לחיצה ממירה טקסט שהוקלד בשפה הלא נכונה ונמצא בלוח (akuo ↔ שלום) ומעתיקה את התיקון ללוח.
/// </summary>
public sealed class LayoutGuardGadget : GadgetBase
{
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr pid);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);

    // פריסת המקלדת העברית הסטנדרטית מול האנגלית (QWERTY)
    private const string En = "qwertyuiopasdfghjkl;'zxcvbnm,./`";
    private const string He = "/'קראטוןםפשדגכעיחלךף,זסבהנמצתץ.;";

    private TextBlock _lang = null!, _caps = null!, _status = null!;
    private DispatcherTimer _timer = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _lang = Ui.Label("", 28, null, FontWeights.SemiBold);
        row.Children.Add(_lang);
        _caps = Ui.Label("⇪ CAPS", 13, Ui.Danger, FontWeights.SemiBold, ltr: true);
        _caps.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Add(_caps);
        root.Children.Add(row);
        var fix = Ui.NoDrag(Ui.Chip("🔁 תיקון הטקסט שבלוח"));
        fix.HorizontalAlignment = HorizontalAlignment.Center;
        fix.ToolTip = "ממיר טקסט שהוקלד בשפה הלא נכונה (akuo ← שלום) ומעתיק את התיקון ללוח";
        fix.Click += (_, _) => FixClipboard();
        root.Children.Add(fix);
        _status = Ui.Label("", 11, Ui.Subtle);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        root.Children.Add(_status);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
        return root;
    }

    private void Tick()
    {
        if (Context.IsHostHidden) return;
        var fg = ScreenTools.GetForegroundWindow();
        var hkl = GetKeyboardLayout(GetWindowThreadProcessId(fg, IntPtr.Zero));
        var lang = (int)(hkl.ToInt64() & 0xFFFF);
        _lang.Text = lang switch
        {
            0x040D => "עב",
            0x0409 or 0x0809 => "EN",
            0x0419 => "RU",
            0x0401 or 0x0C01 => "AR",
            _ => new System.Globalization.CultureInfo(lang).TwoLetterISOLanguageName.ToUpperInvariant(),
        };
        _caps.Visibility = Keyboard.IsKeyToggled(Key.CapsLock) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FixClipboard()
    {
        var text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
        if (text.Length == 0) { _status.Text = "אין טקסט בלוח"; return; }
        var fixedText = Convert(text);
        ClipboardWatcher.SetText(fixedText);
        _status.Text = fixedText;
    }

    /// <summary>הכיוון נקבע לפי רוב האותיות: יותר עברית → ממירים לאנגלית, ולהפך.</summary>
    public static string Convert(string text)
    {
        var hebrew = text.Count(c => c is >= 'א' and <= 'ת');
        var latin = text.Count(char.IsAsciiLetter);
        var (from, to) = hebrew > latin ? (He, En) : (En, He);
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            var i = from.IndexOf(char.ToLowerInvariant(ch));
            sb.Append(i >= 0 ? to[i] : ch);
        }
        return sb.ToString();
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

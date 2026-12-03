using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gadgets.Host.Services;

namespace Gadgets.Host;

/// <summary>
/// כשמפעילים גרסה חדשה בזמן שגרסה אחרת כבר פתוחה (למשל Gadgets-v0.13.0.exe פתוח ומפעילים את 0.14.1),
/// מציעים בחלון קטן לסגור את הישנה בלחיצת כפתור ולהמשיך עם החדשה.
/// </summary>
internal static class OldVersion
{
    /// <summary>מחזיר true אם הייתה גרסה אחרת פתוחה, המשתמש אישר, והיא נסגרה.</summary>
    public static bool TryReplace()
    {
        try
        {
            var myPath = Environment.ProcessPath ?? "";
            var myVer = Version(myPath);
            var me = Environment.ProcessId;
            var other = Process.GetProcesses().FirstOrDefault(p =>
            {
                if (p.Id == me || !p.ProcessName.StartsWith("Gadgets", StringComparison.OrdinalIgnoreCase)) return false;
                try { return FileVersionInfo.GetVersionInfo(p.MainModule!.FileName).CompanyName == "Gadgets Platform"; }
                catch { return false; }
            });
            if (other == null) return false;
            var otherPath = other.MainModule!.FileName;
            var otherVer = Version(otherPath);
            // אותה גרסה מאותו קובץ: ההתנהגות הרגילה (פותחים את לוח הבקרה של המופע הפתוח)
            if (otherVer == myVer && string.Equals(otherPath, myPath, StringComparison.OrdinalIgnoreCase)) return false;
            if (!Ask(otherVer, myVer)) return false;

            // סגירה מסודרת (גרסאות מ-0.14.1 מכירות את ההודעה), ואם לא נסגרה תוך 3 שניות: סגירה בכוח
            var m = Interop.MessageWindow.ExitMessage;
            if (m != 0) Interop.NativeMethods.PostMessage(new IntPtr(0xffff), m, IntPtr.Zero, IntPtr.Zero);
            if (!other.WaitForExit(3000)) { other.Kill(true); other.WaitForExit(3000); }
            Logger.Info($"גרסה {otherVer} נסגרה לטובת {myVer}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Info("החלפת גרסה: " + ex.Message);
            return false;
        }
    }

    private static string Version(string path)
    {
        var v = FileVersionInfo.GetVersionInfo(path).ProductVersion ?? "";
        var plus = v.IndexOf('+');
        return plus > 0 ? v[..plus] : v;
    }

    /// <summary>חלון שאלה קטן בעיצוב כהה (ערכות הנושא עוד לא נטענו בשלב הזה).</summary>
    private static bool Ask(string oldVer, string newVer)
    {
        var fg = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF7));
        var accent = new SolidColorBrush(Color.FromRgb(0x7C, 0x5C, 0xD6));
        var result = false;
        var w = new Window
        {
            Title = "גאדג'טים", Width = 400, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = Brushes.Transparent, Topmost = true, FlowDirection = FlowDirection.RightToLeft,
        };
        var stack = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        stack.Children.Add(new TextBlock { Text = "גרסה אחרת כבר פתוחה", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = fg });
        stack.Children.Add(new TextBlock
        {
            Text = $"גרסה {(oldVer.Length > 0 ? oldVer : "קודמת")} של גאדג'טים פועלת כרגע. לסגור אותה ולפתוח את הגרסה החדשה ({newVer})? הבועות וההגדרות נשמרות.",
            FontSize = 13.5, Foreground = fg, Opacity = 0.85, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 16),
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        Button Btn(string text, Brush bg, bool value)
        {
            var b = new Button { Content = text, Foreground = fg, Background = bg, BorderThickness = new Thickness(0), Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 0, 0), FontSize = 13.5, Cursor = System.Windows.Input.Cursors.Hand };
            b.Template = RoundTemplate();
            b.Click += (_, _) => { result = value; w.Close(); };
            return b;
        }
        buttons.Children.Add(Btn("סגירת הגרסה הישנה", accent, true));
        var cancel = Btn("ביטול", new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), false);
        cancel.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(cancel);
        stack.Children.Add(buttons);
        w.Content = new Border { CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.FromRgb(0x24, 0x1E, 0x38)), Child = stack, BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1) };
        w.MouseLeftButtonDown += (_, _) => { try { w.DragMove(); } catch { } };
        w.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) w.Close(); };
        w.ShowDialog();
        return result;
    }

    /// <summary>כפתור מעוגל פשוט.</summary>
    private static ControlTemplate RoundTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        border.AppendChild(cp);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }
}

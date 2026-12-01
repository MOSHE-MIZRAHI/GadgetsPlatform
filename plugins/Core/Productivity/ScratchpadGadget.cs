using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Productivity;

/// <summary>
/// פתקית מהירה: כותבים ישירות בתוך הבועה, והטקסט נשמר אוטומטית שנייה אחרי ההקלדה האחרונה.
/// אפשר לפתוח כמה פתקיות, לכל אחת תוכן משלה.
/// </summary>
public sealed class ScratchpadGadget : GadgetBase
{
    private const string TextKey = "text";
    private TextBox _box = null!;
    private TextBlock _hint = null!;
    private DispatcherTimer _save = null!;

    public override FrameworkElement CreateView()
    {
        var root = new Grid { Margin = new Thickness(2) };

        _box = Ui.Input(Context.Settings.Get(TextKey, ""), multiline: true);
        _box.Background = Brushes.Transparent;
        _box.BorderThickness = new Thickness(0);
        _box.FontSize = 13.5;
        _box.Padding = new Thickness(4);
        _box.TextChanged += (_, _) =>
        {
            _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _save.Stop();
            _save.Start();
        };
        root.Children.Add(_box);

        _hint = Ui.Label("✎ כתבו כאן…", 13, Ui.Subtle);
        _hint.Margin = new Thickness(8, 6, 8, 0);
        _hint.VerticalAlignment = VerticalAlignment.Top;
        _hint.IsHitTestVisible = false;
        _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        root.Children.Add(_hint);

        _save = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _save.Tick += (_, _) => Save();
        return root;
    }

    private void Save()
    {
        _save.Stop();
        Context.Settings.Set(TextKey, _box.Text);
    }

    public override void Dispose()
    {
        if (_save?.IsEnabled == true) Save(); // לא מאבדים את ההקלדה האחרונה
        Context.Settings.Flush();
        base.Dispose();
    }
}

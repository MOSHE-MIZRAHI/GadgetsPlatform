using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Common;

/// <summary>
/// עזרי עיצוב משותפים לגאדג'טי הליבה.
/// הסגנונות נבנים מ-XAML כמחרוזת (XamlReader) ולא מקובץ משאבים,
/// כי משאבי pack:// לא תמיד נמצאים כשה-DLL נטען בהקשר טעינה נפרד.
/// </summary>
internal static class Ui
{
    /// <summary>גופן האייקונים של Windows (Fluent ב-11, MDL2 ב-10).</summary>
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static readonly Brush Text = Frozen(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF));
    public static readonly Brush Subtle = Frozen(Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF));
    public static readonly Brush Faint = Frozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
    public static readonly Brush Accent = Frozen(Color.FromRgb(0x6E, 0xC6, 0xFF));
    public static readonly Brush Good = Frozen(Color.FromRgb(0x5E, 0xE6, 0xA8));
    public static readonly Brush Warn = Frozen(Color.FromRgb(0xFF, 0xC1, 0x5E));
    public static readonly Brush Danger = Frozen(Color.FromRgb(0xFF, 0x6B, 0x6B));

    // אייקונים (קודי תווים בגופן Segoe MDL2 / Fluent)
    public const string IcoPrev = "";
    public const string IcoNext = "";
    public const string IcoPlay = "";
    public const string IcoPause = "";
    public const string IcoSwitch = "";
    public const string IcoPower = "";
    public const string IcoRestart = "";
    public const string IcoSignOut = "";
    public const string IcoLock = "";
    public const string IcoSpeaker = "";
    public const string IcoHeadphones = "";
    public const string IcoMute = "";
    public const string IcoMic = "";
    public const string IcoMicOff = "";
    public const string IcoCamera = "";
    public const string IcoBrightness = "";
    public const string IcoPlug = "";
    public const string IcoBattery = "";
    public const string IcoMusic = "";

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static ResourceDictionary? s_styles;

    /// <summary>הסגנונות של הפלאגין (נבנים פעם אחת).</summary>
    private static ResourceDictionary Styles => s_styles ??= (ResourceDictionary)XamlReader.Parse("""
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <!-- כפתור עגול לאייקון -->
          <Style x:Key="Round" TargetType="Button">
            <Setter Property="Foreground" Value="{DynamicResource TextBrush}" />
            <Setter Property="Background" Value="{DynamicResource ControlFill}" />
            <Setter Property="Cursor" Value="Hand" />
            <Setter Property="Focusable" Value="False" />
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="Button">
                  <Grid>
                    <Ellipse x:Name="Bg" Fill="{TemplateBinding Background}" />
                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                  </Grid>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Bg" Property="Fill" Value="{DynamicResource ControlFillHover}" />
                      <Setter TargetName="Bg" Property="Stroke" Value="{DynamicResource SubtleTextBrush}" />
                    </Trigger>
                    <Trigger Property="IsPressed" Value="True">
                      <Setter TargetName="Bg" Property="Fill" Value="{DynamicResource AccentSoftBrush}" />
                    </Trigger>
                    <Trigger Property="IsEnabled" Value="False">
                      <Setter Property="Opacity" Value="0.4" />
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <!-- כפתור מלבני מעוגל עם אייקון וטקסט -->
          <Style x:Key="Tile" TargetType="Button">
            <Setter Property="Foreground" Value="{DynamicResource TextBrush}" />
            <Setter Property="Background" Value="{DynamicResource ControlFill}" />
            <Setter Property="Cursor" Value="Hand" />
            <Setter Property="Focusable" Value="False" />
            <Setter Property="Padding" Value="6,4" />
            <Setter Property="HorizontalContentAlignment" Value="Center" />
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="Button">
                  <Border x:Name="Bd" Background="{TemplateBinding Background}" CornerRadius="10"
                          Padding="{TemplateBinding Padding}" BorderThickness="1" BorderBrush="Transparent">
                    <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center" />
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Bd" Property="BorderBrush" Value="{DynamicResource SubtleTextBrush}" />
                    </Trigger>
                    <Trigger Property="IsPressed" Value="True">
                      <Setter TargetName="Bd" Property="Background" Value="{DynamicResource AccentSoftBrush}" />
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
        </ResourceDictionary>
        """);

    /// <summary>סגנון מהמארח (Themes/Glass.xaml), למשל BubbleSlider או BubblePill.</summary>
    public static Style? HostStyle(string key) => Application.Current?.TryFindResource(key) as Style;

    /// <summary>
    /// משייך מברשת לאלמנט. המברשות Text, Subtle, Faint ו-Accent משויכות כמשאב של ערכת הנושא
    /// (SetResourceReference), כדי שיתעדכנו מיד כשהמשתמש מחליף ערכת נושא. צבעי סטטוס נשארים קבועים.
    /// </summary>
    public static void Paint(FrameworkElement el, DependencyProperty prop, Brush? brush)
    {
        var key = brush is null || brush == Text ? ThemeKeys.Text
            : brush == Subtle ? ThemeKeys.SubtleText
            : brush == Faint ? ThemeKeys.Track
            : brush == Accent ? ThemeKeys.Accent
            : null;
        if (key != null) el.SetResourceReference(prop, key);
        else el.SetValue(prop, brush);
    }

    public static TextBlock Label(string text = "", double size = 12, Brush? brush = null,
        FontWeight? weight = null, bool ltr = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FlowDirection = ltr ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Paint(tb, TextBlock.ForegroundProperty, brush);
        return tb;
    }

    public static TextBlock Glyph(string glyph, double size = 14, Brush? brush = null)
    {
        var tb = new TextBlock
        {
            Text = glyph,
            FontFamily = Icons,
            FontSize = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            // אייקונים לא מתהפכים בעברית (חץ "הבא" נשאר חץ ימינה כמו בכל נגן)
            FlowDirection = FlowDirection.LeftToRight,
        };
        Paint(tb, TextBlock.ForegroundProperty, brush);
        return tb;
    }

    /// <summary>כפתור עגול עם אייקון.</summary>
    public static Button RoundButton(string glyph, string tooltip, double size = 32, double glyphSize = 14) => new()
    {
        Style = (Style)Styles["Round"],
        Width = size,
        Height = size,
        Content = Glyph(glyph, glyphSize),
        ToolTip = tooltip,
        Margin = new Thickness(3, 0, 3, 0),
    };

    /// <summary>כפתור "אריח": אייקון מעל טקסט.</summary>
    public static Button Tile(string glyph, string text, out TextBlock textBlock)
    {
        textBlock = Label(text, 11);
        textBlock.HorizontalAlignment = HorizontalAlignment.Center;
        textBlock.TextAlignment = TextAlignment.Center;
        var stack = new StackPanel();
        stack.Children.Add(Glyph(glyph, 18));
        stack.Children.Add(textBlock);
        textBlock.Margin = new Thickness(0, 3, 0, 0);
        return new Button { Style = (Style)Styles["Tile"], Content = stack, Margin = new Thickness(3) };
    }

    /// <summary>שורה לחיצה ברוחב מלא (ברשימות), בסגנון האריח.</summary>
    public static Button RowButton(UIElement content, string? tooltip = null) => NoDrag(new Button
    {
        Style = (Style)Styles["Tile"],
        Content = content,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        Padding = new Thickness(6, 3, 6, 3),
        Margin = new Thickness(0, 1, 0, 1),
        ToolTip = tooltip,
    });

    /// <summary>כפתור טקסט קטן (גלולה).</summary>
    public static Button Chip(string text) => new()
    {
        Style = (Style)Styles["Tile"],
        Content = Label(text, 11),
        Padding = new Thickness(8, 3, 8, 3),
        Margin = new Thickness(2),
    };

    /// <summary>מחוון בעיצוב המארח.</summary>
    public static Slider Slider(double min = 0, double max = 100)
    {
        var s = new System.Windows.Controls.Slider { Minimum = min, Maximum = max, SmallChange = 1, LargeChange = 10 };
        if (HostStyle("BubbleSlider") is Style st) s.Style = st;
        return s;
    }

    /// <summary>מסמן אלמנט שיוצג רק כשהבועה ערה.</summary>
    public static T Reveal<T>(T el) where T : UIElement
    {
        BubbleUi.SetRevealOnActive(el, true);
        return el;
    }

    /// <summary>תיבת טקסט בעיצוב הבועה (צבעי ערכת הנושא, בלי מסגרת כבדה).</summary>
    /// <summary>
    /// עוטף תיבת חיפוש עם איקס קטן בסוף השורה, שמופיע רק כשיש טקסט ומנקה הכל בלחיצה אחת.
    /// </summary>
    public static Grid Clearable(TextBox tb)
    {
        var g = new Grid();
        var p = tb.Padding;
        tb.Padding = new Thickness(p.Left + (tb.FlowDirection == FlowDirection.RightToLeft ? 20 : 0), p.Top, p.Right + (tb.FlowDirection == FlowDirection.RightToLeft ? 0 : 20), p.Bottom);
        g.Children.Add(tb);
        var x = new Button
        {
            Content = "✕", FontSize = 10, Width = 18, Height = 18, Padding = new Thickness(0),
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 3, 0), ToolTip = "ניקוי",
            Focusable = false, Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Collapsed : Visibility.Visible,
            // הצד של סוף השורה: שמאל בעברית, ימין באנגלית
            HorizontalAlignment = tb.FlowDirection == FlowDirection.RightToLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            FlowDirection = FlowDirection.LeftToRight,
        };
        x.Template = FlatTemplate();
        x.SetResourceReference(Control.ForegroundProperty, ThemeKeys.SubtleText);
        x.Click += (_, _) => { tb.Clear(); tb.Focus(); };
        tb.TextChanged += (_, _) => x.Visibility = tb.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        g.Children.Add(NoDrag(x));
        return g;
    }

    private static ControlTemplate? s_flat;
    private static ControlTemplate FlatTemplate()
    {
        if (s_flat != null) return s_flat;
        var t = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        t.VisualTree = border;
        t.Seal();
        return s_flat = t;
    }

    public static TextBox Input(string text = "", bool multiline = false, bool ltr = false)
    {
        var tb = new TextBox
        {
            Text = text,
            FontSize = 12.5,
            Padding = new Thickness(6, 4, 6, 4),
            BorderThickness = new Thickness(1),
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            FlowDirection = ltr ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
        };
        tb.SetResourceReference(Control.ForegroundProperty, ThemeKeys.Text);
        tb.SetResourceReference(TextBoxBase.CaretBrushProperty, ThemeKeys.Text);
        tb.SetResourceReference(Control.BackgroundProperty, ThemeKeys.ControlFill);
        tb.SetResourceReference(Control.BorderBrushProperty, ThemeKeys.Track);
        tb.SetResourceReference(TextBoxBase.SelectionBrushProperty, ThemeKeys.Accent);
        return tb;
    }

    /// <summary>מסמן שלחיצה על האלמנט לא תגרור את הבועה.</summary>
    public static T NoDrag<T>(T el) where T : UIElement
    {
        BubbleUi.SetNoDrag(el, true);
        return el;
    }

    /// <summary>נקודת סטטוס עגולה.</summary>
    public static System.Windows.Shapes.Ellipse Dot(Brush fill, double size = 9) => new()
    {
        Width = size,
        Height = size,
        Fill = fill,
        VerticalAlignment = VerticalAlignment.Center,
    };
}

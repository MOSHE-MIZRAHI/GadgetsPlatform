using System.Windows;
using System.Windows.Controls;
using Gadgets.Sdk;

namespace MyCompany.MyGadget;

/// <summary>
/// תבנית לגאדג'ט: מונה לחיצות. מדגים הגדרות שנשמרות, צבעי ערכת נושא,
/// פקדים שמופיעים רק כשהבועה ערה, ומתג בלוח ההגדרות של הבועה.
/// </summary>
public sealed class CounterGadget : GadgetBase, IHasGadgetOptions
{
    private const string CountKey = "count";
    private TextBlock _number = null!;
    private int _count;

    public IReadOnlyList<GadgetToggleOption> Options { get; } =
        [new("bigFont", "ספרות גדולות")];

    public void OnOptionChanged(string key, bool value)
    {
        if (key == "bigFont") _number.FontSize = value ? 48 : 32;
    }

    public override FrameworkElement CreateView()
    {
        _count = Context.Settings.Get(CountKey, 0);

        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        _number = new TextBlock
        {
            Text = _count.ToString(),
            FontSize = Context.Settings.Get("bigFont", false) ? 48 : 32,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _number.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Text); // מתעדכן עם ערכת הנושא
        root.Children.Add(_number);

        var plus = new Button { Content = "+1", Padding = new Thickness(14, 4, 14, 4), HorizontalAlignment = HorizontalAlignment.Center };
        plus.Click += (_, _) =>
        {
            _count++;
            _number.Text = _count.ToString();
            Context.Settings.Set(CountKey, _count); // נשמר אוטומטית לדיסק
        };
        BubbleUi.SetRevealOnActive(plus, true); // מופיע רק בריחוף/מגע
        root.Children.Add(plus);

        Context.Log.Info("מונה הלחיצות עלה");
        return root;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Gadgets.Sdk;
using Gadgets.Sdk.Services;

namespace Gadgets.Plugins.SystemMonitor;

/// <summary>
/// גאדג'ט מעבד וזיכרון. דוגמה מלאה לשימוש ב-SDK:
///  • קבלת שירות מערכת דרך GetService (עם הרשאה מוצהרת ב-manifest)
///  • שמירת העדפה בהגדרות (מצב תצוגה: טבעות או פסים)
///  • פקד שמופיע רק בהתעוררות (BubbleUi.RevealOnActive)
///  • מתג משלו בלוח ההגדרות של הבועה (IHasGadgetOptions): הצגת מהירות המעבד
/// התצוגה נבנית בקוד ולא ב-XAML: כך אין תלות בטעינת משאבי pack:// מהקשר טעינה נפרד.
/// </summary>
public sealed class CpuRamGadget : GadgetBase, IHasGadgetOptions
{
    private const string ModeKey = "displayMode";
    private const string SpeedKey = "showCpuSpeed";

    private bool _showSpeed;
    private bool _trackingSpeed;
    private TextBlock _cpuDetails = null!;

    public IReadOnlyList<GadgetToggleOption> Options { get; } =
        [new GadgetToggleOption(SpeedKey, "הצגת מהירות מעבד (GHz)", false)];

    public void OnOptionChanged(string key, bool value)
    {
        if (key != SpeedKey) return;
        _showSpeed = value;
        UpdateSpeedTracking();
        OnUpdated(null, EventArgs.Empty);
    }

    /// <summary>המהירות נדגמת רק כשהמתג דלוק, כדי לא לצרוך משאבים לחינם.</summary>
    private void UpdateSpeedTracking()
    {
        if (_info is null || _showSpeed == _trackingSpeed) return;
        _info.TrackCpuSpeed(_showSpeed);
        _trackingSpeed = _showSpeed;
    }

    private ISystemInfoService? _info;
    private RingGauge _cpuRing = null!, _ramRing = null!;
    private TextBlock _ramDetails = null!;
    private ProgressBarRow _cpuBar = null!, _ramBar = null!;
    private Grid _ringsView = null!;
    private StackPanel _barsView = null!;
    private Button _modeButton = null!;
    private string _mode = "rings";

    public override void Initialize(IGadgetContext context)
    {
        base.Initialize(context);
        _mode = context.Settings.Get(ModeKey, "rings");
        _showSpeed = context.Settings.Get(SpeedKey, false);
        _info = context.GetService<ISystemInfoService>();
        if (_info is null) context.Log.Warn("שירות המידע אינו זמין בגרסת המארח הזו");
        UpdateSpeedTracking();
    }

    public override FrameworkElement CreateView()
    {
        var root = new Grid();

        // --- מצב טבעות ---
        _cpuRing = new RingGauge { Label = "מעבד", Margin = new Thickness(4) };
        _ramRing = new RingGauge { Label = "זיכרון", Margin = new Thickness(4) };
        _ringsView = new Grid { Margin = new Thickness(4, 6, 4, 0) };
        _ringsView.RowDefinitions.Add(new RowDefinition());
        _ringsView.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _ringsView.ColumnDefinitions.Add(new ColumnDefinition());
        _ringsView.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_cpuRing, 0);
        Grid.SetColumn(_ramRing, 1);
        _ringsView.Children.Add(_cpuRing);
        _ringsView.Children.Add(_ramRing);

        // שורת פרטים מתחת לכל טבעת: מהירות מתחת למעבד, GB מתחת לזיכרון
        _cpuDetails = DetailsText();
        _ramDetails = DetailsText();
        Grid.SetRow(_cpuDetails, 1);
        Grid.SetRow(_ramDetails, 1);
        Grid.SetColumn(_cpuDetails, 0);
        Grid.SetColumn(_ramDetails, 1);
        _ringsView.Children.Add(_cpuDetails);
        _ringsView.Children.Add(_ramDetails);

        // --- מצב פסים ---
        _cpuBar = new ProgressBarRow("מעבד");
        _ramBar = new ProgressBarRow("זיכרון");
        _barsView = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
        _barsView.Children.Add(_cpuBar);
        _barsView.Children.Add(_ramBar);

        root.Children.Add(_ringsView);
        root.Children.Add(_barsView);

        // --- כפתור החלפת תצוגה: מופיע רק בהתעוררות ---
        _modeButton = new Button
        {
            Content = "◐",
            ToolTip = "החלפת תצוגה",
            Width = 24,
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Focusable = false,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        if (Application.Current?.TryFindResource("BubbleIconButton") is Style s) _modeButton.Style = s;
        BubbleUi.SetRevealOnActive(_modeButton, true);
        _modeButton.Click += (_, _) =>
        {
            _mode = _mode == "rings" ? "bars" : "rings";
            Context.Settings.Set(ModeKey, _mode);
            ApplyMode();
        };
        root.Children.Add(_modeButton);

        ApplyMode();
        if (_info != null)
        {
            _info.Updated += OnUpdated;
            OnUpdated(null, EventArgs.Empty);
        }
        return root;
    }

    private static TextBlock DetailsText()
    {
        var tb = new TextBlock
        {
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2),
            FlowDirection = FlowDirection.LeftToRight,
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.SubtleText);
        return tb;
    }

    private void ApplyMode()
    {
        _ringsView.Visibility = _mode == "rings" ? Visibility.Visible : Visibility.Collapsed;
        _barsView.Visibility = _mode == "bars" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnUpdated(object? sender, EventArgs e)
    {
        if (_info is null) return;
        var cpu = _info.CpuUsagePercent;
        var mem = _info.Memory;
        var memText = $"{mem.UsedGb:0.0} / {mem.TotalGb:0.0} GB";

        AnimateTo(_cpuRing, cpu);
        AnimateTo(_ramRing, mem.UsedPercent);
        var speed = _showSpeed && _info.CpuSpeedGhz is double ghz ? $"{ghz:0.00} GHz" : null;

        _ramDetails.Text = memText;
        _cpuDetails.Text = speed ?? "";
        _cpuDetails.Visibility = speed is null ? Visibility.Collapsed : Visibility.Visible;
        _cpuBar.Update(cpu, speed is null ? $"{cpu:0}%" : $"{cpu:0}% · {speed}");
        _ramBar.Update(mem.UsedPercent, memText);
    }

    private static void AnimateTo(RingGauge g, double v) =>
        g.BeginAnimation(RingGauge.ValueProperty,
            new DoubleAnimation(v, TimeSpan.FromMilliseconds(600)) { EasingFunction = new QuadraticEase() });

    public override void Dispose()
    {
        // חשוב: לבטל מנוי לשירות, אחרת הבועה הסגורה תמשיך לקבל עדכונים
        if (_info != null)
        {
            _info.Updated -= OnUpdated;
            if (_trackingSpeed) _info.TrackCpuSpeed(false);
            _trackingSpeed = false;
        }
        base.Dispose();
    }
}

/// <summary>שורת פס התקדמות דקה עם כותרת וערך.</summary>
internal sealed class ProgressBarRow : StackPanel
{
    private readonly TextBlock _value;
    private readonly Border _fill;
    private readonly Border _track;

    public ProgressBarRow(string title)
    {
        Margin = new Thickness(0, 6, 0, 6);
        var header = new DockPanel();
        // ערכים מספריים באנגלית: LTR, כדי ש-"14.9 / 31.6 GB" לא יתהפך. ב-RTL, Dock.Right = צד שמאל במסך
        _value = new TextBlock { FontSize = 11, FlowDirection = FlowDirection.LeftToRight };
        _value.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.SubtleText);
        DockPanel.SetDock(_value, Dock.Right);
        header.Children.Add(_value);
        var titleText = new TextBlock { Text = title, FontSize = 12.5 };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Text);
        header.Children.Add(titleText);
        Children.Add(header);

        _fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        _track = new Border
        {
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Margin = new Thickness(0, 4, 0, 0),
            Child = _fill,
        };
        _track.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Track);
        Children.Add(_track);
    }

    public void Update(double percent, string text)
    {
        _value.Text = text;
        _fill.Background = new SolidColorBrush(RingGauge.ColorFor(percent));
        var target = Math.Max(0, _track.ActualWidth * Math.Clamp(percent, 0, 100) / 100);
        _fill.BeginAnimation(WidthProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(500)));
    }
}

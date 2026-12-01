using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Gadgets.Sdk;

namespace Gadgets.Plugins.SystemMonitor;

/// <summary>
/// מד עגול מינימליסטי: טבעת רקע, קשת לפי הערך, ואחוז במרכז.
/// הצבע משתנה לפי העומס (ירוק → כתום → אדום).
/// </summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(RingGauge),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(RingGauge),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>ערך באחוזים, 0–100.</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>תווית קטנה מתחת לאחוז (למשל "מעבד").</summary>
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    private static readonly Typeface s_typeface = new(new FontFamily("Segoe UI Variable Display, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface s_labelFace = new("Segoe UI");

    public RingGauge()
    {
        // ציור ידני: עובדים בקואורדינטות משמאל לימין כדי שהטקסט לא יתהפך בבועה שהיא RTL
        FlowDirection = FlowDirection.LeftToRight;
    }

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public static Color ColorFor(double v) => v switch
    {
        < 60 => Color.FromRgb(0x5E, 0xE6, 0xA8),
        < 85 => Color.FromRgb(0xFF, 0xC1, 0x5E),
        _ => Color.FromRgb(0xFF, 0x6B, 0x6B),
    };

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size < 20) return;
        var stroke = 7.0;
        var r = (size - stroke) / 2;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);

        // צבעי ערכת הנושא נקראים בכל ציור (הטבעת מצוירת מחדש בכל דגימה, כך שהחלפת ערכה מתעדכנת מיד)
        var textBrush = TryFindResource(ThemeKeys.Text) as Brush ?? Brushes.White;
        var subtleBrush = TryFindResource(ThemeKeys.SubtleText) as Brush ?? Brushes.Gray;
        var trackBrush = TryFindResource(ThemeKeys.Track) as Brush ?? new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
        dc.DrawEllipse(null, new Pen(trackBrush, stroke), c, r, r);

        var v = Math.Clamp(Value, 0, 100);
        if (v > 0.2)
        {
            var pen = new Pen(new SolidColorBrush(ColorFor(v)), stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            // הקשת מתחילה בשעה 12 ומתקדמת עם כיוון השעון
            var angle = Math.Min(v, 99.99) / 100 * 360;
            var start = PointOn(c, r, 0);
            var end = PointOn(c, r, angle);
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true, true);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var pct = new FormattedText($"{v:0}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            s_typeface, size * 0.22, textBrush, dpi);
        var label = new FormattedText(Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            s_labelFace, size * 0.12, subtleBrush, dpi);
        var total = pct.Height + label.Height;
        dc.DrawText(pct, new Point(c.X - pct.Width / 2, c.Y - total / 2));
        dc.DrawText(label, new Point(c.X - label.Width / 2, c.Y - total / 2 + pct.Height));
    }

    private static Point PointOn(Point c, double r, double angleDeg)
    {
        var rad = (angleDeg - 90) * Math.PI / 180;
        return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
    }
}

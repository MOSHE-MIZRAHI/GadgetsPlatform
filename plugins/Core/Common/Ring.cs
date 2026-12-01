using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Common;

/// <summary>
/// טבעת התקדמות כללית: קשת לפי Value (0–100), טקסט גדול במרכז וטקסט קטן מתחתיו.
/// צבעי ערכת הנושא נקראים בכל ציור, כך שהחלפת ערכה מתעדכנת בציור הבא.
/// </summary>
internal sealed class Ring : FrameworkElement
{
    private static readonly Typeface s_big = new(new FontFamily("Segoe UI Variable Display, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface s_small = new("Segoe UI");

    private double _value;
    private string _center = "";
    private string _sub = "";
    private Brush? _arc;

    public Ring() => FlowDirection = FlowDirection.LeftToRight;

    public double Value { get => _value; set { _value = value; InvalidateVisual(); } }
    public string CenterText { get => _center; set { _center = value; InvalidateVisual(); } }
    public string SubText { get => _sub; set { _sub = value; InvalidateVisual(); } }
    /// <summary>צבע הקשת. null = צבע ההדגשה של ערכת הנושא.</summary>
    public Brush? ArcBrush { get => _arc; set { _arc = value; InvalidateVisual(); } }
    public double Stroke { get; set; } = 6;
    /// <summary>גודל הטקסט המרכזי ביחס לקוטר.</summary>
    public double CenterScale { get; set; } = 0.24;

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size < 16) return;
        var r = (size - Stroke) / 2;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);

        var text = TryFindResource(ThemeKeys.Text) as Brush ?? Brushes.White;
        var subtle = TryFindResource(ThemeKeys.SubtleText) as Brush ?? Brushes.Gray;
        var track = TryFindResource(ThemeKeys.Track) as Brush ?? Brushes.DimGray;
        var arc = _arc ?? TryFindResource(ThemeKeys.Accent) as Brush ?? Brushes.DeepSkyBlue;

        // רקע שקוף לגמרי עדיין קולט לחיצות בתוך העיגול
        dc.DrawEllipse(Brushes.Transparent, new Pen(track, Stroke), c, r, r);

        var v = Math.Clamp(_value, 0, 100);
        if (v > 0.2)
        {
            var pen = new Pen(arc, Stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (v >= 99.99)
                dc.DrawEllipse(null, pen, c, r, r);
            else
            {
                var angle = v / 100 * 360;
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(PointOn(c, r, 0), false, false);
                    ctx.ArcTo(PointOn(c, r, angle), new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true, true);
                }
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
            }
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var big = new FormattedText(_center, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, s_big, Math.Max(8, size * CenterScale), text, dpi);
        var small = new FormattedText(_sub, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, s_small, Math.Max(7, size * 0.12), subtle, dpi);
        var total = big.Height + (_sub.Length > 0 ? small.Height : 0);
        dc.DrawText(big, new Point(c.X - big.Width / 2, c.Y - total / 2));
        if (_sub.Length > 0) dc.DrawText(small, new Point(c.X - small.Width / 2, c.Y - total / 2 + big.Height));
    }

    private static Point PointOn(Point c, double r, double angleDeg)
    {
        var rad = (angleDeg - 90) * Math.PI / 180;
        return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
    }
}

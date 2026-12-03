using System.Windows;
using System.Windows.Media;

namespace Gadgets.Plugins.Core.Common;

/// <summary>
/// גרף קווי קטן לבועות: כמה סדרות ערכים (למשל טמפרטורת מעבד וכרטיס מסך) על אותו ציר.
/// מצויר ישירות (OnRender), בלי פקדים, כדי להישאר קל מאוד.
/// </summary>
internal sealed class Sparkline : FrameworkElement
{
    private sealed class Series(Brush brush, int capacity) { public readonly Brush Brush = brush; public readonly Queue<double?> Values = new(capacity); }
    private readonly List<Series> _series = [];
    private readonly int _capacity;

    /// <summary>גבולות קבועים לציר (null = לפי הנתונים).</summary>
    public double? Min { get; set; }
    public double? Max { get; set; }

    public Sparkline(int capacity = 60) { _capacity = capacity; SnapsToDevicePixels = true; }

    public int AddSeries(Brush brush) { _series.Add(new Series(brush, _capacity)); return _series.Count - 1; }

    public void Push(int series, double? value)
    {
        var q = _series[series].Values;
        if (q.Count >= _capacity) q.Dequeue();
        q.Enqueue(value);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth; var h = ActualHeight;
        if (w < 4 || h < 4) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var all = _series.SelectMany(s => s.Values).OfType<double>().ToList();
        if (all.Count == 0) return;
        var min = Min ?? all.Min(); var max = Max ?? all.Max();
        if (max - min < 1) { max += 0.5; min -= 0.5; }
        var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1);
        dc.DrawLine(grid, new Point(0, h - 0.5), new Point(w, h - 0.5));
        foreach (var s in _series)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                var i = 0; var started = false;
                var step = w / Math.Max(1, _capacity - 1);
                var offset = _capacity - s.Values.Count;
                foreach (var v in s.Values)
                {
                    if (v is double d)
                    {
                        var p = new Point((offset + i) * step, h - 2 - (d - min) / (max - min) * (h - 4));
                        if (!started) { ctx.BeginFigure(p, false, false); started = true; } else ctx.LineTo(p, true, true);
                    }
                    else started = false;
                    i++;
                }
            }
            geo.Freeze();
            dc.DrawGeometry(null, new Pen(s.Brush, 1.6) { LineJoin = PenLineJoin.Round }, geo);
        }
    }
}

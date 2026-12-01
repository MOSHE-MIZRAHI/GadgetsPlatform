using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Gadgets.Plugins.Core.Media;

/// <summary>
/// טקסט שגולל לאט הלוך וחזור כשהוא ארוך מהרוחב הזמין (שם שיר ארוך).
/// כשהטקסט נכנס, הוא מיושר לימין ולא זז.
/// </summary>
internal sealed class Marquee : Border
{
    private readonly Canvas _canvas = new();
    private readonly TextBlock _text;

    public Marquee(TextBlock text)
    {
        _text = text;
        ClipToBounds = true;
        FlowDirection = FlowDirection.LeftToRight; // גלילה בקואורדינטות פשוטות
        _text.TextTrimming = TextTrimming.None;
        _canvas.Children.Add(_text);
        Child = _canvas;
        Height = text.FontSize * 1.45;
        SizeChanged += (_, _) => Restart();
    }

    public string Text
    {
        get => _text.Text;
        set
        {
            if (_text.Text == value) return;
            _text.Text = value;
            Restart();
        }
    }

    private void Restart()
    {
        _text.BeginAnimation(Canvas.LeftProperty, null);
        _text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var textWidth = _text.DesiredSize.Width;
        var available = ActualWidth;
        if (available <= 0) return;

        if (textWidth <= available)
        {
            Canvas.SetLeft(_text, available - textWidth); // יישור לימין
            return;
        }

        var overflow = textWidth - available;
        Canvas.SetLeft(_text, 0);
        var seconds = Math.Max(3, overflow / 25);
        var anim = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2 + seconds))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(4 + seconds))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(4 + 2 * seconds))));
        _text.BeginAnimation(Canvas.LeftProperty, anim);
    }
}

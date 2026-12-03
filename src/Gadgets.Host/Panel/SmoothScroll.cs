using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Gadgets.Host.Panel;

/// <summary>
/// גלילה חלקה בגלגלת: במקום קפיצה של 3 שורות בבת אחת, כל "קליק" של הגלגלת מוסיף יעד קטן (כ-70 פיקסלים)
/// והתוכן מחליק אליו בהאטה רכה. גלילה מהירה מצטברת בעדינות בלי "לרוץ".
/// משטחי מגע ולוחות מגע עם גלילה עדינה (Delta קטן) מקבלים צעד יחסי, ולכן נשארים מדויקים.
/// </summary>
internal static class SmoothScroll
{
    private const double PixelsPerNotch = 70;   // כמה פיקסלים לכל קליק גלגלת (120 יחידות)
    private const double Ease = 0.18;           // איזה חלק מהמרחק ליעד עוברים בכל פריים

    public static void Attach(ScrollViewer sv)
    {
        double target = 0;
        var animating = false;

        void OnFrame(object? s, EventArgs e)
        {
            var diff = target - sv.VerticalOffset;
            if (Math.Abs(diff) < 0.5)
            {
                sv.ScrollToVerticalOffset(target);
                CompositionTarget.Rendering -= OnFrame;
                animating = false;
                return;
            }
            sv.ScrollToVerticalOffset(sv.VerticalOffset + diff * Ease);
        }

        sv.PreviewMouseWheel += (_, e) =>
        {
            // גלגלת מעל תיבה פנימית שיכולה לגלול (למשל רשימה נפתחת) נשארת שלה
            if (e.OriginalSource is DependencyObject d && InnerScrollable(d, sv)) return;
            e.Handled = true;
            if (!animating) target = sv.VerticalOffset;
            target -= e.Delta / 120.0 * PixelsPerNotch;
            target = Math.Clamp(target, 0, sv.ScrollableHeight);
            if (!animating)
            {
                animating = true;
                CompositionTarget.Rendering += OnFrame;
            }
        };
        // גלילה בגרירת הפס או במקלדת מעדכנת את נקודת ההתחלה
        sv.ScrollChanged += (_, e) => { if (!animating) target = sv.VerticalOffset; };
    }

    private static bool InnerScrollable(DependencyObject d, ScrollViewer outer)
    {
        for (var cur = d; cur != null && cur != outer; cur = cur is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur))
            if (cur is ScrollViewer inner && inner.ScrollableHeight > 0) return true;
        return false;
    }
}

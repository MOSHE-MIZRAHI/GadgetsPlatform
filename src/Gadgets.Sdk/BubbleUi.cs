using System.Windows;

namespace Gadgets.Sdk;

/// <summary>
/// מאפיינים מצורפים (attached properties) שגאדג'ט יכול לשים על אלמנטים בתצוגה שלו.
/// </summary>
public static class BubbleUi
{
    /// <summary>
    /// כש-true, לחיצה או מגע על האלמנט לא יתחילו גרירה של הבועה.
    /// כפתורים, תיבות טקסט ומחוונים כבר מוגנים אוטומטית; צריך את זה רק לאלמנטים מותאמים אישית.
    /// דוגמה ב-XAML: sdk:BubbleUi.NoDrag="True"
    /// </summary>
    public static readonly DependencyProperty NoDragProperty =
        DependencyProperty.RegisterAttached("NoDrag", typeof(bool), typeof(BubbleUi),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetNoDrag(DependencyObject o) => (bool)o.GetValue(NoDragProperty);
    public static void SetNoDrag(DependencyObject o, bool value) => o.SetValue(NoDragProperty, value);

    /// <summary>
    /// אלמנט עם RevealOnActive=true מוצג רק כשהבועה ערה (ריחוף/מגע), עם מעבר עדין.
    /// נוח לכפתורי שליטה שלא צריכים להיראות במנוחה.
    /// </summary>
    public static readonly DependencyProperty RevealOnActiveProperty =
        DependencyProperty.RegisterAttached("RevealOnActive", typeof(bool), typeof(BubbleUi),
            new PropertyMetadata(false));

    public static bool GetRevealOnActive(DependencyObject o) => (bool)o.GetValue(RevealOnActiveProperty);
    public static void SetRevealOnActive(DependencyObject o, bool value) => o.SetValue(RevealOnActiveProperty, value);
}

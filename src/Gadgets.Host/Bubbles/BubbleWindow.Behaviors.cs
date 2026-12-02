using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Gadgets.Host.Localization;
using Gadgets.Host.Settings;
using static Gadgets.Host.Interop.NativeMethods;

namespace Gadgets.Host.Bubbles;

/// <summary>
/// התנהגויות נוספות של בועה: עגינה לקצה המסך עם הסתרה אוטומטית, חוקי הקשר (מתי להציג, סוללה חלשה),
/// ומעבר בין תצוגות בבועה משולבת בהחלקה או בגלגלת.
/// </summary>
public partial class BubbleWindow
{
    private const double DockStrip = 12;          // רוחב הלשונית שנשארת גלויה בקצה המסך (יחידות WPF)
    private const int WM_MOUSEHWHEEL = 0x020E;
    private DispatcherTimer? _dockAnim;

    private bool IsDocked => State.Dock is "left" or "right";

    /// <summary>שומר את המיקום הנוכחי (לפני שמירת פרופיל).</summary>
    internal void FlushState() => SavePosition();

    // =====================================================================
    // עגינה לקצה המסך
    // =====================================================================

    /// <summary>
    /// יעדי העגינה בפיקסלים: עוגנים לקצה החיצוני של כל שולחן העבודה (המסך השמאלי ביותר או הימני ביותר
    /// בגובה הבועה), כדי שהחלק המוסתר לא יופיע על מסך שכן.
    /// </summary>
    private (int shownX, int hiddenX, int y) DockTargets()
    {
        GetWindowRect(Hwnd, out var r);
        var cy = (r.Top + r.Bottom) / 2;
        var screens = System.Windows.Forms.Screen.AllScreens;
        var inRow = screens.Where(s => cy >= s.Bounds.Top && cy < s.Bounds.Bottom).ToList();
        if (inRow.Count == 0) inRow = [System.Windows.Forms.Screen.FromHandle(Hwnd)];
        var sc = State.Dock == "left" ? inRow.OrderBy(s => s.Bounds.Left).First() : inRow.OrderByDescending(s => s.Bounds.Right).First();
        var wa = sc.WorkingArea;
        var strip = (int)Math.Round(DockStrip * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
        var y = Math.Clamp(r.Top, wa.Top, Math.Max(wa.Top, wa.Bottom - r.Height));
        return State.Dock == "left"
            ? (wa.Left, wa.Left - r.Width + strip, y)
            : (wa.Right - r.Width, wa.Right - strip, y);
    }

    /// <summary>מציב בועה עגונה במצב פתוח או מוסתר, עם החלקה קצרה.</summary>
    private void PlaceDock(bool shown, bool animate)
    {
        if (!IsDocked || Hwnd == IntPtr.Zero) return;
        _dockAnim?.Stop();
        var (sx, hx, y) = DockTargets();
        var target = shown ? sx : hx;
        GetWindowRect(Hwnd, out var r);
        if (!animate || r.Left == target) { MoveToPx(target, y); return; }

        int from = r.Left, step = 0;
        const int steps = 10;
        _dockAnim = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        _dockAnim.Tick += (_, _) =>
        {
            step++;
            var t = 1 - Math.Pow(1 - step / (double)steps, 3); // האטה בסוף
            MoveToPx(from + (int)Math.Round((target - from) * t), y);
            if (step >= steps) _dockAnim?.Stop();
        };
        _dockAnim.Start();
    }

    private void SetDock(string? side)
    {
        State.Dock = side;
        _mgr.Store.RequestSave();
        if (IsDocked) PlaceDock(shown: true, animate: true);
        else Dispatcher.BeginInvoke(KeepOnScreen, DispatcherPriority.Background);
    }

    // =====================================================================
    // לוח ההגדרות: עגינה וחוקי הקשר
    // =====================================================================

    private void BuildBehaviorOptions()
    {
        BehaviorPanel.Children.Clear();
        AddChoiceRow("Bubble_Dock", "dock_",
            [(null, "Bubble_Dock_None"), ("left", "Bubble_Dock_Left"), ("right", "Bubble_Dock_Right")],
            State.Dock, SetDock);
        AddChoiceRow("Bubble_ShowRule", "rule_",
            [(null, "Bubble_Rule_Always"), ("fullscreen", "Bubble_Rule_Fullscreen"), ("media", "Bubble_Rule_Media")],
            State.ShowRule, v => { State.ShowRule = v; _mgr.OnRulesChanged(); });

        var battery = new CheckBox
        {
            Style = (Style)FindResource("BubbleToggle"),
            Content = Loc.Get("Bubble_TopOnLowBattery"),
            IsChecked = State.TopOnLowBattery,
            Margin = new Thickness(0, 0, 0, 10),
        };
        battery.Checked += (_, _) => { if (_uiInit) return; State.TopOnLowBattery = true; _mgr.OnRulesChanged(); };
        battery.Unchecked += (_, _) => { if (_uiInit) return; State.TopOnLowBattery = false; _mgr.OnRulesChanged(); };
        BehaviorPanel.Children.Add(battery);
    }

    private void AddChoiceRow(string titleKey, string group, (string? value, string key)[] options, string? current, Action<string?> onChange)
    {
        BehaviorPanel.Children.Add(new TextBlock { Text = Loc.Get(titleKey), FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
        // תוויות ארוכות ("רק כשמתנגנת מדיה") לא נכנסות בשלוש עמודות צרות, אז הן מוצגות אחת מתחת לשנייה ברוחב מלא
        var longLabels = options.Any(o => Loc.Get(o.key).Length > 6);
        var grid = new UniformGrid { Columns = longLabels ? 1 : options.Length, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (value, key) in options)
        {
            var rb = new RadioButton
            {
                Content = new TextBlock { Text = Loc.Get(key), TextWrapping = TextWrapping.NoWrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center },
                GroupName = group + State.InstanceId,
                IsChecked = value == current,
                Margin = new Thickness(0, 0, 0, 4),
            };
            if (TryFindResource("BubblePill") is Style st) rb.Style = st;
            var v = value;
            rb.Checked += (_, _) => { if (!_uiInit) onChange(v); };
            grid.Children.Add(rb);
        }
        BehaviorPanel.Children.Add(grid);
    }

    // =====================================================================
    // מעבר בין תצוגות בבועה משולבת (החלקה / גלגלת אופקית)
    // =====================================================================

    /// <summary>מעבר לתצוגה הבאה או הקודמת: בלשוניות, הלשונית הבאה; ב"ראשי וקטנים", הגאדג'ט הבא עובר לראשי.</summary>
    internal void CycleView(int dir)
    {
        if (!IsGroup || _slots!.Count < 2 || _settingsOpen) return;
        if (GroupLayout == GroupLayouts.Tabs)
        {
            var next = ((State.ActiveIndex + dir) % _slots.Count + _slots.Count) % _slots.Count;
            if (_tabButtons.Count == _slots.Count) _tabButtons[next].IsChecked = true; // מפעיל את SelectTab
            else SelectTab(next);
        }
        else if (GroupLayout == GroupLayouts.Main)
        {
            PromoteToMain(dir > 0 ? 1 : _slots.Count - 1);
        }
    }

    /// <summary>גלגלת אופקית (משטח מגע או עכבר עם גלגלת צד) מעל בועה משולבת.</summary>
    private bool HandleHorizontalWheel(int msg, IntPtr wParam)
    {
        if (msg != WM_MOUSEHWHEEL || !IsGroup) return false;
        var delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
        if (Math.Abs(delta) < 30) return false;
        CycleView(delta > 0 ? 1 : -1);
        return true;
    }

    /// <summary>מחבר החלקה במגע וגלגלת לשורת הלשוניות.</summary>
    private void AttachSwipe(FrameworkElement strip)
    {
        double? startX = null;
        strip.PreviewTouchDown += (_, e) => startX = e.GetTouchPoint(strip).Position.X;
        strip.PreviewTouchUp += (_, e) =>
        {
            if (startX is not double sx) return;
            startX = null;
            var dx = e.GetTouchPoint(strip).Position.X - sx;
            if (Math.Abs(dx) < 40) return;
            // בעברית (RTL) החלקה שמאלה מתקדמת ללשונית הבאה
            CycleView(dx < 0 ? 1 : -1);
            e.Handled = true;
        };
        strip.PreviewMouseWheel += (_, e) => { CycleView(e.Delta < 0 ? 1 : -1); e.Handled = true; };
    }
}

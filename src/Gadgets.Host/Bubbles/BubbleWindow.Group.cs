using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Gadgets.Host.Localization;
using Gadgets.Host.Plugins;
using Gadgets.Host.Settings;

namespace Gadgets.Host.Bubbles;

/// <summary>
/// בועה משולבת: 2 עד 12 גאדג'טים בבועה אחת, בחמש צורות תצוגה:
/// זה לצד זה (row), אחד מעל השני (column), רשת (grid), לשוניות (tabs), וראשי עם קטנים (main).
/// כל גאדג'ט רץ בתא משלו (GadgetSlot) עם הגדרות ובידוד קריסות משלו.
/// </summary>
public partial class BubbleWindow
{
    private const double SlotMargin = 8;      // שולי הבועה שכלולים בגודל הבסיס של כל גאדג'ט
    private const double SepSize = 9;          // קו מפריד + מרווח
    private const double TabStripHeight = 34;  // שורת הלשוניות
    private const double SmallScale = 0.5;     // הקטנת הגאדג'טים המשניים בצורת "ראשי וקטנים"

    private List<GadgetSlot>? _slots;

    internal bool IsGroup => State.IsGroup;
    private string GroupLayout => GroupLayouts.All.Contains(State.GroupLayout) ? State.GroupLayout! : GroupLayouts.Row;

    /// <summary>האם יש בבועה גאדג'ט HTML (שצריך האצת חומרה).</summary>
    private bool UsesWeb => IsGroup ? _slots!.Any(s => s.Plugin?.IsWeb == true) : Plugin?.IsWeb == true;

    /// <summary>האם הבועה מכילה גאדג'ט מסוים (כבועה רגילה או כחלק מבועה משולבת).</summary>
    internal bool ContainsGadget(string gadgetId) =>
        IsGroup ? State.Members!.Any(m => m.GadgetId.Equals(gadgetId, StringComparison.OrdinalIgnoreCase))
                : State.GadgetId.Equals(gadgetId, StringComparison.OrdinalIgnoreCase);

    /// <summary>האם אחד מהתוספים שייך לבועה הזו (לניתוב קריסות).</summary>
    internal bool HostsAny(List<PluginInfo> plugins) =>
        IsGroup ? _slots!.Any(s => s.Plugin != null && plugins.Contains(s.Plugin))
                : Plugin != null && plugins.Contains(Plugin);

    /// <summary>שם להצגה: בבועה משולבת, שמות הגאדג'טים שבה.</summary>
    internal string DisplayName => IsGroup ? string.Join(" + ", _slots!.Select(s => s.Name)) : Plugin?.Manifest.Name ?? State.GadgetId;

    private void InitGroup()
    {
        _slots = State.Members!.Select(m => new GadgetSlot(_mgr, m, () => IsBubbleActive, _ => OnSlotSizeChanged())).ToList();
        (_baseWidth, _baseHeight) = GroupBaseSize();
        Title = Loc.Get("Group_Title");
    }

    /// <summary>גודל הבסיס של הבועה המשולבת, מחושב מגודלי הגאדג'טים שבה ומצורת התצוגה.</summary>
    private (double w, double h) GroupBaseSize()
    {
        var s = _slots!;
        double W(GadgetSlot x) => Math.Max(40, x.BaseWidth - 2 * SlotMargin);
        double H(GadgetSlot x) => Math.Max(40, x.BaseHeight - 2 * SlotMargin);
        var seps = (s.Count - 1) * SepSize;
        var m = 2 * SlotMargin;
        return GroupLayout switch
        {
            GroupLayouts.Column => (s.Max(W) + m, s.Sum(H) + seps + m),
            GroupLayouts.Grid => (GridCols(s.Count) * s.Max(W) + (GridCols(s.Count) - 1) * SepSize + m,
                                  GridRows(s.Count) * s.Max(H) + (GridRows(s.Count) - 1) * SepSize + m),
            GroupLayouts.Tabs => (Math.Max(s.Max(W), Math.Min(s.Count, 6) * 100 + GearRoom) + m, s.Max(H) + TabStripHeight + m),
            GroupLayouts.Main => (W(s[0]) + SepSize + s.Skip(1).Max(W) * SmallScale + m,
                                  Math.Max(H(s[0]), s.Skip(1).Sum(H) * SmallScale + (s.Count - 2) * SepSize) + m),
            _ => (s.Sum(W) + seps + m, s.Max(H) + m),
        };
    }

    private void OnSlotSizeChanged()
    {
        (_baseWidth, _baseHeight) = GroupBaseSize();
        RebuildGroupView();
        if (_settingsOpen) return; // יוחל בסגירת הלוח
        ApplySize();
        Dispatcher.BeginInvoke(KeepOnScreen, DispatcherPriority.Background);
    }

    private void LoadGroup()
    {
        foreach (var slot in _slots!) slot.Load();
        RebuildGroupView();
        ErrorPanel.Visibility = Visibility.Collapsed;
        Dispatcher.BeginInvoke(() => SetRevealed(IsBubbleActive, animate: false), DispatcherPriority.Loaded);
    }

    /// <summary>בונה את המבנה החיצוני לפי צורת התצוגה. מופעי הגאדג'טים עצמם לא נוצרים מחדש.</summary>
    private void RebuildGroupView()
    {
        if (_slots is null) return;
        foreach (var slot in _slots)
        {
            Detach(slot.Root);
            slot.Root.Margin = default;
            slot.Root.ClearValue(Grid.RowProperty);
            slot.Root.ClearValue(Grid.ColumnProperty);
        }
        _relayoutTabs = null;
        GadgetHost.Content = GroupLayout switch
        {
            GroupLayouts.Column => BuildStack(vertical: true),
            GroupLayouts.Grid => BuildGrid(),
            GroupLayouts.Tabs => BuildTabs(),
            GroupLayouts.Main => BuildMain(),
            _ => BuildStack(vertical: false),
        };
        Dispatcher.BeginInvoke(() => SetRevealed(IsBubbleActive, animate: false), DispatcherPriority.Loaded);
    }

    private static void Detach(FrameworkElement el)
    {
        switch (el.Parent)
        {
            case System.Windows.Controls.Panel p: p.Children.Remove(el); break;
            case Decorator d: d.Child = null; break;
            case ContentControl c: c.Content = null; break;
        }
    }

    private Border Separator(bool vertical)
    {
        var b = new Border
        {
            Width = vertical ? double.NaN : 1,
            Height = vertical ? 1 : double.NaN,
            Margin = vertical ? new Thickness(10, 4, 10, 4) : new Thickness(4, 10, 4, 10),
            IsHitTestVisible = false,
        };
        b.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
        return b;
    }

    /// <summary>זה לצד זה / אחד מעל השני: כל תא מקבל חלק יחסי לגודל הטבעי שלו.</summary>
    private Grid BuildStack(bool vertical)
    {
        var g = new Grid();
        for (var i = 0; i < _slots!.Count; i++)
        {
            if (i > 0)
            {
                AddTrack(g, vertical, new GridLength(SepSize));
                Place(g, Separator(vertical), vertical, i * 2 - 1);
            }
            var s = _slots[i];
            var weight = vertical ? Math.Max(40, s.BaseHeight - 2 * SlotMargin) : Math.Max(40, s.BaseWidth - 2 * SlotMargin);
            AddTrack(g, vertical, new GridLength(weight, GridUnitType.Star));
            Place(g, s.Root, vertical, i * 2);
        }
        return g;
    }

    private static void AddTrack(Grid g, bool vertical, GridLength len)
    {
        if (vertical) g.RowDefinitions.Add(new RowDefinition { Height = len });
        else g.ColumnDefinitions.Add(new ColumnDefinition { Width = len });
    }

    private static void Place(Grid g, UIElement el, bool vertical, int index)
    {
        if (vertical) Grid.SetRow(el, index); else Grid.SetColumn(el, index);
        g.Children.Add(el);
    }

    /// <summary>לשוניות: שורת כפתורים למעלה, ומתחת גאדג'ט אחד גלוי בכל רגע.</summary>
    private static int GridCols(int n) => (int)Math.Ceiling(Math.Sqrt(n));
    private static int GridRows(int n) => (int)Math.Ceiling(n / (double)GridCols(n));

    /// <summary>רשת: תאים שווים בשורות ועמודות (2 על 2, 3 על 3 וכו'), לבועות עם הרבה גאדג'טים.</summary>
    private Grid BuildGrid()
    {
        var g = new Grid();
        int cols = GridCols(_slots!.Count), rows = GridRows(_slots.Count);
        for (var c = 0; c < cols; c++) g.ColumnDefinitions.Add(new ColumnDefinition());
        for (var r = 0; r < rows; r++) g.RowDefinitions.Add(new RowDefinition());
        for (var i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            s.Root.Visibility = Visibility.Visible;
            s.Root.Margin = new Thickness(SepSize / 2);
            Grid.SetColumn(s.Root, i % cols);
            Grid.SetRow(s.Root, i / cols);
            g.Children.Add(s.Root);
        }
        return g;
    }

    private const double GearRoom = 30;        // מקום לגלגל השיניים בצד ימין של שורת הלשוניות
    private Action? _relayoutTabs;
    private readonly List<RadioButton> _tabButtons = [];

    /// <summary>
    /// לשוניות: כשיש מקום, כל לשונית מציגה סמל ושם מלא. כשאין מקום, הלשונית הפעילה מציגה שם מלא
    /// והאחרות רק סמל (השם מופיע בריחוף), כדי ששום שם לא ייחתך באמצע.
    /// </summary>
    private DockPanel BuildTabs()
    {
        var dock = new DockPanel();
        // ב-RTL, השוליים "השמאליים" הם הצד הימני במסך, שם יושב גלגל השיניים
        var strip = new Grid { Height = TabStripHeight - 6, Margin = new Thickness(GearRoom, 0, 0, 6) };
        DockPanel.SetDock(strip, Dock.Top);
        dock.Children.Add(strip);
        var body = new Grid();
        dock.Children.Add(body);

        AttachSwipe(strip);
        _tabButtons.Clear();
        var active = Math.Clamp(State.ActiveIndex, 0, _slots!.Count - 1);
        var labels = new List<TextBlock>();
        var fullWidths = new List<double>();
        var iconWidths = new List<double>();
        for (var i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            strip.ColumnDefinitions.Add(new ColumnDefinition());
            var label = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center };
            var tab = new RadioButton
            {
                Content = label,
                GroupName = "tabs_" + State.InstanceId,
                IsChecked = i == active,
                ToolTip = s.Name,
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            if (TryFindResource("BubblePill") is Style st) tab.Style = st;
            var index = i;
            tab.Checked += (_, _) => SelectTab(index);
            Grid.SetColumn(tab, i);
            strip.Children.Add(tab);
            _tabButtons.Add(tab);
            labels.Add(label);
            // רוחב טבעי של הטקסט + ריפוד הלשונית (6+6) + שוליים (2+2) + מרווח קטן
            fullWidths.Add(TextWidth($"{s.Icon} {s.Name}") + 22);
            iconWidths.Add(TextWidth(s.Icon) + 22);
            s.Root.Visibility = i == active ? Visibility.Visible : Visibility.Collapsed;
            body.Children.Add(s.Root);
        }

        _relayoutTabs = () =>
        {
            var current = Math.Clamp(State.ActiveIndex, 0, _slots.Count - 1);
            var full = strip.ActualWidth <= 0 || fullWidths.Sum() <= strip.ActualWidth;
            for (var i = 0; i < _slots.Count; i++)
            {
                var wide = full || i == current;
                labels[i].Text = wide ? $"{_slots[i].Icon} {_slots[i].Name}" : _slots[i].Icon;
                strip.ColumnDefinitions[i].Width = full
                    ? new GridLength(fullWidths[i], GridUnitType.Star)
                    : wide ? new GridLength(1, GridUnitType.Star) : new GridLength(iconWidths[i]);
            }
        };
        strip.SizeChanged += (_, _) => _relayoutTabs?.Invoke();
        _relayoutTabs();
        return dock;
    }

    private double TextWidth(string text)
    {
        var tb = new TextBlock { Text = text, FontSize = 11.5, FontFamily = FontFamily };
        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return tb.DesiredSize.Width;
    }

    private void SelectTab(int index)
    {
        State.ActiveIndex = index;
        _mgr.Store.RequestSave();
        for (var i = 0; i < _slots!.Count; i++)
            _slots[i].Root.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        _relayoutTabs?.Invoke();
    }

    /// <summary>ראשי וקטנים: הראשון גדול, האחרים מוקטנים בעמודה לצידו. לחיצה על קטן מעבירה אותו לראשי.</summary>
    private Grid BuildMain()
    {
        var g = new Grid();
        var main = _slots![0];
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(40, main.BaseWidth - 2 * SlotMargin), GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SepSize) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        main.Root.Visibility = Visibility.Visible;
        Grid.SetColumn(main.Root, 0);
        g.Children.Add(main.Root);
        var sep = Separator(vertical: false);
        Grid.SetColumn(sep, 1);
        g.Children.Add(sep);

        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(side, 2);
        g.Children.Add(side);
        for (var i = 1; i < _slots.Count; i++)
        {
            var s = _slots[i];
            if (i > 1) side.Children.Add(Separator(vertical: true));
            s.Root.Visibility = Visibility.Visible;
            var cell = new Grid
            {
                Width = Math.Max(40, s.BaseWidth - 2 * SlotMargin),
                Height = Math.Max(40, s.BaseHeight - 2 * SlotMargin),
                LayoutTransform = new ScaleTransform(SmallScale, SmallScale),
            };
            cell.Children.Add(s.Root);
            // שכבה שקופה מעל הגאדג'ט הקטן: לחיצה מעבירה אותו לתצוגה הראשית
            var swap = new Button { Template = TransparentButtonTemplate(), Background = Brushes.Transparent, ToolTip = Loc.Get("Group_SwapHint"), Cursor = System.Windows.Input.Cursors.Hand };
            var index = i;
            swap.Click += (_, _) => PromoteToMain(index);
            cell.Children.Add(swap);
            side.Children.Add(cell);
        }
        return g;
    }

    private static ControlTemplate? s_transparentButton;
    private static ControlTemplate TransparentButtonTemplate()
    {
        if (s_transparentButton != null) return s_transparentButton;
        var t = new ControlTemplate(typeof(Button));
        var f = new FrameworkElementFactory(typeof(Border));
        f.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        t.VisualTree = f;
        t.Seal();
        return s_transparentButton = t;
    }

    private void PromoteToMain(int index)
    {
        var members = State.Members!;
        (members[0], members[index]) = (members[index], members[0]);
        (_slots![0], _slots[index]) = (_slots[index], _slots[0]);
        _mgr.Store.RequestSave();
        OnSlotSizeChanged();
    }

    /// <summary>שינוי צורת התצוגה (מלוח ההגדרות של הבועה).</summary>
    internal void SetGroupLayout(string layout)
    {
        if (!GroupLayouts.All.Contains(layout) || layout == State.GroupLayout) return;
        State.GroupLayout = layout;
        _mgr.Store.RequestSave();
        OnSlotSizeChanged();
    }

    /// <summary>בלוח ההגדרות: בחירת צורת תצוגה, ואחריה המתגים של כל גאדג'ט שבבועה.</summary>
    private void BuildGroupOptions()
    {
        GadgetOptionsPanel.Children.Add(new TextBlock { Text = Loc.Get("Group_Layout"), FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var layout in GroupLayouts.All)
        {
            var rb = new RadioButton
            {
                Content = Loc.Get("Group_Layout_" + layout),
                GroupName = "layout_" + State.InstanceId,
                IsChecked = layout == GroupLayout,
                Margin = new Thickness(0, 0, 0, 4),
            };
            if (TryFindResource("BubblePill") is Style st) rb.Style = st;
            var l = layout;
            rb.Checked += (_, _) => { if (!_uiInit) SetGroupLayout(l); };
            grid.Children.Add(rb);
        }
        GadgetOptionsPanel.Children.Add(grid);

        foreach (var slot in _slots!)
        {
            if (slot.Gadget is null || slot.Settings is null || slot.Plugin is null) continue;
            var options = slot.Plugin.Manifest.Options
                .Where(o => !string.IsNullOrWhiteSpace(o.Key))
                .Select(o => new Gadgets.Sdk.GadgetToggleOption(o.Key, o.Label, o.Default))
                .ToList();
            if (slot.Gadget is Gadgets.Sdk.IHasGadgetOptions withOptions)
            {
                try { options.AddRange(withOptions.Options.Where(o => options.All(x => x.Key != o.Key))); }
                catch (Exception ex) { slot.HandleCrash(ex); continue; }
            }
            if (options.Count == 0) continue;

            GadgetOptionsPanel.Children.Add(new TextBlock
            {
                Text = $"{slot.Icon} {slot.Name}", FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 6),
            });
            foreach (var opt in options)
            {
                var box = new CheckBox
                {
                    Style = (Style)FindResource("BubbleToggle"),
                    Content = opt.Label,
                    IsChecked = slot.Settings.Get(opt.Key, opt.DefaultValue),
                    Margin = new Thickness(0, 0, 0, 10),
                };
                var key = opt.Key;
                var sl = slot;
                box.Checked += (_, _) => { sl.Settings?.Set(key, true); sl.SafeCall(g => (g as Gadgets.Sdk.IHasGadgetOptions)?.OnOptionChanged(key, true)); };
                box.Unchecked += (_, _) => { sl.Settings?.Set(key, false); sl.SafeCall(g => (g as Gadgets.Sdk.IHasGadgetOptions)?.OnOptionChanged(key, false)); };
                GadgetOptionsPanel.Children.Add(box);
            }
        }
    }

    /// <summary>קריסה בתוך בועה משולבת פוגעת רק בתאים של התוסף שקרס.</summary>
    internal void HandleCrash(Exception ex, List<PluginInfo> plugins)
    {
        if (!IsGroup) { HandleCrash(ex); return; }
        foreach (var slot in _slots!.Where(s => s.Plugin != null && plugins.Contains(s.Plugin)))
            slot.HandleCrash(ex);
    }
}

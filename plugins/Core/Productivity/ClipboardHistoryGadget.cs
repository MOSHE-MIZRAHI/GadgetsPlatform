using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Productivity;

/// <summary>
/// היסטוריית לוח: עד 100 הטקסטים האחרונים שהועתקו, עם חיפוש. לחיצה על פריט מעתיקה אותו שוב.
/// פריט "מוצמד" (📌) נשמר תמיד ולא נמחק בניקוי, ותשעת המוצמדים הראשונים מקבלים קיצור מקלדת
/// גלובלי Ctrl+Alt+1 עד Ctrl+Alt+9 שמדביק אותם ישירות בכל תוכנה.
/// תוכן שמנהלי סיסמאות מסמנים כרגיש לא נקלט.
/// </summary>
public sealed class ClipboardHistoryGadget : GadgetBase, IHasGadgetOptions
{
    private const int MaxRecent = 100;
    private const int MaxPinned = 50;
    private const int MaxLength = 20000;
    private const int HotkeyBase = 0x5100;
    private const string PersistKey = "persist";
    private const string HotkeysKey = "hotkeys";
    private const string PasteKey = "pasteDirect";
    private const string RecentKey = "items";
    private const string PinnedKey = "pinned";

    // שמירה כרשימות מחרוזות (ולא כמחלקה) כדי שהקובץ יישאר קריא גם בין גרסאות
    private readonly List<string> _recent = [];
    private readonly List<string> _pinned = [];
    private StackPanel _list = null!;
    private TextBox _search = null!;
    private TextBlock _count = null!;
    private IDisposable? _watch;
    private GlobalHotkeys? _hotkeys;

    public IReadOnlyList<GadgetToggleOption> Options { get; } =
    [
        new(PersistKey, "שמירת ההיסטוריה גם אחרי הפעלה מחדש", true),
        new(HotkeysKey, "Ctrl+Alt+1…9 מדביקים את הפריטים המוצמדים", true),
        new(PasteKey, "הקיצור מדביק מיד (כבוי: רק מעתיק ללוח)", true),
    ];

    public void OnOptionChanged(string key, bool value)
    {
        if (key == PersistKey) Save();
        if (key == HotkeysKey) RegisterHotkeys();
        Render();
    }

    private bool Persist => Context.Settings.Get(PersistKey, true);

    public override FrameworkElement CreateView()
    {
        _pinned.AddRange(Context.Settings.Get(PinnedKey, new List<string>()).Take(MaxPinned));
        if (Persist) _recent.AddRange(Context.Settings.Get(RecentKey, new List<string>()).Where(t => !_pinned.Contains(t)).Take(MaxRecent));

        var root = new DockPanel { Margin = new Thickness(2) };

        var head = new DockPanel { Margin = new Thickness(2, 0, 2, 4) };
        var clear = Ui.Reveal(Ui.Chip("ניקוי"));
        clear.ToolTip = "מוחק את כל הפריטים שאינם מוצמדים";
        clear.Click += (_, _) => { _recent.Clear(); Save(); Render(); };
        DockPanel.SetDock(clear, Dock.Right);
        head.Children.Add(clear);
        _count = Ui.Label("📋 היסטוריית לוח", 12, Ui.Subtle);
        head.Children.Add(_count);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        _search = Ui.Input();
        _search.Margin = new Thickness(0, 0, 0, 6);
        _search.ToolTip = "חיפוש בהיסטוריה";
        _search.TextChanged += (_, _) => Render();
        var searchBox = Ui.Clearable(_search);
        searchBox.Margin = _search.Margin;
        _search.Margin = default;
        DockPanel.SetDock(searchBox, Dock.Top);
        root.Children.Add(searchBox);

        _list = new StackPanel();
        root.Children.Add(Ui.NoDrag(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly }));

        if (!Context.HasPermission(GadgetPermissions.Clipboard))
        {
            _list.Children.Add(Ui.Label("אין הרשאת גישה ללוח", 12, Ui.Danger));
            return root;
        }

        _watch = ClipboardWatcher.Subscribe(OnCopied);
        if (_recent.Count == 0 && ClipboardWatcher.LastText is { } current && !_pinned.Contains(current)) Add(current);
        RegisterHotkeys();
        Render();
        return root;
    }

    private void OnCopied(string text) { Add(text); Render(); }

    private void Add(string text)
    {
        if (text.Length > MaxLength) text = text[..MaxLength];
        if (_pinned.Contains(text)) return; // כבר שמור כמוצמד
        _recent.Remove(text);
        _recent.Insert(0, text);
        if (_recent.Count > MaxRecent) _recent.RemoveRange(MaxRecent, _recent.Count - MaxRecent);
        Save();
    }

    private void Save()
    {
        Context.Settings.Set(PinnedKey, _pinned);
        if (Persist) Context.Settings.Set(RecentKey, _recent);
        else Context.Settings.Remove(RecentKey);
    }

    private void TogglePin(string text)
    {
        if (_pinned.Remove(text))
            _recent.Insert(0, text);
        else
        {
            if (_pinned.Count >= MaxPinned) return;
            _recent.Remove(text);
            _pinned.Add(text);
        }
        Save();
        RegisterHotkeys();
        Render();
    }

    private void Delete(string text)
    {
        var wasPinned = _pinned.Remove(text);
        _recent.Remove(text);
        Save();
        if (wasPinned) RegisterHotkeys();
        Render();
    }

    // ---------- קיצורי מקלדת לפריטים מוצמדים ----------

    private void RegisterHotkeys()
    {
        _hotkeys?.UnregisterAll();
        if (!Context.Settings.Get(HotkeysKey, true) || _pinned.Count == 0) return;
        _hotkeys ??= new GlobalHotkeys();
        for (var i = 0; i < Math.Min(9, _pinned.Count); i++)
        {
            var slot = i;
            if (!_hotkeys.Register(HotkeyBase + i, GlobalHotkeys.MOD_CONTROL | GlobalHotkeys.MOD_ALT, (uint)('1' + i), () => PasteSlot(slot)))
                Context.Log.Warn($"הקיצור Ctrl+Alt+{i + 1} תפוס על ידי תוכנה אחרת");
        }
    }

    private void PasteSlot(int slot)
    {
        if (slot >= _pinned.Count) return;
        if (!ClipboardWatcher.SetText(_pinned[slot])) return;
        if (Context.Settings.Get(PasteKey, true)) PasteHelper.PasteWhenReleased(Context.Dispatcher);
    }

    // ---------- תצוגה ----------

    private void Render()
    {
        _list.Children.Clear();
        var q = _search.Text.Trim();
        bool Match(string t) => q.Length == 0 || t.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        var pinned = _pinned.Select((t, i) => (t, i)).Where(x => Match(x.t)).ToList();
        var recent = _recent.Where(Match).ToList();
        _count.Text = $"📋 {_recent.Count + _pinned.Count} פריטים";
        var hotkeys = Context.Settings.Get(HotkeysKey, true);

        if (pinned.Count > 0)
        {
            _list.Children.Add(Section("📌 מוצמדים"));
            foreach (var (t, i) in pinned) _list.Children.Add(Row(t, pinned: true, hotkeys && i < 9 ? $"Ctrl+Alt+{i + 1}" : null));
        }
        if (recent.Count > 0)
        {
            if (pinned.Count > 0) _list.Children.Add(Section("אחרונים"));
            foreach (var t in recent) _list.Children.Add(Row(t, pinned: false, null));
        }
        if (pinned.Count == 0 && recent.Count == 0)
        {
            var hint = Ui.Label(q.Length > 0 ? "לא נמצאו תוצאות" : "העתיקו טקסט והוא יופיע כאן.\nהצמידו פריט (📌) כדי לשמור אותו ולקבל לו קיצור מקלדת.", 11.5, Ui.Subtle);
            hint.TextWrapping = TextWrapping.Wrap;
            _list.Children.Add(hint);
        }
    }

    private static TextBlock Section(string title)
    {
        var tb = Ui.Label(title, 11, Ui.Subtle, FontWeights.SemiBold);
        tb.Margin = new Thickness(2, 6, 2, 2);
        return tb;
    }

    private UIElement Row(string item, bool pinned, string? hotkey)
    {
        var oneLine = string.Join(" ", item.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        var label = Ui.Label(oneLine.Length > 200 ? oneLine[..200] + "…" : oneLine, 12);
        label.TextWrapping = TextWrapping.Wrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.MaxHeight = 34; // עד שתי שורות
        label.FlowDirection = StartsRtl(oneLine) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        var dock = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var pin = Ui.RoundButton("", pinned ? "ביטול הצמדה" : "הצמדה (שמירה קבועה וקיצור מקלדת)", 22, 10);
        if (pinned) pin.Background = Ui.Accent;
        pin.Click += (_, _) => TogglePin(item);
        actions.Children.Add(pinned ? pin : Ui.Reveal(pin));
        var del = Ui.RoundButton("", "מחיקה", 22, 9);
        del.Click += (_, _) => Delete(item);
        actions.Children.Add(Ui.Reveal(del));
        DockPanel.SetDock(actions, Dock.Right); // ב-RTL: סוף השורה
        dock.Children.Add(actions);

        if (hotkey != null)
        {
            var badge = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 0, 0, 3), HorizontalAlignment = HorizontalAlignment.Right, Child = Ui.Label(hotkey, 10, Ui.Subtle, ltr: true) };
            badge.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Track);
            DockPanel.SetDock(badge, Dock.Top);
            dock.Children.Add(badge);
        }
        dock.Children.Add(label);

        var row = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 4, 4, 4),
            Margin = new Thickness(0, 1, 0, 2),
            Child = dock,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = (item.Length > 400 ? item[..400] + "…" : item) + "\n\nלחיצה מעתיקה",
            Background = Brushes.Transparent,
        };
        row.SetResourceReference(Border.BackgroundProperty, ThemeKeys.ControlFill);
        row.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && IsInside<Button>(d)) return;
            if (!ClipboardWatcher.SetText(item)) return;
            if (!pinned)
            {
                _recent.Remove(item);
                _recent.Insert(0, item);
                Save();
                Render();
            }
        };
        return row;
    }

    private static bool IsInside<T>(DependencyObject d) where T : DependencyObject
    {
        for (var x = d; x != null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x is T) return true;
        return false;
    }

    /// <summary>האם האות הראשונה בטקסט עברית/ערבית (כדי ליישר נכון).</summary>
    private static bool StartsRtl(string s)
    {
        foreach (var ch in s)
        {
            if (ch is >= '֐' and <= 'ࣿ') return true;
            if (char.IsLetter(ch)) return false;
        }
        return false;
    }

    public override void Dispose()
    {
        _watch?.Dispose();
        _hotkeys?.Dispose();
        base.Dispose();
    }
}

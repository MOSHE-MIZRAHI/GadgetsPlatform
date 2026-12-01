using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Productivity;

/// <summary>
/// היסטוריית לוח קטנה: 5 הטקסטים האחרונים שהועתקו. לחיצה על פריט מעתיקה אותו שוב.
/// ההיסטוריה נשמרת בזיכרון בלבד, אלא אם המשתמש בחר לשמור אותה בין הפעלות.
/// תוכן שמנהלי סיסמאות מסמנים כרגיש לא נקלט.
/// </summary>
public sealed class ClipboardHistoryGadget : GadgetBase, IHasGadgetOptions
{
    private const int MaxItems = 5;
    private const int MaxLength = 5000;
    private const string PersistKey = "persist";
    private const string ItemsKey = "items";

    private readonly List<string> _items = [];
    private StackPanel _list = null!;
    private IDisposable? _watch;
    private bool _persist;

    public IReadOnlyList<GadgetToggleOption> Options { get; } =
        [new(PersistKey, "שמירת ההיסטוריה גם אחרי הפעלה מחדש")];

    public void OnOptionChanged(string key, bool value)
    {
        if (key != PersistKey) return;
        _persist = value;
        Save();
    }

    public override FrameworkElement CreateView()
    {
        _persist = Context.Settings.Get(PersistKey, false);
        if (_persist) _items.AddRange(Context.Settings.Get(ItemsKey, new List<string>()).Take(MaxItems));

        var root = new DockPanel { Margin = new Thickness(2) };
        var head = new DockPanel { Margin = new Thickness(2, 0, 2, 4) };
        var clear = Ui.Reveal(Ui.Chip("ניקוי"));
        clear.Click += (_, _) => { _items.Clear(); Save(); Render(); };
        DockPanel.SetDock(clear, Dock.Right);
        head.Children.Add(clear);
        head.Children.Add(Ui.Label("📋 הועתקו לאחרונה", 12, Ui.Subtle));
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        _list = new StackPanel();
        root.Children.Add(_list);

        if (!Context.HasPermission(GadgetPermissions.Clipboard))
        {
            _list.Children.Add(Ui.Label("אין הרשאת גישה ללוח", 12, Ui.Danger));
            return root;
        }

        _watch = ClipboardWatcher.Subscribe(OnCopied);
        if (_items.Count == 0 && ClipboardWatcher.LastText is { } current) Add(current);
        Render();
        return root;
    }

    private void OnCopied(string text) { Add(text); Render(); }

    private void Add(string text)
    {
        if (text.Length > MaxLength) text = text[..MaxLength];
        _items.Remove(text);
        _items.Insert(0, text);
        if (_items.Count > MaxItems) _items.RemoveRange(MaxItems, _items.Count - MaxItems);
        Save();
    }

    private void Save()
    {
        if (_persist) Context.Settings.Set(ItemsKey, _items);
        else Context.Settings.Remove(ItemsKey);
    }

    private void Render()
    {
        _list.Children.Clear();
        if (_items.Count == 0)
        {
            _list.Children.Add(Ui.Label("העתיקו טקסט והוא יופיע כאן", 11.5, Ui.Subtle));
            return;
        }
        foreach (var item in _items)
        {
            var oneLine = string.Join(" ", item.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
            var label = Ui.Label(oneLine.Length > 120 ? oneLine[..120] + "…" : oneLine, 12);
            label.FlowDirection = StartsRtl(oneLine) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            label.TextAlignment = TextAlignment.Left;
            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 1, 0, 2),
                Child = label,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = item.Length > 400 ? item[..400] + "…" : item,
                Background = Brushes.Transparent,
            };
            row.SetResourceReference(Border.BackgroundProperty, ThemeKeys.ControlFill);
            var text = item;
            row.MouseLeftButtonUp += (_, _) =>
            {
                if (!ClipboardWatcher.SetText(text)) return;
                _items.Remove(text);
                _items.Insert(0, text);
                Save();
                Render();
            };
            _list.Children.Add(Ui.NoDrag(row));
        }
    }

    /// <summary>האם התו האות הראשון בטקסט עברי/ערבי (כדי ליישר נכון).</summary>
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
        base.Dispose();
    }
}

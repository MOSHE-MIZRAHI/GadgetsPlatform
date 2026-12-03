using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Time;

/// <summary>
/// תזכורות: כותבים מה להזכיר ובוחרים בעוד כמה דקות (או שעה, למשל 18:30). במועד נשמע צליל
/// וקופץ חלון קטן מעל הכול, עם "סגירה" או "עוד 5 דקות". התזכורות נשמרות גם אחרי הפעלה מחדש.
/// </summary>
public sealed class RemindersGadget : GadgetBase
{
    public sealed class Reminder { public string Text { get; set; } = ""; public DateTime At { get; set; } }
    private List<Reminder> _items = [];
    private StackPanel _list = null!;
    private TextBox _text = null!, _when = null!;
    private DispatcherTimer _timer = null!;

    public override FrameworkElement CreateView()
    {
        _items = Context.Settings.Get<List<Reminder>>("items", []) ?? [];
        var root = new DockPanel();
        var add = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        _text = Ui.NoDrag(Ui.Input(""));
        _text.ToolTip = "מה להזכיר?";
        add.Children.Add(_text);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        row.Children.Add(Ui.Label("בעוד ", 11.5, Ui.Subtle));
        foreach (var m in new[] { 5, 10, 20, 60 })
        {
            var c = Ui.NoDrag(Ui.Chip(m == 60 ? "שעה" : $"{m}"));
            c.Margin = new Thickness(2, 0, 2, 0);
            var mm = m;
            c.Click += (_, _) => Add(DateTime.Now.AddMinutes(mm));
            row.Children.Add(c);
        }
        _when = Ui.NoDrag(Ui.Input("", ltr: true));
        _when.Width = 52;
        _when.ToolTip = "שעה (18:30) או דקות (45), ואז Enter";
        _when.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && Parse(_when.Text) is DateTime at) { Add(at); _when.Text = ""; } };
        row.Children.Add(_when);
        add.Children.Add(row);
        DockPanel.SetDock(add, Dock.Top);
        root.Children.Add(add);
        _list = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly });
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += (_, _) => Check();
        _timer.Start();
        Build();
        Check();
        return root;
    }

    private static DateTime? Parse(string s)
    {
        s = s.Trim();
        if (int.TryParse(s, out var min) && min > 0) return DateTime.Now.AddMinutes(min);
        if (TimeSpan.TryParse(s, out var t) && t < TimeSpan.FromDays(1))
        {
            var at = DateTime.Today + t;
            return at <= DateTime.Now ? at.AddDays(1) : at;
        }
        return null;
    }

    private void Add(DateTime at)
    {
        var text = _text.Text.Trim();
        if (text.Length == 0) text = "תזכורת";
        _items.Add(new Reminder { Text = text, At = at });
        _text.Text = "";
        Save(); Build();
    }

    private void Save() => Context.Settings.Set("items", _items);

    private void Build()
    {
        _list.Children.Clear();
        foreach (var r in _items.OrderBy(x => x.At))
        {
            var row = new DockPanel { Margin = new Thickness(2, 1, 2, 1) };
            var x = Ui.NoDrag(Ui.Chip("✕"));
            var rr = r;
            x.Click += (_, _) => { _items.Remove(rr); Save(); Build(); };
            DockPanel.SetDock(x, Dock.Left);
            row.Children.Add(x);
            var time = Ui.Label(r.At.Date == DateTime.Today ? r.At.ToString("HH:mm") : r.At.ToString("dd/MM HH:mm"), 12, Ui.Accent, ltr: true);
            DockPanel.SetDock(time, Dock.Left);
            time.Margin = new Thickness(4, 0, 6, 0);
            row.Children.Add(time);
            row.Children.Add(Ui.Label(r.Text, 12.5));
            _list.Children.Add(row);
        }
        if (_items.Count == 0) _list.Children.Add(Ui.Label("אין תזכורות", 11.5, Ui.Subtle));
    }

    private void Check()
    {
        var due = _items.Where(r => r.At <= DateTime.Now).ToList();
        if (due.Count == 0) return;
        foreach (var r in due) { _items.Remove(r); Popup(r); }
        Save(); Build();
    }

    private void Popup(Reminder r)
    {
        try { SystemSounds.Asterisk.Play(); } catch { }
        var stack = new StackPanel { Margin = new Thickness(18) };
        stack.Children.Add(new TextBlock { Text = "⏰ תזכורת", FontSize = 13, Opacity = 0.75 });
        stack.Children.Add(new TextBlock { Text = r.Text, FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12), MaxWidth = 340 });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var w = new Window
        {
            Title = "תזכורת", SizeToContent = SizeToContent.WidthAndHeight, Topmost = true, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, FlowDirection = FlowDirection.RightToLeft, Content = stack, ShowInTaskbar = true,
        };
        var ok = new Button { Content = "סגירה", Padding = new Thickness(16, 4, 16, 4), IsDefault = true };
        ok.Click += (_, _) => w.Close();
        var snooze = new Button { Content = "עוד 5 דקות", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(8, 0, 0, 0) };
        snooze.Click += (_, _) => { _items.Add(new Reminder { Text = r.Text, At = DateTime.Now.AddMinutes(5) }); Save(); Build(); w.Close(); };
        buttons.Children.Add(ok); buttons.Children.Add(snooze);
        stack.Children.Add(buttons);
        w.Show();
        w.Activate();
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Text;

/// <summary>
/// 3 המשימות של היום: שלוש שורות בלבד, סימון ✓ בלחיצה. ביום חדש הסימונים מתאפסים
/// (המשימות שלא הושלמו נשארות), כדי להתחיל כל בוקר עם רשימה קצרה וממוקדת.
/// </summary>
public sealed class TopFocusGadget : GadgetBase
{
    public sealed class Task3
    {
        public string Text { get; set; } = "";
        public bool Done { get; set; }
    }

    private List<Task3> _tasks = [];
    private TextBlock _summary = null!;

    public override FrameworkElement CreateView()
    {
        _tasks = Context.Settings.Get<List<Task3>>("tasks", []) ?? [];
        while (_tasks.Count < 3) _tasks.Add(new Task3());
        var today = DateTime.Today.ToString("yyyy-MM-dd");
        if (Context.Settings.Get("day", today) != today)
        {
            // יום חדש: משימות שהושלמו מתפנות, ואלה שלא נשארות
            foreach (var t in _tasks.Where(t => t.Done)) { t.Text = ""; t.Done = false; }
            Save();
        }
        Context.Settings.Set("day", today);

        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _summary = Ui.Label("", 11, Ui.Subtle);
        _summary.Margin = new Thickness(2, 0, 2, 4);
        root.Children.Add(_summary);
        for (var i = 0; i < 3; i++)
        {
            var t = _tasks[i];
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            // כפתור עגול במקום תיבת סימון, בעיצוב הבועה
            var check = Ui.NoDrag(Ui.RoundButton("", "סימון כהושלם", 26, 12));
            DockPanel.SetDock(check, Dock.Left);
            row.Children.Add(check);
            var text = Ui.NoDrag(Ui.Input(t.Text));
            text.ToolTip = $"משימה {i + 1}";
            text.TextChanged += (_, _) => { t.Text = text.Text; Save(); };
            void Mark()
            {
                text.Opacity = t.Done ? 0.5 : 1;
                text.TextDecorations = t.Done ? TextDecorations.Strikethrough : null;
                check.Content = new TextBlock { Text = t.Done ? "✓" : "", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Ui.Good };
            }
            check.Click += (_, _) => { t.Done = !t.Done; Mark(); Save(); };
            Mark();
            row.Children.Add(text);
            root.Children.Add(row);
        }
        UpdateSummary();
        return root;
    }

    private void Save()
    {
        Context.Settings.Set("tasks", _tasks);
        if (_summary != null) UpdateSummary();
    }

    private void UpdateSummary()
    {
        var done = _tasks.Count(t => t.Done);
        _summary.Text = done == 3 ? "🎉 כל המשימות של היום הושלמו" : $"היום: {done} מתוך 3";
    }
}

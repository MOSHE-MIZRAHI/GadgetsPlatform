using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Hardware;

/// <summary>
/// לוח מאקרו: 6 כפתורים שכל אחד מפעיל תוכנה או סקריפט, מדביק קטע טקסט, או שולח בקשת Webhook.
/// בכפתור ✎ (מופיע בריחוף) עורכים את השם, הסוג והערך של כל כפתור.
/// </summary>
public sealed class MacroPadGadget : GadgetBase
{
    public sealed class Macro
    {
        public string Label { get; set; } = "";
        public string Kind { get; set; } = "run"; // run | paste | web
        public string Value { get; set; } = "";
    }

    private const string Key = "macros";
    private static readonly (string kind, string label)[] Kinds = [("run", "הפעלה"), ("paste", "הדבקה"), ("web", "Webhook")];

    private List<Macro> _macros = [];
    private Grid _root = null!;
    private bool _editing;

    public override FrameworkElement CreateView()
    {
        _macros = Context.Settings.Get<List<Macro>>(Key, []) ?? [];
        while (_macros.Count < 6) _macros.Add(new Macro());
        _root = new Grid();
        Build();
        return _root;
    }

    private void Save() => Context.Settings.Set(Key, _macros);

    private void Build()
    {
        _root.Children.Clear();
        var edit = Ui.Reveal(Ui.NoDrag(Ui.RoundButton("", _editing ? "סיום עריכה" : "עריכת הכפתורים", 24, 11)));
        edit.HorizontalAlignment = HorizontalAlignment.Left;
        edit.VerticalAlignment = VerticalAlignment.Top;
        Panel.SetZIndex(edit, 1);
        edit.Click += (_, _) => { _editing = !_editing; Build(); };

        if (_editing) _root.Children.Add(EditView());
        else
        {
            var grid = new UniformGrid { Columns = 3, Rows = 2, Margin = new Thickness(0, 0, 0, 0) };
            foreach (var m in _macros)
            {
                var empty = string.IsNullOrWhiteSpace(m.Value);
                var icon = m.Kind switch { "paste" => "📋", "web" => "🌐", _ => "▶" };
                var b = Ui.Tile("", empty ? "ריק" : m.Label.Length > 0 ? m.Label : m.Value, out _);
                ((StackPanel)b.Content).Children[0] = new TextBlock { Text = empty ? "＋" : icon, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center };
                b.Opacity = empty ? 0.5 : 1;
                b.ToolTip = empty ? "לחצו על ✎ כדי להגדיר" : m.Value;
                var macro = m;
                b.Click += async (_, _) => { if (empty) { _editing = true; Build(); } else await Run(macro); };
                grid.Children.Add(Ui.NoDrag(b));
            }
            _root.Children.Add(grid);
        }
        _root.Children.Add(edit);
    }

    private UIElement EditView()
    {
        var stack = new StackPanel { Margin = new Thickness(0, 26, 0, 0) };
        foreach (var m in _macros)
        {
            var macro = m;
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var kinds = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (kind, label) in Kinds)
            {
                var chip = Ui.NoDrag(Ui.Chip(label));
                chip.Opacity = macro.Kind == kind ? 1 : 0.45;
                var k = kind;
                chip.Click += (_, _) => { macro.Kind = k; Save(); Build(); };
                kinds.Children.Add(chip);
            }
            DockPanel.SetDock(kinds, Dock.Top);
            row.Children.Add(kinds);
            var name = Ui.NoDrag(Ui.Input(macro.Label));
            name.Width = 70;
            name.ToolTip = "שם הכפתור";
            name.TextChanged += (_, _) => { macro.Label = name.Text; Save(); };
            DockPanel.SetDock(name, Dock.Right);
            row.Children.Add(name);
            var value = Ui.NoDrag(Ui.Input(macro.Value, ltr: macro.Kind != "paste"));
            value.ToolTip = macro.Kind switch
            {
                "paste" => "הטקסט שיודבק בחלון הפעיל",
                "web" => "כתובת שתקבל בקשת POST, למשל https://...",
                _ => "נתיב לתוכנה, לסקריפט או לקובץ, או כתובת אתר",
            };
            value.TextChanged += (_, _) => { macro.Value = value.Text; Save(); };
            value.Margin = new Thickness(0, 0, 4, 0);
            row.Children.Add(value);
            stack.Children.Add(row);
        }
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly };
    }

    private async Task Run(Macro m)
    {
        try
        {
            switch (m.Kind)
            {
                case "paste":
                    ClipboardWatcher.SetText(m.Value);
                    PasteHelper.PasteWhenReleased(Context.Dispatcher);
                    break;
                case "web":
                    using (var r = await Web.Client.PostAsync(m.Value.Trim(), new StringContent($"{{\"source\":\"gadgets\",\"button\":\"{m.Label.Replace("\"", "")}\"}}", System.Text.Encoding.UTF8, "application/json")))
                        Context.Log.Info($"Webhook {m.Label}: {(int)r.StatusCode}");
                    break;
                default:
                    Process.Start(new ProcessStartInfo(m.Value.Trim().Trim('"')) { UseShellExecute = true });
                    break;
            }
        }
        catch (Exception ex) { Context.Log.Info($"המאקרו {m.Label} נכשל: {ex.Message}"); }
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Tools;

/// <summary>
/// כלי טקסט: מדביקים טקסט (או לוקחים מהלוח), רואים ספירת מילים ותווים, ומפעילים פעולה:
/// אותיות גדולות/קטנות, ניקוי רווחים כפולים, הסרת שורות ריקות, מיון שורות, הפיכת כיוון. התוצאה מועתקת ללוח.
/// </summary>
public sealed class TextToolsGadget : GadgetBase
{
    private TextBox _box = null!;
    private TextBlock _stats = null!;

    private static readonly (string label, Func<string, string> fn)[] Ops =
    [
        ("ABC", s => s.ToUpperInvariant()),
        ("abc", s => s.ToLowerInvariant()),
        ("Abc", s => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant())),
        ("רווחים", s => Regex.Replace(Regex.Replace(s, "[ \t]{2,}", " "), "(?m)^[ \t]+|[ \t]+$", "")),
        ("שורות ריקות", s => Regex.Replace(s, @"(\r?\n)[ \t]*(\r?\n)+", "$1").Trim()),
        ("שורה אחת", s => Regex.Replace(s, @"\s*\r?\n\s*", " ").Trim()),
        ("מיון", s => string.Join(Environment.NewLine, s.Split('\n').Select(l => l.TrimEnd('\r')).Order(StringComparer.CurrentCulture))),
        ("ללא כפולים", s => string.Join(Environment.NewLine, s.Split('\n').Select(l => l.TrimEnd('\r')).Distinct())),
    ];

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel();
        var ops = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        var paste = Ui.NoDrag(Ui.Chip("📋"));
        paste.ToolTip = "הדבקה מהלוח";
        paste.Click += (_, _) => { try { if (Clipboard.ContainsText()) _box.Text = Clipboard.GetText(); } catch { } };
        ops.Children.Add(paste);
        foreach (var (label, fn) in Ops)
        {
            var c = Ui.NoDrag(Ui.Chip(label));
            var f = fn;
            c.Click += (_, _) => { _box.Text = f(_box.Text); ClipboardWatcher.SetText(_box.Text); _stats.Text += " · הועתק ✓"; };
            ops.Children.Add(c);
        }
        DockPanel.SetDock(ops, Dock.Bottom);
        root.Children.Add(Ui.Reveal(ops));
        _stats = Ui.Label("", 11, Ui.Subtle);
        DockPanel.SetDock(_stats, Dock.Bottom);
        root.Children.Add(_stats);
        _box = Ui.NoDrag(Ui.Input("", multiline: true));
        _box.TextChanged += (_, _) => Count();
        root.Children.Add(_box);
        Count();
        return root;
    }

    private void Count()
    {
        var t = _box.Text;
        var words = Regex.Matches(t, @"\S+").Count;
        var lines = t.Length == 0 ? 0 : t.Split('\n').Length;
        _stats.Text = $"{words:N0} מילים · {t.Length:N0} תווים · {t.Count(c => !char.IsWhiteSpace(c)):N0} בלי רווחים · {lines:N0} שורות";
    }
}

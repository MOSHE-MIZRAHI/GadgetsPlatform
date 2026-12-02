using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Text;

/// <summary>
/// מתרגם קטן: מתרגם טקסט מהלוח בין אנגלית לעברית (הכיוון מזוהה לבד) דרך השירות החינמי MyMemory.
/// כברירת מחדל מתרגמים רק בלחיצה. עם "תרגום אוטומטי", כל טקסט שמועתק נשלח לתרגום,
/// ולכן לא כדאי להפעיל אותו כשמעתיקים סיסמאות או מידע רגיש.
/// </summary>
public sealed class MiniTranslatorGadget : GadgetBase, IHasGadgetOptions
{
    private const string AutoKey = "auto";
    private TextBlock _source = null!, _result = null!, _status = null!;
    private IDisposable? _sub;
    private string _last = "";

    public IReadOnlyList<GadgetToggleOption> Options { get; } =
        [new(AutoKey, "תרגום אוטומטי של כל טקסט שמועתק (נשלח לשירות MyMemory)")];

    public void OnOptionChanged(string key, bool value) { if (key == AutoKey) Subscribe(); }

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel();
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var go = Ui.NoDrag(Ui.Chip("🌐 תרגום הלוח"));
        go.Click += async (_, _) => { if (Clipboard.ContainsText()) await Translate(Clipboard.GetText(), force: true); };
        DockPanel.SetDock(go, Dock.Right);
        bar.Children.Add(go);
        _status = Ui.Label("עברית ↔ English", 11, Ui.Subtle);
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        _source = Ui.Label("", 11, Ui.Subtle);
        _source.TextWrapping = TextWrapping.Wrap;
        _source.MaxHeight = 34;
        DockPanel.SetDock(_source, Dock.Top);
        root.Children.Add(_source);
        _result = Ui.Label("", 14, null, FontWeights.SemiBold);
        _result.TextWrapping = TextWrapping.Wrap;
        _result.TextTrimming = TextTrimming.None;
        _result.Margin = new Thickness(0, 4, 0, 0);
        root.Children.Add(new ScrollViewer { Content = _result, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly });
        Subscribe();
        return root;
    }

    private void Subscribe()
    {
        _sub?.Dispose();
        _sub = Context.Settings.Get(AutoKey, false) ? ClipboardWatcher.Subscribe(t => _ = Translate(t, force: false)) : null;
    }

    private async Task Translate(string text, bool force)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Length > 500 || (!force && text == _last)) return;
        _last = text;
        var hebrew = text.Count(c => c is >= 'א' and <= 'ת') > text.Count(char.IsAsciiLetter);
        var pair = hebrew ? "he|en" : "en|he";
        _source.Text = text;
        _status.Text = "מתרגם...";
        try
        {
            var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text)}&langpair={pair}";
            using var doc = JsonDocument.Parse(await Web.Client.GetStringAsync(url));
            var translated = doc.RootElement.GetProperty("responseData").GetProperty("translatedText").GetString() ?? "";
            _result.Text = System.Net.WebUtility.HtmlDecode(translated);
            _result.FlowDirection = hebrew ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            _status.Text = hebrew ? "עברית → English" : "English → עברית";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            _status.Text = "התרגום לא זמין כרגע";
        }
    }

    public override void Dispose()
    {
        _sub?.Dispose();
        base.Dispose();
    }
}

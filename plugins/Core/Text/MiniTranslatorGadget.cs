using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Text;

/// <summary>
/// מתרגם קטן: מתרגם טקסט שמועתק בין אנגלית לעברית (הכיוון מזוהה לבד) דרך Google Translate,
/// ואם הוא לא זמין דרך MyMemory. "תרגום אוטומטי" פעיל כברירת מחדל ושולח כל טקסט שמועתק לתרגום,
/// ולכן אפשר לכבות אותו בהגדרות הבועה כשמעתיקים סיסמאות או מידע רגיש (ואז מתרגמים בלחיצה).
/// </summary>
public sealed class MiniTranslatorGadget : GadgetBase, IHasGadgetOptions
{
    private const string AutoKey = "auto";
    private TextBlock _source = null!, _result = null!, _status = null!;
    private IDisposable? _sub;
    private string _last = "";

    public IReadOnlyList<GadgetToggleOption> Options { get; } =
        [new(AutoKey, "תרגום אוטומטי של כל טקסט שמועתק (נשלח ל-Google Translate)", true)];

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
        _sub = Context.Settings.Get(AutoKey, true) ? ClipboardWatcher.Subscribe(t => _ = Translate(t, force: false)) : null;
    }

    private async Task Translate(string text, bool force)
    {
        text = text.Trim();
        if (text.Length == 0 || (!force && text == _last)) return;
        if (!force && (text.Length > 1000 || Uri.IsWellFormedUriString(text, UriKind.Absolute))) return; // לא מתרגמים קישורים או טקסטים ארוכים מאוד אוטומטית
        _last = text;
        if (text.Length > 1500) text = text[..1500];
        var hebrew = text.Count(c => c is >= 'א' and <= 'ת') > text.Count(char.IsAsciiLetter);
        var target = hebrew ? "en" : "he";
        _source.Text = text;
        _status.Text = "מתרגם...";
        var translated = await GoogleAsync(text, target) ?? await MyMemoryAsync(text, hebrew ? "he|en" : "en|he");
        if (translated is null) { _status.Text = "התרגום לא זמין כרגע. בדקו את החיבור לאינטרנט"; return; }
        _result.Text = translated;
        _result.FlowDirection = target == "he" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _status.Text = hebrew ? "עברית → English" : "English → עברית";
    }

    /// <summary>Google Translate (נקודת הקצה החינמית של הדפדפן): שפת המקור מזוהה לבד.</summary>
    private async Task<string?> GoogleAsync(string text, string target)
    {
        try
        {
            var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl={target}&dt=t&ie=UTF-8&oe=UTF-8&q={Uri.EscapeDataString(text)}";
            using var doc = JsonDocument.Parse(await Web.Client.GetStringAsync(url));
            // התשובה: [[["תרגום","מקור",...],...],...]: מחברים את כל המשפטים
            var parts = doc.RootElement[0].EnumerateArray().Select(seg => seg[0].GetString()).Where(t => t != null);
            var result = string.Concat(parts);
            return result.Length > 0 ? result : null;
        }
        catch (Exception ex) { Context.Log.Info("Google Translate: " + ex.Message); return null; }
    }

    /// <summary>גיבוי: MyMemory.</summary>
    private async Task<string?> MyMemoryAsync(string text, string pair)
    {
        try
        {
            var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text)}&langpair={pair}";
            using var doc = JsonDocument.Parse(await Web.Client.GetStringAsync(url));
            var t = doc.RootElement.GetProperty("responseData").GetProperty("translatedText").GetString();
            return string.IsNullOrWhiteSpace(t) ? null : System.Net.WebUtility.HtmlDecode(t);
        }
        catch (Exception ex) { Context.Log.Info("MyMemory: " + ex.Message); return null; }
    }

    public override void Dispose()
    {
        _sub?.Dispose();
        base.Dispose();
    }
}

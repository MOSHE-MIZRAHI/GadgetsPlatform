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
        go.Click += async (_, _) =>
        {
            string? text = null;
            for (var i = 0; i < 5 && text is null; i++)
            {
                try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
                catch (System.Runtime.InteropServices.COMException) { await Task.Delay(60); } // הלוח תפוס רגע על ידי תוכנה אחרת
            }
            if (string.IsNullOrWhiteSpace(text)) { _status.Text = "אין טקסט בלוח. העתיקו טקסט ונסו שוב"; return; }
            await Translate(text, force: true);
        };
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
        _errors.Clear();
        // שלוש דרכים, לפי הסדר: Google (שתי נקודות קצה) ואז MyMemory. הראשונה שמצליחה קובעת.
        var translated = await TryAsync("Google", () => GoogleGtxAsync(text, target))
                      ?? await TryAsync("Google 2", () => GoogleDictAsync(text, target))
                      ?? await TryAsync("MyMemory", () => MyMemoryAsync(text, hebrew ? "he|en" : "en|he"));
        if (translated is null)
        {
            _status.Text = "⚠ התרגום נכשל";
            _result.FlowDirection = FlowDirection.RightToLeft;
            _result.Text = "אף שירות תרגום לא ענה. בדקו את החיבור לאינטרנט, או שחומת אש חוסמת את התוכנה.\n" + string.Join("\n", _errors);
            return;
        }
        _result.Text = translated;
        _result.FlowDirection = target == "he" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _status.Text = hebrew ? "עברית → English" : "English → עברית";
    }

    private readonly List<string> _errors = [];

    private async Task<string?> TryAsync(string name, Func<Task<string?>> call)
    {
        try
        {
            var r = await call();
            if (string.IsNullOrWhiteSpace(r)) { _errors.Add($"{name}: תשובה ריקה"); return null; }
            return r;
        }
        catch (Exception ex)
        {
            _errors.Add($"{name}: {ex.Message}");
            Context.Log.Info($"{name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>בקשה עם זהות של דפדפן רגיל (חלק מהשירותים דוחים זהות לא מוכרת).</summary>
    private static async Task<JsonDocument> GetJsonAsync(string url)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        using var res = await Web.Client.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"השרת החזיר {(int)res.StatusCode}");
        try { return JsonDocument.Parse(body); }
        catch (JsonException) { throw new InvalidOperationException("תשובה לא צפויה מהשרת"); }
    }

    /// <summary>Google Translate (נקודת הקצה החינמית של הדפדפן): שפת המקור מזוהה לבד.</summary>
    private static async Task<string?> GoogleGtxAsync(string text, string target)
    {
        var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl={target}&dt=t&ie=UTF-8&oe=UTF-8&q={Uri.EscapeDataString(text)}";
        using var doc = await GetJsonAsync(url);
        // התשובה: [[["תרגום","מקור",...],...],...]: מחברים את כל המשפטים
        var parts = doc.RootElement[0].EnumerateArray()
            .Where(seg => seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
            .Select(seg => seg[0].GetString());
        return string.Concat(parts);
    }

    /// <summary>נקודת קצה שנייה של Google (זו שהתוסף של Chrome משתמש בה).</summary>
    private static async Task<string?> GoogleDictAsync(string text, string target)
    {
        var url = $"https://clients5.google.com/translate_a/t?client=dict-chrome-ex&sl=auto&tl={target}&q={Uri.EscapeDataString(text)}";
        using var doc = await GetJsonAsync(url);
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("sentences", out var sentences))
            return string.Concat(sentences.EnumerateArray().Select(x => x.TryGetProperty("trans", out var t) ? t.GetString() : ""));
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0) return null;
        var first = root[0];
        return first.ValueKind switch
        {
            JsonValueKind.String => first.GetString(),
            JsonValueKind.Array when first.GetArrayLength() > 0 => first[0].GetString(),
            _ => null,
        };
    }

    /// <summary>גיבוי: MyMemory.</summary>
    private static async Task<string?> MyMemoryAsync(string text, string pair)
    {
        var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text)}&langpair={pair}";
        using var doc = await GetJsonAsync(url);
        var t = doc.RootElement.GetProperty("responseData").GetProperty("translatedText").GetString();
        return string.IsNullOrWhiteSpace(t) ? null : System.Net.WebUtility.HtmlDecode(t);
    }

    public override void Dispose()
    {
        _sub?.Dispose();
        base.Dispose();
    }
}

using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Utilities;

/// <summary>
/// ניטור שרתים: נקודה ירוקה/אדומה לכל כתובת ברשימה, בדיקה כל 60 שניות.
/// כתובת שמתחילה ב-http/https נבדקת בבקשת HTTP (תקין = תשובה מתחת ל-500); אחרת נשלח פינג.
/// הרשימה נערכת בתוך הבועה ("עריכה").
/// </summary>
public sealed class UrlHealthGadget : GadgetBase
{
    private const string TargetsKey = "targets";
    private const string DefaultTargets = "1.1.1.1\nhttps://www.google.com";

    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private StackPanel _list = null!;
    private TextBox _editor = null!;
    private Button _editButton = null!;
    private TextBlock _when = null!;
    private DispatcherTimer _timer = null!;
    private List<string> _targets = [];
    private readonly Dictionary<string, (bool ok, string detail)> _results = [];
    private bool _checking;

    public override FrameworkElement CreateView()
    {
        _targets = Parse(Context.Settings.Get(TargetsKey, DefaultTargets));

        var root = new DockPanel { Margin = new Thickness(2) };
        var head = new DockPanel { Margin = new Thickness(2, 0, 2, 4) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var now = Ui.Chip("בדיקה");
        now.Click += (_, _) => _ = CheckAll();
        buttons.Children.Add(now);
        _editButton = Ui.Chip("עריכה");
        _editButton.Click += (_, _) => ToggleEditor();
        buttons.Children.Add(_editButton);
        DockPanel.SetDock(buttons, Dock.Right);
        head.Children.Add(Ui.Reveal(buttons));
        _when = Ui.Label("🌐 שרתים", 12, Ui.Subtle);
        head.Children.Add(_when);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        _editor = Ui.Input(string.Join("\n", _targets), multiline: true, ltr: true);
        _editor.Height = 90;
        _editor.Visibility = Visibility.Collapsed;
        _editor.ToolTip = "כתובת אחת בכל שורה: כתובת IP, שם שרת או https://…";
        DockPanel.SetDock(_editor, Dock.Top);
        root.Children.Add(_editor);

        _list = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly });

        if (!Context.HasPermission(GadgetPermissions.Network))
        {
            _list.Children.Add(Ui.Label("אין הרשאת רשת", 12, Ui.Danger));
            return root;
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _timer.Tick += (_, _) => _ = CheckAll();
        _timer.Start();
        Render();
        _ = CheckAll();
        return root;
    }

    private static List<string> Parse(string text) =>
        text.Split(['\n', '\r', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList();

    private void ToggleEditor()
    {
        if (_editor.Visibility == Visibility.Visible)
        {
            _targets = Parse(_editor.Text);
            Context.Settings.Set(TargetsKey, string.Join("\n", _targets));
            _editor.Visibility = Visibility.Collapsed;
            _editButton.Content = Ui.Label("עריכה", 11);
            _results.Clear();
            Render();
            _ = CheckAll();
        }
        else
        {
            _editor.Text = string.Join("\n", _targets);
            _editor.Visibility = Visibility.Visible;
            _editButton.Content = Ui.Label("שמירה", 11);
            _editor.Focus();
        }
    }

    private async Task CheckAll()
    {
        if (_checking || Context.IsHostHidden) return;
        _checking = true;
        try
        {
            var targets = _targets.ToList();
            var results = await Task.WhenAll(targets.Select(Check));
            for (var i = 0; i < targets.Count; i++) _results[targets[i]] = results[i];
            _when.Text = $"🌐 נבדק ב-{DateTime.Now:HH:mm}";
            Render();
        }
        finally { _checking = false; }
    }

    private static async Task<(bool ok, string detail)> Check(string target)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                using var req = new HttpRequestMessage(HttpMethod.Head, target);
                using var resp = await s_http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
                var code = (int)resp.StatusCode;
                return (code < 500, code < 500 ? $"{sw.ElapsedMilliseconds} ms" : $"שגיאה {code}");
            }
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(target, 2000);
            return reply.Status == IPStatus.Success ? (true, $"{reply.RoundtripTime} ms") : (false, "אין תגובה");
        }
        catch (TaskCanceledException) { return (false, "זמן תגובה ארוך"); }
        catch (Exception) { return (false, "לא זמין"); }
    }

    private void Render()
    {
        _list.Children.Clear();
        if (_targets.Count == 0)
        {
            _list.Children.Add(Ui.Label("אין כתובות. לחצו \"עריכה\"", 12, Ui.Subtle));
            return;
        }
        foreach (var t in _targets)
        {
            var known = _results.TryGetValue(t, out var r);
            var row = new DockPanel { Margin = new Thickness(2, 2, 2, 2) };
            var dot = Ui.Dot(!known ? Ui.Faint : r.ok ? Ui.Good : Ui.Danger, 10);
            dot.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);
            var detail = Ui.Label(known ? r.detail : "…", 11.5, Ui.Subtle);
            DockPanel.SetDock(detail, Dock.Right);
            row.Children.Add(detail);
            var name = t.Replace("https://", "").Replace("http://", "").TrimEnd('/');
            row.Children.Add(Ui.Label(name, 12.5, null, null, ltr: true));
            row.ToolTip = t;
            _list.Children.Add(row);
        }
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

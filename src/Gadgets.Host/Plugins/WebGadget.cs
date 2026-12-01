using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gadgets.Host.Localization;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;
using Gadgets.Sdk;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Gadgets.Host.Plugins;

/// <summary>
/// מתאם שמריץ תוסף HTML/JS בתוך הבועה באמצעות WebView2.
/// משתמשים ב-WebView2CompositionControl (ולא WebView2 הרגיל) כי הבועה היא חלון שקוף,
/// והפקד הרגיל לא מצויר בחלונות כאלה.
///
/// בצד ה-JS זמין האובייקט window.gadget:
///   await gadget.settings.get(key, defaultValue)
///   await gadget.settings.set(key, value)
///   gadget.log(message)
///   gadget.onActivated(callback) / gadget.onDeactivated(callback)
///   gadget.onOptionChanged((key, value) => ...)  // מתגים מ-"options" ב-manifest
///   gadget.instanceId, gadget.manifest
/// וצבעי ערכת הנושא כמשתני CSS: var(--gadget-text), var(--gadget-subtle), var(--gadget-accent), var(--gadget-track)
/// </summary>
internal sealed class WebGadget : IGadget, IHasGadgetOptions
{
    /// <summary>המתגים מגיעים מה-manifest (המארח ממזג אותם), כאן רק מעבירים שינויים ל-JS.</summary>
    public IReadOnlyList<GadgetToggleOption> Options => [];

    public void OnOptionChanged(string key, bool value)
    {
        if (_ready) Reply(new JsonObject { ["event"] = "option", ["key"] = key, ["value"] = value });
    }

    private static Task<CoreWebView2Environment>? s_env;
    private GadgetContext? _ctx;
    private WebView2CompositionControl? _web;
    private bool _ready;

    private string VirtualHost => $"{_ctx!.Manifest.Id.ToLowerInvariant()}.gadget.local";

    public void Initialize(IGadgetContext context) => _ctx = (GadgetContext)context;

    public FrameworkElement CreateView()
    {
        var root = new Grid();
        _web = new WebView2CompositionControl
        {
            DefaultBackgroundColor = System.Drawing.Color.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        root.Children.Add(_web);
        _ = InitAsync(root);
        return root;
    }

    private async Task InitAsync(Grid root)
    {
        try
        {
            s_env ??= CoreWebView2Environment.CreateAsync(null,
                Path.Combine(SettingsStore.LocalDataRoot, "WebView2"));
            var env = await s_env;
            await _web!.EnsureCoreWebView2Async(env);
            var core = _web.CoreWebView2;

            core.Settings.AreDevToolsEnabled = true;  // F12 לפיתוח תוספים
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;

            core.SetVirtualHostNameToFolderMapping(VirtualHost, _ctx!.PluginDirectory,
                CoreWebView2HostResourceAccessKind.DenyCors);

            // בלי הרשאת network חוסמים כל בקשה שאינה לקבצי התוסף עצמו
            if (!_ctx.HasPermission(GadgetPermissions.Network))
            {
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += (_, e) =>
                {
                    if (Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var u)
                        && !u.Host.Equals(VirtualHost, StringComparison.OrdinalIgnoreCase)
                        && u.Scheme is "http" or "https")
                        e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Forbidden", "");
                };
            }

            // חלונות קופצים אסורים: הכל קורה בתוך הבועה
            core.NewWindowRequested += (_, e) => e.Handled = true;

            await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildBridgeScript());
            core.WebMessageReceived += OnWebMessage;

            // צבעי ערכת הנושא כמשתני CSS: --gadget-text, --gadget-subtle, --gadget-accent, --gadget-track
            core.NavigationCompleted += (_, _) => PushTheme(Themes.ThemeManager.Current);
            Themes.ThemeManager.Changed += PushTheme;

            core.Navigate($"https://{VirtualHost}/{_ctx.Manifest.Entry.Replace('\\', '/')}");
            _ready = true;
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowError(root, Loc.Get("Web_MissingRuntime"));
        }
        catch (Exception ex)
        {
            _ctx?.Log.Error("אתחול WebView2 נכשל", ex);
            ShowError(root, ex.Message);
        }
    }

    private void PushTheme(Themes.Theme t)
    {
        var core = _web?.CoreWebView2;
        if (core is null) return;
        var css = Themes.ThemeManager.Css;
        var js = "(() => { const s = document.documentElement.style;" +
                 $"s.setProperty('--gadget-text','{css(t.Text)}');" +
                 $"s.setProperty('--gadget-subtle','{css(t.Subtle)}');" +
                 $"s.setProperty('--gadget-accent','{css(t.Accent)}');" +
                 $"s.setProperty('--gadget-track','{css(t.Track)}');" +
                 $"s.setProperty('--gadget-control','{css(t.Control)}'); }})();";
        _ = core.ExecuteScriptAsync(js);
    }

    private static void ShowError(Grid root, string text)
    {
        root.Children.Clear();
        root.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(10),
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        });
    }

    private string BuildBridgeScript()
    {
        // JsonObject ולא טיפוס אנונימי: שמות השדות נשארים גם אחרי ערפול הקוד
        var manifestJson = new JsonObject
        {
            ["id"] = _ctx!.Manifest.Id,
            ["name"] = _ctx.Manifest.Name,
            ["version"] = _ctx.Manifest.Version,
            ["permissions"] = new JsonArray(_ctx.Manifest.Permissions.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray()),
        }.ToJsonString();
        var instanceJson = JsonSerializer.Serialize(_ctx.InstanceId);
        return $$"""
        (() => {
          const pending = new Map(); let seq = 0;
          const listeners = { activated: [], deactivated: [], option: [] };
          const call = (method, args) => new Promise((resolve, reject) => {
            const id = ++seq; pending.set(id, { resolve, reject });
            window.chrome.webview.postMessage(JSON.stringify({ id, method, ...args }));
          });
          window.chrome.webview.addEventListener('message', ev => {
            const msg = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
            if (msg.event) { (listeners[msg.event] || []).forEach(f => { try { f(msg.key, msg.value); } catch (e) { console.error(e); } }); return; }
            const p = pending.get(msg.id); if (!p) return; pending.delete(msg.id);
            msg.error ? p.reject(new Error(msg.error)) : p.resolve(msg.result);
          });
          window.gadget = Object.freeze({
            instanceId: {{instanceJson}},
            manifest: {{manifestJson}},
            settings: Object.freeze({
              get: (key, defaultValue) => call('settings.get', { key }).then(v => v === null || v === undefined ? defaultValue : v),
              set: (key, value) => call('settings.set', { key, value }),
            }),
            log: (message) => call('log', { message: String(message) }),
            onActivated: (f) => listeners.activated.push(f),
            onDeactivated: (f) => listeners.deactivated.push(f),
            onOptionChanged: (f) => listeners.option.push(f),
          });
          document.documentElement.dir = 'rtl';
        })();
        """;
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        int id = 0;
        try
        {
            var msg = JsonNode.Parse(e.TryGetWebMessageAsString())!.AsObject();
            id = msg["id"]?.GetValue<int>() ?? 0;
            var method = msg["method"]?.GetValue<string>();
            var key = msg["key"]?.GetValue<string>() ?? "";
            JsonNode? result = null;
            switch (method)
            {
                case "settings.get":
                    result = _ctx!.SettingsStore.GetRaw(key);
                    break;
                case "settings.set":
                    _ctx!.SettingsStore.SetRaw(key, msg["value"]?.DeepClone());
                    break;
                case "log":
                    _ctx!.Log.Info(msg["message"]?.GetValue<string>() ?? "");
                    break;
                default:
                    throw new InvalidOperationException($"פעולה לא מוכרת: {method}");
            }
            Reply(new JsonObject { ["id"] = id, ["result"] = result });
        }
        catch (Exception ex)
        {
            Reply(new JsonObject { ["id"] = id, ["error"] = ex.Message });
        }
    }

    private void Reply(JsonObject o) => _web?.CoreWebView2?.PostWebMessageAsString(o.ToJsonString());

    private void SendEvent(string name)
    {
        if (_ready) Reply(new JsonObject { ["event"] = name });
    }

    public void OnActivated() => SendEvent("activated");
    public void OnDeactivated() => SendEvent("deactivated");

    public void Dispose()
    {
        Themes.ThemeManager.Changed -= PushTheme;
        _web?.Dispose();
        _web = null;
    }
}

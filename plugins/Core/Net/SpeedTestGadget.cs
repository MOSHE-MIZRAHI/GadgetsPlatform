using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Net;

/// <summary>
/// בדיקת מהירות אינטרנט: זמן תגובה (פינג), הורדה והעלאה, מול השרתים של Cloudflare.
/// רץ רק כשלוחצים (בערך 15 שניות), והתוצאה האחרונה נשמרת.
/// </summary>
public sealed class SpeedTestGadget : GadgetBase
{
    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(40) };
    private TextBlock _down = null!, _up = null!, _ping = null!, _status = null!;
    private Button _go = null!;
    private bool _running;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        _down = Cell(grid, "⬇ הורדה");
        _up = Cell(grid, "⬆ העלאה");
        _ping = Cell(grid, "⏱ פינג");
        root.Children.Add(grid);
        _status = Ui.Label(Context.Settings.Get("last", ""), 10.5, Ui.Subtle);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_status);
        _go = Ui.NoDrag(Ui.Chip("▶ בדיקה"));
        _go.HorizontalAlignment = HorizontalAlignment.Center;
        _go.Margin = new Thickness(0, 4, 0, 0);
        _go.Click += async (_, _) => await Run();
        root.Children.Add(_go);
        _down.Text = Context.Settings.Get("down", "—");
        _up.Text = Context.Settings.Get("up", "—");
        _ping.Text = Context.Settings.Get("ping", "—");
        return root;
    }

    private static TextBlock Cell(Panel parent, string title)
    {
        var s = new StackPanel();
        var t = Ui.Label(title, 10.5, Ui.Subtle);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var v = Ui.Label("—", 17, null, FontWeights.SemiBold, ltr: true);
        v.HorizontalAlignment = HorizontalAlignment.Center;
        s.Children.Add(t); s.Children.Add(v);
        parent.Children.Add(s);
        return v;
    }

    private static HttpRequestMessage Req(HttpMethod m, string url)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        return r;
    }

    private async Task Run()
    {
        if (_running) return;
        _running = true;
        _go.IsEnabled = false;
        try
        {
            // פינג: חציון של 8 בקשות קטנות
            _status.Text = "בודק זמן תגובה…";
            var times = new List<double>();
            for (var i = 0; i < 8; i++)
            {
                var sw = Stopwatch.StartNew();
                using var r = await s_http.SendAsync(Req(HttpMethod.Get, "https://speed.cloudflare.com/__down?bytes=0"), HttpCompletionOption.ResponseHeadersRead);
                times.Add(sw.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            _ping.Text = $"{times[times.Count / 2]:0} ms";

            // הורדה: עד 10 שניות או 100MB, מדידה רציפה
            _status.Text = "בודק הורדה…";
            var bytes = 0L;
            var total = Stopwatch.StartNew();
            while (total.Elapsed.TotalSeconds < 10 && bytes < 100_000_000)
            {
                using var r = await s_http.SendAsync(Req(HttpMethod.Get, "https://speed.cloudflare.com/__down?bytes=25000000"), HttpCompletionOption.ResponseHeadersRead);
                await using var st = await r.Content.ReadAsStreamAsync();
                var buf = new byte[81920];
                int n;
                while ((n = await st.ReadAsync(buf)) > 0)
                {
                    bytes += n;
                    if (total.Elapsed.TotalSeconds > 10) break;
                    _down.Text = Mbps(bytes, total.Elapsed.TotalSeconds);
                }
            }
            _down.Text = Mbps(bytes, total.Elapsed.TotalSeconds);

            // העלאה: כמה חבילות של 5MB
            _status.Text = "בודק העלאה…";
            var payload = new byte[5_000_000];
            Random.Shared.NextBytes(payload);
            var sent = 0L;
            var up = Stopwatch.StartNew();
            while (up.Elapsed.TotalSeconds < 8 && sent < 40_000_000)
            {
                var req = Req(HttpMethod.Post, "https://speed.cloudflare.com/__up");
                req.Content = new ByteArrayContent(payload);
                using var r = await s_http.SendAsync(req);
                sent += payload.Length;
                _up.Text = Mbps(sent, up.Elapsed.TotalSeconds);
            }
            _status.Text = $"נבדק ב-{DateTime.Now:dd/MM HH:mm}";
            Context.Settings.Set("down", _down.Text);
            Context.Settings.Set("up", _up.Text);
            Context.Settings.Set("ping", _ping.Text);
            Context.Settings.Set("last", _status.Text);
        }
        catch (Exception ex) { _status.Text = "⚠ הבדיקה נכשלה: " + (ex is TaskCanceledException ? "אין תגובה מהשרת" : ex.Message); }
        finally { _running = false; _go.IsEnabled = true; }
    }

    private static string Mbps(long bytes, double sec) => sec <= 0 ? "—" : $"{bytes * 8 / sec / 1_000_000:0.#}";
}

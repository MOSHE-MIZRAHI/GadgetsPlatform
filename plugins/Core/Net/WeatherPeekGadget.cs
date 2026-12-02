using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Net;

/// <summary>
/// מזג אוויר: במנוחה מוצגים הטמפרטורה והסמל. בריחוף או במגע נפתחים תחזית ל-6 השעות הקרובות,
/// לחות ואיכות אוויר. הנתונים מ-Open-Meteo (חינמי, בלי הרשמה). את העיר משנים בשדה שמופיע בריחוף.
/// </summary>
public sealed class WeatherPeekGadget : GadgetBase
{
    private TextBlock _temp = null!, _icon = null!, _place = null!, _details = null!;
    private StackPanel _hours = null!;
    private TextBox _city = null!;
    private DispatcherTimer _timer = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
        var now = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _icon = new TextBlock { FontSize = 30, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        now.Children.Add(_icon);
        _temp = Ui.Label("--°", 30, null, FontWeights.SemiBold, ltr: true);
        now.Children.Add(_temp);
        root.Children.Add(now);
        _place = Ui.Label("", 11.5, Ui.Subtle);
        _place.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_place);

        var more = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        _hours = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        more.Children.Add(_hours);
        _details = Ui.Label("", 11, Ui.Subtle);
        _details.HorizontalAlignment = HorizontalAlignment.Center;
        _details.Margin = new Thickness(0, 4, 0, 4);
        more.Children.Add(_details);
        _city = Ui.NoDrag(Ui.Input(Context.Settings.Get("city", "ירושלים")));
        _city.Width = 200;
        _city.ToolTip = "עיר (Enter לעדכון)";
        _city.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { Context.Settings.Set("city", _city.Text.Trim()); Context.Settings.Remove("lat"); await RefreshAsync(); } };
        more.Children.Add(_city);
        root.Children.Add(Ui.Reveal(more));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
        // כשהתחזית נפתחת בריחוף, התוכן מוקטן כדי להיכנס לבועה במקום להיחתך למעלה ולמטה
        return new Viewbox { Child = root, Stretch = System.Windows.Media.Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
    }

    private async Task RefreshAsync()
    {
        try
        {
            var (lat, lon, name) = await LocationAsync();
            var inv = CultureInfo.InvariantCulture;
            var url = $"https://api.open-meteo.com/v1/forecast?latitude={lat.ToString(inv)}&longitude={lon.ToString(inv)}" +
                      "&current=temperature_2m,relative_humidity_2m,weather_code,is_day&hourly=temperature_2m,weather_code&forecast_hours=7&timezone=auto";
            using var doc = JsonDocument.Parse(await Web.Client.GetStringAsync(url));
            var cur = doc.RootElement.GetProperty("current");
            var day = cur.GetProperty("is_day").GetInt32() == 1;
            _temp.Text = $"{cur.GetProperty("temperature_2m").GetDouble():0}°";
            _icon.Text = Icon(cur.GetProperty("weather_code").GetInt32(), day);
            _place.Text = name;

            var hourly = doc.RootElement.GetProperty("hourly");
            var times = hourly.GetProperty("time").EnumerateArray().Select(t => DateTime.Parse(t.GetString()!, inv)).ToList();
            var temps = hourly.GetProperty("temperature_2m").EnumerateArray().Select(t => t.GetDouble()).ToList();
            var codes = hourly.GetProperty("weather_code").EnumerateArray().Select(t => t.GetInt32()).ToList();
            _hours.Children.Clear();
            for (var i = 1; i < Math.Min(7, times.Count); i++)
            {
                var col = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
                col.Children.Add(Center(Ui.Label(times[i].ToString("HH"), 10, Ui.Subtle, ltr: true)));
                col.Children.Add(Center(new TextBlock { Text = Icon(codes[i], times[i].Hour is >= 6 and < 19), FontSize = 14 }));
                col.Children.Add(Center(Ui.Label($"{temps[i]:0}°", 11, null, ltr: true)));
                _hours.Children.Add(col);
            }

            var humidity = cur.GetProperty("relative_humidity_2m").GetInt32();
            var aqi = await AqiAsync(lat, lon);
            _details.Text = $"לחות {humidity}%" + (aqi is int a ? $" · איכות אוויר {a} ({AqiText(a)})" : "");
        }
        catch (Exception ex)
        {
            _place.Text = "מזג האוויר לא זמין כרגע";
            Context.Log.Info("מזג אוויר: " + ex.Message);
        }
    }

    private static FrameworkElement Center(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }

    /// <summary>מיקום העיר (נשמר אחרי החיפוש הראשון).</summary>
    private async Task<(double lat, double lon, string name)> LocationAsync()
    {
        if (Context.Settings.Get("lat", double.NaN) is var lat && !double.IsNaN(lat))
            return (lat, Context.Settings.Get("lon", 0.0), Context.Settings.Get("place", ""));
        var city = Context.Settings.Get("city", "ירושלים");
        var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1&language=he";
        using var doc = JsonDocument.Parse(await Web.Client.GetStringAsync(url));
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            throw new InvalidOperationException("העיר לא נמצאה");
        var r = results[0];
        var place = r.GetProperty("name").GetString() ?? city;
        (lat, var lon) = (r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
        Context.Settings.Set("lat", lat);
        Context.Settings.Set("lon", lon);
        Context.Settings.Set("place", place);
        return (lat, lon, place);
    }

    private static async Task<int?> AqiAsync(double lat, double lon)
    {
        try
        {
            var inv = CultureInfo.InvariantCulture;
            var url = $"https://air-quality-api.open-meteo.com/v1/air-quality?latitude={lat.ToString(inv)}&longitude={lon.ToString(inv)}&current=european_aqi";
            using var doc = JsonDocument.Parse(await Web.Client.GetStringAsync(url));
            return (int)Math.Round(doc.RootElement.GetProperty("current").GetProperty("european_aqi").GetDouble());
        }
        catch { return null; }
    }

    private static string AqiText(int a) => a switch { <= 20 => "טובה מאוד", <= 40 => "טובה", <= 60 => "בינונית", <= 80 => "ירודה", _ => "גרועה" };

    /// <summary>קודי מזג האוויר של WMO לסמלים.</summary>
    private static string Icon(int code, bool day) => code switch
    {
        0 => day ? "☀️" : "🌙",
        1 or 2 => day ? "🌤️" : "☁️",
        3 => "☁️",
        45 or 48 => "🌫️",
        >= 51 and <= 67 => "🌧️",
        >= 71 and <= 77 => "❄️",
        >= 80 and <= 82 => "🌦️",
        85 or 86 => "🌨️",
        >= 95 => "⛈️",
        _ => "🌡️",
    };

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

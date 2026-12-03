using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Time;

/// <summary>
/// שעון עולמי: עד 4 ערים, לכל אחת השעה, ההפרש מכאן וסימן יום/לילה.
/// בריחוף בוחרים ערים מרשימה (לחיצה מוסיפה או מסירה).
/// </summary>
public sealed class WorldClockGadget : GadgetBase
{
    private static readonly (string name, string tz)[] Cities =
    [
        ("ירושלים", "Israel Standard Time"), ("ניו יורק", "Eastern Standard Time"), ("לוס אנג'לס", "Pacific Standard Time"),
        ("לונדון", "GMT Standard Time"), ("פריז", "Romance Standard Time"), ("ברלין", "W. Europe Standard Time"),
        ("מוסקבה", "Russian Standard Time"), ("דובאי", "Arabian Standard Time"), ("מומבאי", "India Standard Time"),
        ("בנגקוק", "SE Asia Standard Time"), ("סינגפור", "Singapore Standard Time"), ("טוקיו", "Tokyo Standard Time"),
        ("סידני", "AUS Eastern Standard Time"), ("שיקגו", "Central Standard Time"), ("טורונטו", "Eastern Standard Time"), ("סאו פאולו", "E. South America Standard Time"),
    ];
    private StackPanel _rows = null!;
    private WrapPanel _picker = null!;
    private DispatcherTimer _timer = null!;
    private List<string> _chosen = [];

    public override FrameworkElement CreateView()
    {
        _chosen = Context.Settings.Get<List<string>>("cities", ["ניו יורק", "לונדון", "טוקיו"]) ?? [];
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _rows = new StackPanel();
        root.Children.Add(_rows);
        _picker = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        root.Children.Add(Ui.Reveal(_picker));
        BuildPicker();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
        return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly };
    }

    private void BuildPicker()
    {
        _picker.Children.Clear();
        foreach (var (name, _) in Cities)
        {
            var on = _chosen.Contains(name);
            var chip = Ui.NoDrag(Ui.Chip(name));
            chip.Opacity = on ? 1 : 0.45;
            chip.Margin = new Thickness(2);
            var n = name;
            chip.Click += (_, _) =>
            {
                if (_chosen.Contains(n)) _chosen.Remove(n);
                else { if (_chosen.Count >= 4) _chosen.RemoveAt(0); _chosen.Add(n); }
                Context.Settings.Set("cities", _chosen);
                BuildPicker(); Tick();
            };
            _picker.Children.Add(chip);
        }
    }

    private void Tick()
    {
        _rows.Children.Clear();
        var now = DateTime.UtcNow;
        foreach (var name in _chosen)
        {
            var tzId = Cities.FirstOrDefault(c => c.name == name).tz;
            if (tzId is null) continue;
            TimeZoneInfo tz;
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(tzId); } catch { continue; }
            var t = TimeZoneInfo.ConvertTimeFromUtc(now, tz);
            var diff = (t - DateTime.Now).TotalHours;
            var row = new DockPanel { Margin = new Thickness(4, 3, 4, 3) };
            var time = Ui.Label(t.ToString("HH:mm"), 22, null, FontWeights.SemiBold, ltr: true);
            DockPanel.SetDock(time, Dock.Left);
            row.Children.Add(time);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(Ui.Label((t.Hour is >= 6 and < 19 ? "☀️ " : "🌙 ") + name, 13, null, FontWeights.SemiBold));
            var d = Math.Round(diff * 2) / 2;
            info.Children.Add(Ui.Label(d == 0 ? "כמו כאן" : d > 0 ? $"{d:0.#} שעות לפנינו" : $"{-d:0.#} שעות אחרינו", 10.5, Ui.Subtle));
            row.Children.Add(info);
            _rows.Children.Add(row);
        }
        if (_chosen.Count == 0) _rows.Children.Add(Ui.Label("רחפו ובחרו ערים", 12, Ui.Subtle));
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

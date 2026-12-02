using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Text;

/// <summary>
/// טבעות בריאות: טבעת מים שמתרוקנת במשך שעה (לחיצה = שתיתי כוס, הטבעת מתמלאת והמונה היומי עולה),
/// וטבעת יציבה שמתרוקנת בכל 30 דקות (לחיצה = התיישרתי / קמתי). כשטבעת מתרוקנת היא נצבעת ונשמע צליל עדין.
/// </summary>
public sealed class WellnessRingGadget : GadgetBase
{
    private static readonly TimeSpan WaterEvery = TimeSpan.FromMinutes(60), PostureEvery = TimeSpan.FromMinutes(30);
    private Ring _water = null!, _posture = null!;
    private TextBlock _status = null!;
    private DispatcherTimer _timer = null!;
    private DateTime _waterAt, _postureAt;
    private int _cups;
    private bool _waterAlerted, _postureAlerted;

    public override FrameworkElement CreateView()
    {
        var today = DateTime.Today.ToString("yyyy-MM-dd");
        _cups = Context.Settings.Get("day", today) == today ? Context.Settings.Get("cups", 0) : 0;
        Context.Settings.Set("day", today);
        _waterAt = _postureAt = DateTime.Now;

        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _water = new Ring { Width = 76, Height = 76, Stroke = 7, ArcBrush = Ui.Accent };
        var w = Ui.RowButton(_water, "לחיצה: שתיתי כוס מים");
        w.Click += (_, _) => { _waterAt = DateTime.Now; _waterAlerted = false; _cups++; Context.Settings.Set("cups", _cups); Context.Settings.Set("day", DateTime.Today.ToString("yyyy-MM-dd")); Tick(); };
        row.Children.Add(w);
        _posture = new Ring { Width = 76, Height = 76, Stroke = 7, ArcBrush = Ui.Good };
        var p = Ui.RowButton(_posture, "לחיצה: התיישרתי או קמתי");
        p.Click += (_, _) => { _postureAt = DateTime.Now; _postureAlerted = false; Tick(); };
        row.Children.Add(p);
        root.Children.Add(row);
        _status = Ui.Label("", 11, Ui.Subtle);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_status);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
        return root;
    }

    private void Tick()
    {
        var now = DateTime.Now;
        var wLeft = 1 - (now - _waterAt) / WaterEvery;
        var pLeft = 1 - (now - _postureAt) / PostureEvery;
        _water.Value = Math.Max(0, wLeft) * 100;
        _water.CenterText = $"💧{_cups}";
        _water.SubText = wLeft > 0 ? $"{(int)Math.Ceiling(wLeft * WaterEvery.TotalMinutes)} דק׳" : "לשתות!";
        _water.ArcBrush = wLeft > 0.15 ? Ui.Accent : Ui.Warn;
        _posture.Value = Math.Max(0, pLeft) * 100;
        _posture.CenterText = "🧍";
        _posture.SubText = pLeft > 0 ? $"{(int)Math.Ceiling(pLeft * PostureEvery.TotalMinutes)} דק׳" : "להתיישר!";
        _posture.ArcBrush = pLeft > 0.15 ? Ui.Good : Ui.Warn;
        _status.Text = $"היום: {_cups} כוסות מים";
        if (wLeft <= 0 && !_waterAlerted) { _waterAlerted = true; Alert(); }
        if (pLeft <= 0 && !_postureAlerted) { _postureAlerted = true; Alert(); }
    }

    private void Alert()
    {
        try { SystemSounds.Asterisk.Play(); } catch { }
    }

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

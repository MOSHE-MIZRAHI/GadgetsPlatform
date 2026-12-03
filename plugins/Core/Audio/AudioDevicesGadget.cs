using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Audio;

/// <summary>
/// התקני שמע: כל הרמקולים/אוזניות וכל המיקרופונים ברשימה אחת. לחיצה קובעת כברירת מחדל,
/// וכפתור להשתקת המיקרופון (מושלם לשיחות).
/// </summary>
public sealed class AudioDevicesGadget : GadgetBase
{
    private StackPanel _list = null!;
    private DispatcherTimer _timer = null!;
    private string _key = "";

    public override FrameworkElement CreateView()
    {
        _list = new StackPanel();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => { if (!Context.IsHostHidden) Refresh(); };
        _timer.Start();
        Refresh();
        return new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private void Refresh(bool force = false)
    {
        var outs = CoreAudio.ListDevices(CoreAudio.Flow.Render);
        var ins = CoreAudio.ListDevices(CoreAudio.Flow.Capture);
        var defOut = CoreAudio.GetDefault(CoreAudio.Flow.Render)?.Id;
        var defIn = CoreAudio.GetDefault(CoreAudio.Flow.Capture)?.Id;
        var micMuted = CoreAudio.GetMute(CoreAudio.Flow.Capture) ?? false;
        var key = string.Join("|", outs.Select(d => d.Id)) + defOut + string.Join("|", ins.Select(d => d.Id)) + defIn + micMuted;
        if (!force && key == _key) return;
        _key = key;
        _list.Children.Clear();
        Section("🔊 רמקולים ואוזניות", outs, defOut, null);
        Section("🎙 מיקרופון", ins, defIn, micMuted);
    }

    private void Section(string title, List<CoreAudio.Device> devices, string? def, bool? micMuted)
    {
        var head = new DockPanel { Margin = new Thickness(0, 4, 0, 1) };
        if (micMuted is bool muted)
        {
            var mute = Ui.NoDrag(Ui.Chip(muted ? "🔇 מושתק" : "🎙 פתוח"));
            Ui.Paint((TextBlock)mute.Content, TextBlock.ForegroundProperty, muted ? Ui.Danger : Ui.Good);
            mute.Padding = new Thickness(6, 1, 6, 1);
            mute.Click += (_, _) => { CoreAudio.SetMute(CoreAudio.Flow.Capture, !muted); Refresh(true); };
            DockPanel.SetDock(mute, Dock.Left);
            head.Children.Add(mute);
        }
        head.Children.Add(Ui.Label(title, 11.5, Ui.Subtle, FontWeights.SemiBold));
        _list.Children.Add(head);
        if (devices.Count == 0) { _list.Children.Add(Ui.Label("לא נמצאו התקנים", 11, Ui.Subtle)); return; }
        foreach (var d in devices)
        {
            var on = d.Id == def;
            var row = new DockPanel();
            var dot = Ui.Dot(on ? Ui.Good : Ui.Faint, 8);
            dot.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);
            row.Children.Add(Ui.Label(d.Name, 12, on ? Ui.Text : Ui.Subtle, on ? FontWeights.SemiBold : null));
            var btn = Ui.RowButton(row, on ? "ברירת המחדל" : "לחיצה קובעת כברירת מחדל");
            var id = d.Id;
            btn.Click += (_, _) => { CoreAudio.SetDefault(id); Refresh(true); };
            _list.Children.Add(btn);
        }
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

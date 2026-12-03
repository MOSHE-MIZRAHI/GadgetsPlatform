using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Microsoft.Win32;

namespace Gadgets.Plugins.Core.SysTools;

/// <summary>
/// זמן פעילות ועדכונים: כמה זמן המחשב דולק מאז ההפעלה האחרונה, והאם Windows Update מחכה להפעלה מחדש.
/// כפתורים לפתיחת Windows Update ולהפעלה מחדש (שתי לחיצות לאישור).
/// </summary>
public sealed class UptimeGadget : GadgetBase
{
    private TextBlock _uptime = null!, _since = null!, _update = null!;
    private Button _restart = null!;
    private DispatcherTimer _timer = null!, _confirm = null!;
    private bool _armed;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        root.Children.Add(Ui.Label("⏱ דולק כבר", 11.5, Ui.Subtle));
        _uptime = Ui.Label("", 20, null, FontWeights.SemiBold);
        _since = Ui.Label("", 11, Ui.Subtle);
        _update = Ui.Label("", 11.5);
        _update.Margin = new Thickness(0, 4, 0, 0);
        root.Children.Add(_uptime); root.Children.Add(_since); root.Children.Add(_update);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var wu = Ui.NoDrag(Ui.Chip("🔄 Windows Update"));
        wu.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true }); } catch { } };
        _restart = Ui.NoDrag(Ui.Chip(""));
        _restart.Click += (_, _) => Restart();
        bar.Children.Add(wu); bar.Children.Add(_restart);
        root.Children.Add(Ui.Reveal(bar));
        _confirm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _confirm.Tick += (_, _) => { _confirm.Stop(); _armed = false; Refresh(); };
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
        return root;
    }

    private static bool RebootPending()
    {
        try
        {
            using var a = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            using var b = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            return a != null || b != null;
        }
        catch { return false; }
    }

    private void Refresh()
    {
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        _uptime.Text = up.TotalDays >= 1 ? $"{(int)up.TotalDays} ימים ו-{up.Hours} שעות" : $"{up.Hours} שעות ו-{up.Minutes} דקות";
        Ui.Paint(_uptime, TextBlock.ForegroundProperty, up.TotalDays >= 7 ? Ui.Warn : Ui.Text);
        _since.Text = $"מאז {DateTime.Now - up:dd/MM HH:mm}" + (up.TotalDays >= 7 ? " · כדאי להפעיל מחדש" : "");
        var pending = RebootPending();
        _update.Text = pending ? "⚠ עדכון מחכה להפעלה מחדש" : "✓ אין עדכון שמחכה להפעלה מחדש";
        Ui.Paint(_update, TextBlock.ForegroundProperty, pending ? Ui.Warn : Ui.Good);
        ((TextBlock)_restart.Content).Text = _armed ? "⚠ בטוחים? לחצו שוב" : "⟳ הפעלה מחדש";
        Ui.Paint((TextBlock)_restart.Content, TextBlock.ForegroundProperty, _armed ? Ui.Danger : Ui.Text);
    }

    private void Restart()
    {
        if (!_armed) { _armed = true; _confirm.Start(); Refresh(); return; }
        _armed = false; _confirm.Stop(); Refresh();
        try { Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
    }

    public override void Dispose() { _timer?.Stop(); _confirm?.Stop(); base.Dispose(); }
}

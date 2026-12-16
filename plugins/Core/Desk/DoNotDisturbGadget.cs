using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Desk;

/// <summary>
/// נא לא להפריע: מדליק ומכבה את "נא לא להפריע" (Focus Assist) של Windows בלחיצה, גם לזמן קצוב
/// (30 דקות, שעה, שעתיים). המצב נקרא ונכתב דרך מצב WNF של מרכז ההודעות. אם Windows לא מקבל את
/// השינוי (בגרסאות מסוימות של Windows 11), נפתח מסך ההגדרות במקום.
/// </summary>
public sealed class DoNotDisturbGadget : GadgetBase
{
    private const ulong WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED = 0x0D83063EA3BF1C75;
    [DllImport("ntdll.dll")] private static extern int NtQueryWnfStateData(ref ulong name, IntPtr type, IntPtr scope, out uint stamp, out int buffer, ref uint size);
    [DllImport("ntdll.dll")] private static extern int NtUpdateWnfStateData(ref ulong name, ref int buffer, int length, IntPtr type, IntPtr scope, uint matchingStamp, int checkStamp);

    private TextBlock _icon = null!, _state = null!, _sub = null!;
    private DispatcherTimer _timer = null!;
    private DateTime? _until;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var face = new StackPanel();
        _icon = Ui.Label("", 30);
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _state = Ui.Label("", 14, null, FontWeights.SemiBold);
        _state.HorizontalAlignment = HorizontalAlignment.Center;
        face.Children.Add(_icon); face.Children.Add(_state);
        var toggle = Ui.RowButton(face, "לחיצה מדליקה או מכבה");
        toggle.Click += (_, _) => { _until = null; Set(!IsOn()); };
        root.Children.Add(toggle);
        _sub = Ui.Label("", 10.5, Ui.Subtle);
        _sub.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_sub);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var (m, label) in new[] { (30, "30 ד׳"), (60, "שעה"), (120, "שעתיים") })
        {
            var c = Ui.NoDrag(Ui.Chip(label));
            var mm = m;
            c.Click += (_, _) => { _until = DateTime.Now.AddMinutes(mm); Set(true); };
            row.Children.Add(c);
        }
        var settings = Ui.NoDrag(Ui.Chip("⚙"));
        settings.ToolTip = "הגדרות ההתראות של Windows";
        settings.Click += (_, _) => OpenSettings();
        row.Children.Add(settings);
        root.Children.Add(Ui.Reveal(row));
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
        return root;
    }

    private static int Read()
    {
        var name = WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED;
        uint size = sizeof(int);
        return NtQueryWnfStateData(ref name, IntPtr.Zero, IntPtr.Zero, out _, out var v, ref size) == 0 && size >= sizeof(int) ? v : 0;
    }

    private static bool IsOn() => Read() != 0;

    private void Set(bool on)
    {
        var name = WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED;
        var value = on ? 1 : 0; // 1 = עדיפות בלבד, 0 = כבוי
        try { NtUpdateWnfStateData(ref name, ref value, sizeof(int), IntPtr.Zero, IntPtr.Zero, 0, 0); } catch { }
        // בודקים אחרי רגע ש-Windows באמת קיבל את השינוי; אם לא, פותחים את ההגדרות
        var check = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        check.Tick += (_, _) =>
        {
            check.Stop();
            if (IsOn() != on) { _sub.Text = "Windows לא קיבל את השינוי, פותח את ההגדרות"; OpenSettings(); }
            Tick();
        };
        check.Start();
        Tick();
    }

    private static void OpenSettings()
    {
        var uri = Environment.OSVersion.Version.Build >= 22000 ? "ms-settings:notifications" : "ms-settings:quiethours";
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
    }

    private void Tick()
    {
        if (_until is DateTime u && DateTime.Now >= u) { _until = null; Set(false); return; }
        var on = IsOn();
        if (!on) _until = null;
        _icon.Text = on ? "🔕" : "🔔";
        _state.Text = on ? "נא לא להפריע: פעיל" : "נא לא להפריע: כבוי";
        Ui.Paint(_state, TextBlock.ForegroundProperty, on ? Ui.Accent : Ui.Text);
        if (!_sub.Text.StartsWith("Windows"))
            _sub.Text = _until is DateTime t ? $"עד {t:HH:mm}" : on ? "ההתראות מושתקות" : "לחיצה משתיקה התראות";
        else if (on) _sub.Text = "ההתראות מושתקות";
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

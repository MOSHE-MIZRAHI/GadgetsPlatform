using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Microsoft.Win32;

namespace Gadgets.Plugins.Core.Desk;

/// <summary>
/// מצב כהה/בהיר של Windows בלחיצה, עם אפשרות למעבר אוטומטי לפי שעה (בהיר בבוקר, כהה בערב).
/// </summary>
public sealed class ThemeSwitchGadget : GadgetBase
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);

    private TextBlock _icon = null!, _state = null!;
    private Button _auto = null!;
    private TextBox _lightAt = null!, _darkAt = null!;
    private DispatcherTimer _timer = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _icon = Ui.Label("", 30);
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _state = Ui.Label("", 12, Ui.Subtle);
        _state.HorizontalAlignment = HorizontalAlignment.Center;
        var stack = new StackPanel();
        stack.Children.Add(_icon); stack.Children.Add(_state);
        var toggle = Ui.RowButton(stack, "לחיצה מחליפה בין כהה לבהיר");
        toggle.Click += (_, _) => Set(!IsLight());
        root.Children.Add(toggle);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        _auto = Ui.NoDrag(Ui.Chip("⏰ אוטומטי"));
        _auto.Click += (_, _) => { Context.Settings.Set("auto", !Context.Settings.Get("auto", false)); Refresh(); Check(); };
        _lightAt = Ui.NoDrag(Ui.Input(Context.Settings.Get("lightAt", "07:00"), ltr: true));
        _darkAt = Ui.NoDrag(Ui.Input(Context.Settings.Get("darkAt", "19:00"), ltr: true));
        foreach (var tb in new[] { _lightAt, _darkAt }) { tb.Width = 52; tb.Margin = new Thickness(2, 0, 2, 0); }
        _lightAt.ToolTip = "שעת מעבר לבהיר"; _darkAt.ToolTip = "שעת מעבר לכהה";
        _lightAt.LostFocus += (_, _) => Context.Settings.Set("lightAt", _lightAt.Text.Trim());
        _darkAt.LostFocus += (_, _) => Context.Settings.Set("darkAt", _darkAt.Text.Trim());
        row.Children.Add(_auto);
        row.Children.Add(Ui.Label("☀", 12)); row.Children.Add(_lightAt);
        row.Children.Add(Ui.Label("🌙", 12)); row.Children.Add(_darkAt);
        root.Children.Add(Ui.Reveal(row));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _timer.Tick += (_, _) => { Check(); Refresh(); };
        _timer.Start();
        Check();
        Refresh();
        return root;
    }

    private static bool IsLight()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return (k?.GetValue("AppsUseLightTheme") as int? ?? 1) != 0;
    }

    private void Set(bool light)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            k.SetValue("AppsUseLightTheme", light ? 1 : 0, RegistryValueKind.DWord);
            k.SetValue("SystemUsesLightTheme", light ? 1 : 0, RegistryValueKind.DWord);
            // מודיעים לכל החלונות שהצבעים השתנו (כמו שעושה מסך ההגדרות)
            SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, IntPtr.Zero, "ImmersiveColorSet", 0x0002, 1000, out _);
        }
        catch (Exception ex) { Context.Log.Info("מצב כהה: " + ex.Message); }
        Refresh();
    }

    private void Check()
    {
        if (!Context.Settings.Get("auto", false)) return;
        if (!TimeSpan.TryParse(_lightAt.Text, out var l) || !TimeSpan.TryParse(_darkAt.Text, out var d)) return;
        var now = DateTime.Now.TimeOfDay;
        var wantLight = l < d ? now >= l && now < d : now >= l || now < d;
        if (wantLight != IsLight()) Set(wantLight);
    }

    private void Refresh()
    {
        var light = IsLight();
        _icon.Text = light ? "☀️" : "🌙";
        _state.Text = light ? "מצב בהיר · לחיצה לכהה" : "מצב כהה · לחיצה לבהיר";
        _auto.Opacity = Context.Settings.Get("auto", false) ? 1 : 0.45;
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

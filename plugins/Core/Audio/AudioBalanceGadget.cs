using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Microsoft.Win32;

namespace Gadgets.Plugins.Core.Audio;

/// <summary>
/// איזון שמע: מתג סטריאו / מונו (אותה הגדרה כמו "שמע מונו" בנגישות של Windows),
/// ומחוון איזון בין הערוץ השמאלי לימני של התקן ההשמעה הנוכחי.
/// </summary>
public sealed class AudioBalanceGadget : GadgetBase
{
    private const string MonoPath = @"Software\Microsoft\Multimedia\Audio";
    private const string MonoValue = "AccessibilityMonoMixState";

    private Button _mono = null!;
    private Slider _balance = null!;
    private TextBlock _value = null!;
    private bool _init;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _mono = Ui.NoDrag(Ui.Chip(""));
        _mono.HorizontalAlignment = HorizontalAlignment.Center;
        _mono.Padding = new Thickness(16, 5, 16, 5);
        _mono.Click += (_, _) => { SetMono(!IsMono()); UpdateUi(); };
        root.Children.Add(_mono);

        var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var r = Ui.Label("ימין", 11, Ui.Subtle);
        var l = Ui.Label("שמאל", 11, Ui.Subtle);
        DockPanel.SetDock(r, Dock.Left);
        DockPanel.SetDock(l, Dock.Right);
        row.Children.Add(r);
        row.Children.Add(l);
        // המחוון משמאל לימין כמו הרמקולים עצמם: שמאל = -100, ימין = 100
        _balance = Ui.NoDrag(Ui.Slider(-100, 100));
        _balance.FlowDirection = FlowDirection.LeftToRight;
        _balance.Margin = new Thickness(6, 0, 6, 0);
        _balance.ValueChanged += (_, e) => { if (!_init) ApplyBalance(e.NewValue); };
        row.Children.Add(_balance);
        root.Children.Add(row);

        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        _value = Ui.Label("", 11, Ui.Subtle);
        bottom.Children.Add(_value);
        var reset = Ui.NoDrag(Ui.Chip("⟲ מרכז"));
        reset.ToolTip = "איפוס האיזון: אותה עוצמה בשני הערוצים";
        reset.Margin = new Thickness(8, 0, 0, 0);
        reset.Click += (_, _) => { _balance.Value = 0; ApplyBalance(0); };
        bottom.Children.Add(reset);
        root.Children.Add(bottom);
        UpdateUi();
        return root;
    }

    public override void OnActivated() => UpdateUi();

    private static bool IsMono()
    {
        using var k = Registry.CurrentUser.OpenSubKey(MonoPath);
        return k?.GetValue(MonoValue) is int v && v != 0;
    }

    private void SetMono(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(MonoPath);
            k.SetValue(MonoValue, on ? 1 : 0, RegistryValueKind.DWord);
        }
        catch (Exception ex) { _value.Text = "לא ניתן לשנות: " + ex.Message; }
    }

    private void UpdateUi()
    {
        var mono = IsMono();
        _mono.Content = Ui.Label(mono ? "🔈 מונו" : "🔊 סטריאו", 13, null, FontWeights.SemiBold);
        _mono.ToolTip = "לחיצה מחליפה בין סטריאו למונו. חל על צלילים שמתחילים מעכשיו";
        _init = true;
        var left = CoreAudio.GetChannel(CoreAudio.Flow.Render, 0);
        var right = CoreAudio.GetChannel(CoreAudio.Flow.Render, 1);
        _balance.IsEnabled = left is not null && right is not null;
        if (left is float lv && right is float rv)
        {
            var max = Math.Max(lv, rv);
            _balance.Value = max <= 0 ? 0 : Math.Round((rv - lv) / max * 100);
        }
        _init = false;
        ShowValue();
    }

    /// <summary>שומרים על העוצמה של הערוץ החזק, ומחלישים את השני לפי האיזון.</summary>
    private void ApplyBalance(double balance)
    {
        var left = CoreAudio.GetChannel(CoreAudio.Flow.Render, 0) ?? 0;
        var right = CoreAudio.GetChannel(CoreAudio.Flow.Render, 1) ?? 0;
        var level = Math.Max(left, right);
        if (level <= 0) return;
        var b = (float)(balance / 100);
        CoreAudio.SetChannel(CoreAudio.Flow.Render, 0, b > 0 ? level * (1 - b) : level);
        CoreAudio.SetChannel(CoreAudio.Flow.Render, 1, b < 0 ? level * (1 + b) : level);
        ShowValue();
    }

    private void ShowValue()
    {
        var v = _balance.Value;
        _value.Text = !_balance.IsEnabled ? "התקן ההשמעה לא תומך באיזון" : Math.Abs(v) < 3 ? "מאוזן" : v < 0 ? $"שמאל {Math.Abs(v):0}%" : $"ימין {v:0}%";
    }
}

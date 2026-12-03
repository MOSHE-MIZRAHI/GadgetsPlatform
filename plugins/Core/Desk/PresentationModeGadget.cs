using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Gadgets.Sdk.Services;

namespace Gadgets.Plugins.Core.Desk;

/// <summary>
/// מצב מצגת: לחיצה אחת לפני שיתוף מסך או הרצאה. מסתיר את שאר הבועות ואת אייקוני שולחן העבודה,
/// משתיק את הרמקולים ומונע כיבוי מסך ושינה. לחיצה נוספת מחזירה הכל בדיוק כמו שהיה.
/// </summary>
public sealed class PresentationModeGadget : GadgetBase
{
    private bool _on, _iconsWereVisible, _wasMuted;
    private DeskNative.AwakeRequest? _awake;
    private TextBlock _icon = null!, _state = null!;
    private TextBlock _details = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var stack = new StackPanel();
        _icon = Ui.Label("", 28);
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _state = Ui.Label("", 13, null, FontWeights.SemiBold);
        _state.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(_icon); stack.Children.Add(_state);
        var btn = Ui.RowButton(stack);
        btn.Click += (_, _) => Toggle();
        root.Children.Add(btn);
        _details = Ui.Label("", 10.5, Ui.Subtle);
        _details.HorizontalAlignment = HorizontalAlignment.Center;
        _details.TextWrapping = TextWrapping.Wrap;
        _details.TextAlignment = TextAlignment.Center;
        root.Children.Add(_details);
        Refresh();
        return root;
    }

    private void Toggle()
    {
        _on = !_on;
        if (_on)
        {
            _iconsWereVisible = DeskNative.DesktopIconsVisible();
            DeskNative.SetDesktopIcons(false);
            _wasMuted = CoreAudio.GetMute(CoreAudio.Flow.Render) ?? false;
            CoreAudio.SetMute(CoreAudio.Flow.Render, true);
            _awake = new DeskNative.AwakeRequest("מצב מצגת");
            Context.GetService<IBubblesService>()?.HideOthers(Context.InstanceId);
        }
        else Restore();
        Refresh();
    }

    private void Restore()
    {
        if (_iconsWereVisible) DeskNative.SetDesktopIcons(true);
        if (!_wasMuted) CoreAudio.SetMute(CoreAudio.Flow.Render, false);
        _awake?.Dispose(); _awake = null;
        Context.GetService<IBubblesService>()?.HideOthers(null);
    }

    private void Refresh()
    {
        _icon.Text = _on ? "🎤" : "🖥";
        _state.Text = _on ? "מצב מצגת פעיל" : "הפעלת מצב מצגת";
        Ui.Paint(_state, TextBlock.ForegroundProperty, _on ? Ui.Good : Ui.Text);
        _details.Text = _on ? "בועות ואייקונים מוסתרים · שקט · המסך לא ייכבה\nלחיצה מחזירה הכל" : "מסתיר בועות ואייקונים, משתיק ומונע כיבוי מסך";
    }

    public override void Dispose() { if (_on) Restore(); base.Dispose(); }
}

using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Tools;

/// <summary>
/// הדבקה נקייה: מנקה את העיצוב (גופנים, צבעים, טבלאות) מהלוח ומשאיר טקסט בלבד.
/// לחיצה אחת מנקה ומדביקה בחלון הקודם, או מצב אוטומטי שמנקה כל העתקה.
/// </summary>
public sealed class PlainPasteGadget : GadgetBase
{
    private TextBlock _status = null!;
    private bool _auto;
    private IDisposable? _sub;

    public override FrameworkElement CreateView()
    {
        _auto = Context.Settings.Get("auto", false);
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var btn = Ui.NoDrag(Ui.Tile("", "הדבקה כטקסט נקי", out _));
        btn.Click += (_, _) => { if (Clean()) PasteHelper.PasteWhenReleased(Context.Dispatcher); };
        root.Children.Add(btn);
        var auto = Ui.NoDrag(Ui.Chip(""));
        void Paint() { ((TextBlock)auto.Content).Text = _auto ? "⚡ ניקוי אוטומטי: פועל" : "⚡ ניקוי אוטומטי: כבוי"; auto.Opacity = _auto ? 1 : 0.6; }
        auto.Click += (_, _) => { _auto = !_auto; Context.Settings.Set("auto", _auto); Paint(); Hook(); };
        auto.HorizontalAlignment = HorizontalAlignment.Center;
        Paint();
        root.Children.Add(auto);
        _status = Ui.Label("", 11, Ui.Subtle);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_status);
        Hook();
        return root;
    }

    private void Hook()
    {
        _sub?.Dispose(); _sub = null;
        if (_auto) _sub = ClipboardWatcher.Subscribe(_ => Context.Dispatcher.BeginInvoke(() => Clean(true)));
    }

    /// <summary>משאיר בלוח רק טקסט. מחזיר true אם יש טקסט.</summary>
    private bool Clean(bool silent = false)
    {
        try
        {
            if (!Clipboard.ContainsText()) { if (!silent) _status.Text = "אין טקסט בלוח"; return false; }
            var data = Clipboard.GetDataObject();
            var formats = data?.GetFormats() ?? [];
            var rich = formats.Any(f => f is "HTML Format" or "Rich Text Format" or "Rich Text Format Without Objects");
            if (rich) ClipboardWatcher.SetText(Clipboard.GetText());
            _status.Text = rich ? "✓ העיצוב הוסר" : "הטקסט כבר נקי";
            return true;
        }
        catch { return false; }
    }

    public override void Dispose() { _sub?.Dispose(); base.Dispose(); }
}

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Power;

/// <summary>
/// כיבוי, הפעלה מחדש, התנתקות ונעילה.
/// נעילה מיידית. שלוש האחרות דורשות לחיצה שנייה תוך 3 שניות ("לאשר? (3)").
/// </summary>
public sealed class SessionActionsGadget : GadgetBase
{
    private sealed class ActionTile
    {
        public required Button Button { get; init; }
        public required TextBlock Text { get; init; }
        public required string Label { get; init; }
        public required Action Run { get; init; }
        public bool NeedsConfirm { get; init; }
    }

    private readonly List<ActionTile> _tiles = [];
    private ActionTile? _armed;
    private int _countdown;
    private DispatcherTimer _timer = null!;
    private static readonly Brush ArmedBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0x6B, 0x6B));

    public override FrameworkElement CreateView()
    {
        var grid = new UniformGrid { Columns = 2, Rows = 2, Margin = new Thickness(4) };
        Add(grid, Ui.IcoPower, "כיבוי", true, () => RunShutdown("/s /t 0"));
        Add(grid, Ui.IcoRestart, "הפעלה מחדש", true, () => RunShutdown("/r /t 0"));
        Add(grid, Ui.IcoSignOut, "התנתקות", true, () => RunShutdown("/l"));
        Add(grid, Ui.IcoLock, "נעילה", false, () => Native.LockWorkStation());

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            _countdown--;
            if (_countdown <= 0) Disarm();
            else if (_armed != null) _armed.Text.Text = $"לאשר? ({_countdown})";
        };
        return grid;
    }

    private void Add(UniformGrid grid, string glyph, string label, bool confirm, Action run)
    {
        var btn = Ui.Tile(glyph, label, out var text);
        var tile = new ActionTile { Button = btn, Text = text, Label = label, Run = run, NeedsConfirm = confirm };
        btn.Click += (_, _) => OnClick(tile);
        _tiles.Add(tile);
        grid.Children.Add(btn);
    }

    private void OnClick(ActionTile tile)
    {
        if (!tile.NeedsConfirm || _armed == tile)
        {
            Disarm();
            try { tile.Run(); }
            catch (Exception ex) { Context.Log.Error($"הפעולה '{tile.Label}' נכשלה", ex); }
            return;
        }
        // לחיצה ראשונה: הכפתור הופך לאישור עם ספירה לאחור
        Disarm();
        _armed = tile;
        _countdown = 3;
        tile.Text.Text = $"לאשר? ({_countdown})";
        tile.Button.Background = ArmedBrush;
        _timer.Start();
    }

    private void Disarm()
    {
        _timer?.Stop();
        if (_armed != null)
        {
            _armed.Text.Text = _armed.Label;
            _armed.Button.ClearValue(Control.BackgroundProperty);
        }
        _armed = null;
    }

    /// <summary>shutdown.exe מטפל בהרשאות הנדרשות בעצמו, כך שלא צריך הרשאות מנהל.</summary>
    private void RunShutdown(string args)
    {
        try { Process.Start(new ProcessStartInfo("shutdown.exe", args) { CreateNoWindow = true, UseShellExecute = false }); }
        catch (Exception ex) { Context.Log.Info("כיבוי/הפעלה מחדש נכשלו: " + ex.Message); }
    }

    // אם המשתמש עזב את הבועה, מבטלים אישור פתוח כדי שלחיצה מקרית אחר כך לא תכבה את המחשב
    public override void OnDeactivated() => Disarm();

    public override void Dispose()
    {
        _timer?.Stop();
        base.Dispose();
    }
}

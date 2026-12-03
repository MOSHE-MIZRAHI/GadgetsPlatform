using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Time;

/// <summary>ספירה לאחור לאירוע: שם ותאריך (בריחוף), ומספר הימים, השעות והדקות שנשארו.</summary>
public sealed class CountdownGadget : GadgetBase
{
    private TextBlock _title = null!, _days = null!, _rest = null!;
    private DispatcherTimer _timer = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _title = Ui.Label("", 14, null, FontWeights.SemiBold);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_title);
        _days = Ui.Label("", 40, null, FontWeights.Bold, ltr: true);
        _days.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_days);
        _rest = Ui.Label("", 11.5, Ui.Subtle);
        _rest.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_rest);

        var edit = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        var name = Ui.NoDrag(Ui.Input(Context.Settings.Get("name", "חופשה")));
        name.Width = 100;
        name.ToolTip = "שם האירוע";
        name.TextChanged += (_, _) => { Context.Settings.Set("name", name.Text); Tick(); };
        edit.Children.Add(name);
        var date = Ui.NoDrag(new DatePicker { SelectedDate = Target, Width = 120, Margin = new Thickness(4, 0, 0, 0), FlowDirection = FlowDirection.LeftToRight });
        date.SelectedDateChanged += (_, _) => { if (date.SelectedDate is DateTime d) { Context.Settings.Set("date", d.ToString("yyyy-MM-dd")); Tick(); } };
        edit.Children.Add(date);
        root.Children.Add(Ui.Reveal(edit));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
        return root;
    }

    private DateTime Target => DateTime.TryParse(Context.Settings.Get("date", ""), out var d) ? d : DateTime.Today.AddDays(30);

    private void Tick()
    {
        var name = Context.Settings.Get("name", "חופשה");
        _title.Text = $"⏳ עד {name}";
        var left = Target - DateTime.Now;
        if (left <= TimeSpan.Zero)
        {
            _days.Text = "🎉";
            _rest.Text = left.TotalDays > -1 ? "היום!" : $"עברו {(int)-left.TotalDays} ימים";
            return;
        }
        _days.Text = $"{(int)left.TotalDays}";
        _rest.Text = $"ימים · {left.Hours} שעות ו-{left.Minutes} דקות · {Target:dd/MM/yyyy}";
    }

    public override void Dispose() { _timer?.Stop(); base.Dispose(); }
}

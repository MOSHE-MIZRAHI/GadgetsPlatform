using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Monitor;

/// <summary>
/// כרטיס מסך וטמפרטורות: עומס GPU בטבעת, טמפרטורת GPU וטמפרטורת מעבד.
/// הדגימה כל 2 שניות; קריאת טמפרטורות (WMI) רצה ברקע כל 6 שניות כדי לא לעכב את הממשק.
/// מתחת: גרף טמפרטורות של 6 הדקות האחרונות (כחול = כרטיס מסך, כתום = מעבד).
/// </summary>
public sealed class GpuThermalGadget : GadgetBase
{
    private Ring _ring = null!;
    private TextBlock _gpuTemp = null!, _cpuTemp = null!;
    private DispatcherTimer _timer = null!;
    private GpuThermals? _sensors;
    private int _tick;
    private bool _tempBusy;
    private Sparkline _graph = null!;

    public override FrameworkElement CreateView()
    {
        var outer = new DockPanel { Margin = new Thickness(4) };
        _graph = new Sparkline(60) { Height = 44, Margin = new Thickness(0, 6, 0, 0), ToolTip = "טמפרטורות ב-6 הדקות האחרונות\nכחול: כרטיס מסך · כתום: מעבד" };
        _graph.AddSeries(Ui.Accent);
        _graph.AddSeries(Ui.Warn);
        DockPanel.SetDock(_graph, Dock.Bottom);
        outer.Children.Add(_graph);
        var root = new Grid();
        outer.Children.Add(root);
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });

        _ring = new Ring { CenterText = "—", SubText = "GPU", Width = 92, Height = 92 };
        root.Children.Add(_ring);

        var temps = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        _gpuTemp = TempRow(temps, "כרטיס מסך");
        _cpuTemp = TempRow(temps, "מעבד");
        Grid.SetColumn(temps, 1);
        root.Children.Add(temps);

        _sensors = new GpuThermals();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Sample();
        _timer.Start();
        Sample();
        return outer;
    }

    private static TextBlock TempRow(Panel parent, string label)
    {
        var s = new StackPanel { Margin = new Thickness(0, 3, 0, 3) };
        s.Children.Add(Ui.Label(label, 11.5, Ui.Subtle));
        var v = Ui.Label("—", 18, null, FontWeights.SemiBold, ltr: true);
        v.HorizontalAlignment = HorizontalAlignment.Right; // ב-RTL: צמוד לתחילת השורה
        s.Children.Add(v);
        parent.Children.Add(s);
        return v;
    }

    private void Sample()
    {
        if (Context.IsHostHidden || _sensors == null) return;
        var load = _sensors.GpuLoad();
        _ring.Value = load ?? 0;
        _ring.CenterText = load is double l ? $"{l:0}%" : "—";
        _ring.ArcBrush = load is >= 85 ? Ui.Danger : load is >= 60 ? Ui.Warn : null;

        if (_tick++ % 3 == 0 && !_tempBusy)
        {
            _tempBusy = true;
            Task.Run(() => (GpuThermals.GpuTemperature(), GpuThermals.CpuTemperature()))
                .ContinueWith(t =>
                {
                    _tempBusy = false;
                    if (t.IsFaulted) return;
                    var (gpu, cpu) = t.Result;
                    Show(_gpuTemp, gpu);
                    Show(_cpuTemp, cpu);
                    _graph.Push(0, gpu);
                    _graph.Push(1, cpu);
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    private static void Show(TextBlock tb, double? c)
    {
        tb.Text = c is double v ? $"{v:0}°C" : "לא זמין";
        tb.FontSize = c is null ? 12 : 18;
        Brush b = c switch { >= 85 => Ui.Danger, >= 70 => Ui.Warn, _ => Ui.Text };
        Ui.Paint(tb, TextBlock.ForegroundProperty, b);
    }

    public override void Dispose()
    {
        _timer?.Stop();
        _sensors?.Dispose();
        base.Dispose();
    }
}

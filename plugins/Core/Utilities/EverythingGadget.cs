using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Utilities;

/// <summary>
/// חיפוש קבצים מהיר דרך Everything (voidtools). אופציונלי: עובד רק אצל מי ש-Everything מותקן ופועל אצלו.
/// מקלידים, והתוצאות מופיעות תוך כדי הקלדה. לחיצה על תוצאה פותחת אותה, והכפתור 📂 פותח את התיקייה שלה.
/// </summary>
public sealed class EverythingGadget : GadgetBase
{
    private const string DownloadUrl = "https://www.voidtools.com/";

    private EverythingClient? _client;
    private TextBox _input = null!;
    private TextBlock _status = null!;
    private StackPanel _list = null!;
    private Button _download = null!;
    private DispatcherTimer _debounce = null!;

    public override FrameworkElement CreateView()
    {
        var root = new DockPanel { Margin = new Thickness(2) };

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var icon = Ui.Label("🔎", 14);
        icon.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(icon, Dock.Left);
        head.Children.Add(icon);
        _input = Ui.NoDrag(Ui.Input());
        _input.ToolTip = "הקלידו שם קובץ או תיקייה. אפשר גם תחביר של Everything, למשל ext:pdf";
        _input.TextChanged += (_, _) => { _debounce.Stop(); _debounce.Start(); };
        _input.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && _list.Children.Count > 0) OpenFirst(); };
        head.Children.Add(Ui.Clearable(_input));
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var statusRow = new DockPanel { Margin = new Thickness(2, 0, 2, 4) };
        _download = Ui.NoDrag(Ui.Chip("להורדת Everything"));
        _download.Click += (_, _) => Open(DownloadUrl);
        _download.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(_download, Dock.Right);
        statusRow.Children.Add(_download);
        _status = Ui.Label("", 11, Ui.Subtle);
        _status.TextWrapping = TextWrapping.Wrap;
        statusRow.Children.Add(_status);
        DockPanel.SetDock(statusRow, Dock.Top);
        root.Children.Add(statusRow);

        _list = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly });

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Search(); };

        try
        {
            _client = new EverythingClient();
            _client.ResultsReceived += Show;
        }
        catch (Exception ex)
        {
            Context.Log.Info("חלון התשובות של Everything לא נוצר: " + ex.Message);
        }
        UpdateStatus();
        return root;
    }

    public override void OnActivated() => UpdateStatus();

    private void UpdateStatus()
    {
        var running = EverythingClient.IsRunning;
        _download.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        _input.IsEnabled = running;
        if (!running)
        {
            _list.Children.Clear();
            _status.Text = "הבועה הזו עובדת עם Everything. התקינו והפעילו אותו, והחיפוש יעבוד מיד.";
        }
        else if (_input.Text.Trim().Length == 0)
        {
            _status.Text = "הקלידו כדי לחפש בכל המחשב";
        }
    }

    private void Search()
    {
        var q = _input.Text.Trim();
        if (q.Length == 0) { _list.Children.Clear(); UpdateStatus(); return; }
        if (_client is null || !_client.Query(q)) UpdateStatus();
    }

    private void Show(List<EverythingClient.Result> results, int total)
    {
        _list.Children.Clear();
        _status.Text = total == 0 ? "לא נמצאו תוצאות" : total > results.Count ? $"{total:N0} תוצאות, מוצגות {results.Count} הראשונות" : $"{total:N0} תוצאות";
        foreach (var r in results) _list.Children.Add(Row(r));
    }

    private UIElement Row(EverythingClient.Result r)
    {
        var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
        var folder = Ui.NoDrag(Ui.RoundButton("", "פתיחת התיקייה", 24, 11));
        folder.Click += (_, _) => OpenFolder(r);
        DockPanel.SetDock(folder, Dock.Right);
        row.Children.Add(folder);

        var texts = new StackPanel();
        var name = Ui.Label((r.IsFolder ? "📁 " : "📄 ") + r.Name, 12.5, null, FontWeights.SemiBold);
        texts.Children.Add(name);
        var path = Ui.Label(r.Folder, 10, Ui.Subtle, ltr: true);
        path.HorizontalAlignment = HorizontalAlignment.Right;
        path.TextTrimming = TextTrimming.CharacterEllipsis;
        texts.Children.Add(path);

        var item = new Border
        {
            Child = texts,
            Padding = new Thickness(6, 3, 6, 3),
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = r.FullPath,
        };
        item.MouseEnter += (_, _) => item.SetResourceReference(Border.BackgroundProperty, ThemeKeys.ControlFill);
        item.MouseLeave += (_, _) => item.Background = Brushes.Transparent;
        item.MouseLeftButtonUp += (_, _) => Open(r.FullPath);
        row.Children.Add(Ui.NoDrag(item));
        return row;
    }

    private void OpenFirst()
    {
        if (_list.Children[0] is DockPanel { Children.Count: > 1 } row && row.Children[1] is Border { ToolTip: string path }) Open(path);
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { _status.Text = "לא ניתן לפתוח: " + ex.Message; }
    }

    private void OpenFolder(EverythingClient.Result r)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{r.FullPath}\"") { UseShellExecute = true }); }
        catch (Exception ex) { _status.Text = "לא ניתן לפתוח את התיקייה: " + ex.Message; }
    }

    public override void Dispose()
    {
        _debounce?.Stop();
        _client?.Dispose();
        base.Dispose();
    }
}

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gadgets.Host.Localization;
using Gadgets.Host.Services;

namespace Gadgets.Host.Panel;

/// <summary>
/// חלון העדכון: מציג את הגרסה החדשה ומה חדש בה, ובלחיצה על "עדכון" מראה את התקדמות ההורדה
/// (פס התקדמות, כמה ירד מתוך כמה, מהירות וזמן משוער). בעברית ומיושר לימין, בצבעי ערכת הנושא.
/// </summary>
internal sealed class UpdateWindow : Window
{
    private readonly Updater.Info _info;
    private readonly StackPanel _ask, _progress;
    private readonly ProgressBar _bar;
    private readonly TextBlock _done, _speed, _title;
    private readonly Button _cancel;
    private System.Threading.CancellationTokenSource? _cts;

    /// <summary>תשובת המשתמש: true עדכון, false "לא עכשיו", null דילוג על הגרסה.</summary>
    public bool? Skipped { get; private set; }

    public UpdateWindow(Updater.Info info, bool manual)
    {
        _info = info;
        Title = Loc.Get("AppName");
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FlowDirection = FlowDirection.RightToLeft;
        Topmost = true;
        ShowInTaskbar = true;
        Icon = AppIcon.Image;
        SetResourceReference(BackgroundProperty, "WindowBackground");
        SetResourceReference(ForegroundProperty, "TextBrush");

        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        _title = new TextBlock { Text = Loc.Format("Update_Available", info.Version, Updater.Current), FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_title);
        if (!string.IsNullOrWhiteSpace(info.Notes))
        {
            var notes = new TextBlock { Text = info.Notes.Trim(), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
            root.Children.Add(notes);
        }

        // שלב 1: שאלה
        _ask = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        var hint = new TextBlock { Text = Loc.Get("Update_Ask"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "SubtleTextBrush");
        _ask.Children.Add(hint);
        var buttons = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        var yes = Btn(Loc.Get("Update_Now"), accent: true);
        yes.Click += async (_, _) => await Download();
        buttons.Children.Add(yes);
        var later = Btn(Loc.Get("Update_Later"));
        later.Click += (_, _) => { Skipped = false; Close(); };
        buttons.Children.Add(later);
        if (!manual)
        {
            var skip = Btn(Loc.Get("Update_Skip"));
            skip.Click += (_, _) => { Skipped = null; Close(); };
            buttons.Children.Add(skip);
        }
        _ask.Children.Add(buttons);
        root.Children.Add(_ask);

        // שלב 2: הורדה
        _progress = new StackPanel { Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed };
        _bar = new ProgressBar { Height = 10, Minimum = 0, Maximum = 1, FlowDirection = FlowDirection.LeftToRight };
        _bar.SetResourceReference(ForegroundProperty, "AccentBrush");
        _bar.SetResourceReference(BackgroundProperty, "TrackBrush");
        _bar.BorderThickness = new Thickness(0);
        _progress.Children.Add(_bar);
        _done = new TextBlock { FontSize = 13, Margin = new Thickness(0, 8, 0, 0) };
        _progress.Children.Add(_done);
        _speed = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 2, 0, 0) };
        _speed.SetResourceReference(TextBlock.ForegroundProperty, "SubtleTextBrush");
        _progress.Children.Add(_speed);
        _cancel = Btn(Loc.Get("Update_Cancel"));
        _cancel.Margin = new Thickness(0, 12, 0, 0);
        _cancel.HorizontalAlignment = HorizontalAlignment.Left; // ב-RTL: צד ימין
        _cancel.Click += (_, _) => _cts?.Cancel();
        _progress.Children.Add(_cancel);
        root.Children.Add(_progress);

        Content = root;
        Closing += (_, e) => { if (_cts != null && !_cts.IsCancellationRequested) _cts.Cancel(); };
    }

    private Button Btn(string text, bool accent = false)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 6, 14, 6), FontSize = 13 };
        if (TryFindResource("BubbleButton") is Style st) b.Style = st;
        if (accent) b.SetResourceReference(BackgroundProperty, "AccentSoftBrush");
        return b;
    }

    private static string Mb(long bytes) => $"{bytes / 1048576.0:0.0}";

    private async System.Threading.Tasks.Task Download()
    {
        Skipped = false;
        _ask.Visibility = Visibility.Collapsed;
        _progress.Visibility = Visibility.Visible;
        _title.Text = Loc.Format("Update_Downloading", _info.Version);
        _done.Text = Loc.Get("Update_Checking");
        _cts = new System.Threading.CancellationTokenSource();
        var progress = new Progress<Updater.DownloadProgress>(p =>
        {
            if (p.Total > 0)
            {
                _bar.IsIndeterminate = false;
                _bar.Value = (double)p.Received / p.Total;
                _done.Text = Loc.Format("Update_Progress", Mb(p.Received), Mb(p.Total), (int)(100.0 * p.Received / p.Total));
            }
            else
            {
                _bar.IsIndeterminate = true;
                _done.Text = Loc.Format("Update_ProgressNoTotal", Mb(p.Received));
            }
            if (p.BytesPerSecond > 0)
            {
                var speed = p.BytesPerSecond >= 1048576 ? $"{p.BytesPerSecond / 1048576:0.0} מ״ב לשנייה" : $"{p.BytesPerSecond / 1024:0} ק״ב לשנייה";
                var eta = p.Total > 0 ? Math.Max(0, (p.Total - p.Received) / p.BytesPerSecond) : -1;
                _speed.Text = eta >= 0 ? Loc.Format("Update_Speed", speed, Eta(eta)) : speed;
            }
        });
        try
        {
            var ok = await Updater.InstallAsync(_info, progress, _cts.Token, status => _done.Text = status);
            if (!ok) Close(); // הורדה בוטלה
        }
        catch (Exception ex)
        {
            Logger.Error("התקנת העדכון נכשלה", ex);
            _title.Text = Loc.Format("Update_Failed", ex.Message);
            _bar.IsIndeterminate = false;
            _speed.Text = "";
            _cancel.Content = Loc.Get("Bubble_Close");
            _cancel.Click += (_, _) => Close();
            _cts = null;
        }
    }

    private static string Eta(double seconds) =>
        seconds < 60 ? Loc.Format("Update_Seconds", (int)Math.Ceiling(seconds)) : Loc.Format("Update_Minutes", (int)Math.Ceiling(seconds / 60));
}

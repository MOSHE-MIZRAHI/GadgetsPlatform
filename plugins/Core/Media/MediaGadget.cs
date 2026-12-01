using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Windows.Media.Control;
using MediaSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace Gadgets.Plugins.Core.Media;

/// <summary>
/// נגן מדיה אוניברסלי: שולט בכל נגן שנרשם ל-GSMTC של Windows
/// (Spotify, דפדפנים, VLC, נגן המדיה ועוד). אם אין אף נגן רשום,
/// הכפתורים שולחים מקשי מדיה גלובליים כגיבוי לנגנים ישנים.
/// </summary>
public sealed class MediaGadget : GadgetBase
{
    private SessionManager? _manager;
    private List<MediaSession> _sessions = [];
    private int _index;
    private MediaSession? _current;

    private Image _art = null!;
    private Border _artBox = null!;
    private Marquee _title = null!;
    private TextBlock _subtitle = null!;
    private Button _playPause = null!;
    private Button _switch = null!;
    private TextBlock _switchCount = null!;
    private Border _progressTrack = null!;
    private Border _progressFill = null!;
    private TextBlock _time = null!;
    private DispatcherTimer _progressTimer = null!;
    private bool _disposed;

    public override FrameworkElement CreateView()
    {
        var root = new Grid { Margin = new Thickness(6, 4, 6, 2) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // --- שורה עליונה: עטיפת אלבום + טקסטים ---
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _art = new Image { Stretch = Stretch.UniformToFill };
        _artBox = new Border
        {
            Width = 54, Height = 54,
            CornerRadius = new CornerRadius(10),
            Child = Ui.Glyph(Ui.IcoMusic, 22, Ui.Subtle),
            ClipToBounds = true,
        };
        Ui.Paint(_artBox, Border.BackgroundProperty, Ui.Faint);
        top.Children.Add(_artBox);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
        Grid.SetColumn(texts, 1);
        _title = new Marquee(Ui.Label("", 13.5, weight: FontWeights.SemiBold));
        _subtitle = Ui.Label("", 11, Ui.Subtle);
        _subtitle.HorizontalAlignment = HorizontalAlignment.Stretch;
        texts.Children.Add(_title);
        texts.Children.Add(_subtitle);
        top.Children.Add(texts);
        root.Children.Add(top);

        // --- כפתורים: מופיעים רק בהתעוררות ---
        var controls = Ui.Reveal(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FlowDirection = FlowDirection.LeftToRight, // סדר הכפתורים כמו בכל נגן
            Margin = new Thickness(0, 4, 0, 0),
        });
        Grid.SetRow(controls, 1);
        var prev = Ui.RoundButton(Ui.IcoPrev, "הקודם", 30, 12);
        _playPause = Ui.RoundButton(Ui.IcoPlay, "הפעלה / השהיה", 38, 16);
        var next = Ui.RoundButton(Ui.IcoNext, "הבא", 30, 12);
        prev.Click += async (_, _) => await Command(s => s.TrySkipPreviousAsync(), Native.VK_MEDIA_PREV_TRACK);
        _playPause.Click += async (_, _) => await Command(s => s.TryTogglePlayPauseAsync(), Native.VK_MEDIA_PLAY_PAUSE);
        next.Click += async (_, _) => await Command(s => s.TrySkipNextAsync(), Native.VK_MEDIA_NEXT_TRACK);
        controls.Children.Add(prev);
        controls.Children.Add(_playPause);
        controls.Children.Add(next);

        // מעבר בין נגנים (כשיש יותר מאחד)
        _switchCount = Ui.Label("", 9, ltr: true);
        var switchContent = new StackPanel();
        switchContent.Children.Add(Ui.Glyph(Ui.IcoSwitch, 11));
        switchContent.Children.Add(_switchCount);
        _switchCount.HorizontalAlignment = HorizontalAlignment.Center;
        _switch = Ui.RoundButton(Ui.IcoSwitch, "מעבר לנגן הבא", 30);
        _switch.Content = switchContent;
        _switch.Margin = new Thickness(12, 0, 0, 0);
        _switch.Click += (_, _) => CycleSession();
        controls.Children.Add(_switch);
        root.Children.Add(controls);

        // --- התקדמות: פס דק + זמן, לחיצה על הפס מדלגת ---
        var progress = Ui.Reveal(new DockPanel { Margin = new Thickness(0, 4, 0, 2) });
        Grid.SetRow(progress, 2);
        _time = Ui.Label("", 10, Ui.Subtle, ltr: true);
        _time.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(_time, Dock.Right); // ב-RTL זה הצד השמאלי
        progress.Children.Add(_time);
        _progressFill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        _progressTrack = new Border
        {
            Height = 4, CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center, Child = _progressFill,
            FlowDirection = FlowDirection.LeftToRight, Cursor = Cursors.Hand,
        };
        Ui.Paint(_progressFill, Border.BackgroundProperty, Ui.Accent);
        Ui.Paint(_progressTrack, Border.BackgroundProperty, Ui.Faint);
        BubbleUi.SetNoDrag(_progressTrack, true);
        _progressTrack.MouseLeftButtonDown += async (_, e) => { e.Handled = true; await SeekTo(e.GetPosition(_progressTrack).X / Math.Max(1, _progressTrack.ActualWidth)); };
        progress.Children.Add(_progressTrack);
        root.Children.Add(progress);

        _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _progressTimer.Tick += (_, _) => UpdateProgress();

        ShowNothingPlaying();
        _ = InitAsync();
        return root;
    }

    private async Task InitAsync()
    {
        try
        {
            _manager = await SessionManager.RequestAsync();
            if (_disposed) return;
            _manager.SessionsChanged += (_, _) => Ui_(RefreshSessions);
            _manager.CurrentSessionChanged += (_, _) => Ui_(RefreshSessions);
            RefreshSessions();
        }
        catch (Exception ex)
        {
            Context.Log.Warn($"GSMTC לא זמין, רק מקשי מדיה יעבדו: {ex.Message}");
        }
    }

    /// <summary>אירועי GSMTC מגיעים מחוטי רקע: מעבירים לחוט הממשק.</summary>
    private void Ui_(Action a)
    {
        if (!_disposed) Context.Dispatcher.BeginInvoke(() => { if (!_disposed) a(); });
    }

    private void RefreshSessions()
    {
        if (_manager is null) return;
        var previousId = _current?.SourceAppUserModelId;
        _sessions = _manager.GetSessions().ToList();

        // מעדיפים את הנגן שכבר הוצג; אחרת את "הנוכחי" לפי Windows
        var idx = _sessions.FindIndex(s => s.SourceAppUserModelId == previousId);
        if (idx < 0)
        {
            var cur = _manager.GetCurrentSession();
            idx = cur is null ? 0 : _sessions.FindIndex(s => s.SourceAppUserModelId == cur.SourceAppUserModelId);
        }
        _index = Math.Max(0, idx);
        Attach(_sessions.Count > 0 ? _sessions[_index] : null);
    }

    private void CycleSession()
    {
        if (_sessions.Count < 2) return;
        _index = (_index + 1) % _sessions.Count;
        Attach(_sessions[_index]);
    }

    private void Attach(MediaSession? session)
    {
        if (_current != null)
        {
            _current.MediaPropertiesChanged -= OnMediaChanged;
            _current.PlaybackInfoChanged -= OnPlaybackChanged;
            _current.TimelinePropertiesChanged -= OnTimelineChanged;
        }
        _current = session;
        _switch.Visibility = _sessions.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _switchCount.Text = $"{_index + 1}/{_sessions.Count}";

        if (session is null) { ShowNothingPlaying(); return; }
        session.MediaPropertiesChanged += OnMediaChanged;
        session.PlaybackInfoChanged += OnPlaybackChanged;
        session.TimelinePropertiesChanged += OnTimelineChanged;
        _ = LoadMediaAsync(session);
        UpdatePlayback();
        UpdateProgress();
    }

    private void OnMediaChanged(MediaSession s, MediaPropertiesChangedEventArgs e) => Ui_(() => { if (s == _current) _ = LoadMediaAsync(s); });
    private void OnPlaybackChanged(MediaSession s, PlaybackInfoChangedEventArgs e) => Ui_(UpdatePlayback);
    private void OnTimelineChanged(MediaSession s, TimelinePropertiesChangedEventArgs e) => Ui_(UpdateProgress);

    private async Task LoadMediaAsync(MediaSession session)
    {
        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            if (_disposed || session != _current) return;
            var app = FriendlyAppName(session.SourceAppUserModelId);
            _title.Text = string.IsNullOrWhiteSpace(props.Title) ? app : props.Title;
            _subtitle.Text = string.IsNullOrWhiteSpace(props.Artist) ? app : $"{props.Artist} · {app}";
            _art.Source = props.Thumbnail is null ? null : await LoadThumbnailAsync(props.Thumbnail);
            if (_disposed || session != _current) return;
            _artBox.Child = _art.Source is null ? Ui.Glyph(Ui.IcoMusic, 22, Ui.Subtle) : _art;
        }
        catch (Exception ex)
        {
            Context.Log.Warn($"קריאת פרטי השיר נכשלה: {ex.Message}");
        }
    }

    private static async Task<BitmapImage?> LoadThumbnailAsync(Windows.Storage.Streams.IRandomAccessStreamReference reference)
    {
        try
        {
            using var stream = await reference.OpenReadAsync();
            using var net = stream.AsStreamForRead();
            var ms = new MemoryStream();
            await net.CopyToAsync(ms);
            ms.Position = 0;
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = 120; // מספיק לבועה, חוסך זיכרון
            img.StreamSource = ms;
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch { return null; }
    }

    private void UpdatePlayback()
    {
        var playing = _current?.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        ((TextBlock)_playPause.Content).Text = playing ? Ui.IcoPause : Ui.IcoPlay;
        if (playing && Context.IsActive) _progressTimer.Start(); else _progressTimer.Stop();
        UpdateProgress();
    }

    /// <summary>
    /// מיקום מוערך: Windows מעדכן את המיקום רק מדי פעם, לכן מוסיפים את הזמן שעבר מאז העדכון האחרון.
    /// </summary>
    private (TimeSpan pos, TimeSpan len)? Timeline()
    {
        if (_current is null) return null;
        var t = _current.GetTimelineProperties();
        var len = t.EndTime - t.StartTime;
        if (len <= TimeSpan.Zero) return null;
        var pos = t.Position - t.StartTime;
        var info = _current.GetPlaybackInfo();
        if (info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && t.LastUpdatedTime.Year > 2000)
            pos += (DateTimeOffset.Now - t.LastUpdatedTime) * (info.PlaybackRate ?? 1.0);
        if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;
        if (pos > len) pos = len;
        return (pos, len);
    }

    private void UpdateProgress()
    {
        var tl = Timeline();
        if (tl is null)
        {
            _progressFill.Width = 0;
            _time.Text = "";
            return;
        }
        var (pos, len) = tl.Value;
        _progressFill.Width = _progressTrack.ActualWidth * pos.TotalSeconds / len.TotalSeconds;
        _time.Text = $"{Fmt(pos)} / {Fmt(len)}";
    }

    private static string Fmt(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private async Task SeekTo(double fraction)
    {
        var tl = Timeline();
        if (_current is null || tl is null) return;
        var target = TimeSpan.FromSeconds(tl.Value.len.TotalSeconds * Math.Clamp(fraction, 0, 1));
        var start = _current.GetTimelineProperties().StartTime;
        try { await _current.TryChangePlaybackPositionAsync((start + target).Ticks); }
        catch (Exception ex) { Context.Log.Warn($"דילוג נכשל: {ex.Message}"); }
    }

    /// <summary>פקודה לנגן הנוכחי, או מקש מדיה גלובלי אם אין נגן רשום או שהפקודה נכשלה.</summary>
    private async Task Command(Func<MediaSession, Windows.Foundation.IAsyncOperation<bool>> action, byte fallbackKey)
    {
        var ok = false;
        if (_current != null)
        {
            try { ok = await action(_current); }
            catch { ok = false; }
        }
        if (!ok) Native.SendMediaKey(fallbackKey);
    }

    private void ShowNothingPlaying()
    {
        _title.Text = "אין מדיה פעילה";
        _subtitle.Text = "הכפתורים ישלחו מקשי מדיה";
        _art.Source = null;
        _artBox.Child = Ui.Glyph(Ui.IcoMusic, 22, Ui.Subtle);
        ((TextBlock)_playPause.Content).Text = Ui.IcoPlay;
        _progressFill.Width = 0;
        _time.Text = "";
        _switch.Visibility = Visibility.Collapsed;
    }

    /// <summary>שם ידידותי למקור (AUMID) כמו "Spotify.exe" או "MSEdge".</summary>
    private static string FriendlyAppName(string aumid)
    {
        var a = aumid.ToLowerInvariant();
        if (a.Contains("spotify")) return "Spotify";
        if (a.Contains("chrome")) return "Chrome";
        if (a.Contains("msedge")) return "Edge";
        if (a.Contains("firefox") || a.Contains("308046b0af4a39cb")) return "Firefox";
        if (a.Contains("vlc")) return "VLC";
        if (a.Contains("zunemusic") || a.Contains("mediaplayer")) return "נגן המדיה";
        var name = aumid.Split('!', '\\').Last();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    public override void OnActivated()
    {
        UpdateProgress();
        if (_current?.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            _progressTimer.Start();
    }

    // הפס מוסתר במנוחה, אז לא צריך לעדכן אותו
    public override void OnDeactivated() => _progressTimer.Stop();

    public override void Dispose()
    {
        _disposed = true;
        _progressTimer?.Stop();
        if (_current != null)
        {
            _current.MediaPropertiesChanged -= OnMediaChanged;
            _current.PlaybackInfoChanged -= OnPlaybackChanged;
            _current.TimelinePropertiesChanged -= OnTimelineChanged;
            _current = null;
        }
        base.Dispose();
    }
}

using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Media.Control;

namespace Gadgets.Host.Services;

/// <summary>
/// עוקב אחרי מצב המחשב בשביל חוקי ההקשר של הבועות: האם מתנגנת מדיה, האם הסוללה חלשה,
/// והאם "נא לא להפריע" (Focus Assist) של Windows פעיל. בדיקה כל 3 שניות, והודעה רק כשמשהו השתנה.
/// </summary>
internal sealed class ContextWatcher : IDisposable
{
    private readonly DispatcherTimer _timer;
    private GlobalSystemMediaTransportControlsSessionManager? _media;
    private bool _mediaRequested, _busy;

    public bool MediaPlaying { get; private set; }
    public bool LowBattery { get; private set; }
    public bool DoNotDisturb { get; private set; }

    /// <summary>נורה כשאחד המצבים השתנה.</summary>
    public event Action? Changed;

    public ContextWatcher()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += async (_, _) => await PollAsync();
        _timer.Start();
        _ = PollAsync();
    }

    private async Task PollAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var media = await IsMediaPlayingAsync();
            var battery = IsBatteryLow();
            var dnd = IsFocusAssistOn();
            if (media == MediaPlaying && battery == LowBattery && dnd == DoNotDisturb) return;
            (MediaPlaying, LowBattery, DoNotDisturb) = (media, battery, dnd);
            Changed?.Invoke();
        }
        catch (Exception ex) { Logger.Warn("בדיקת מצב המחשב נכשלה: " + ex.Message); }
        finally { _busy = false; }
    }

    private async Task<bool> IsMediaPlayingAsync()
    {
        try
        {
            if (!_mediaRequested) { _mediaRequested = true; _media = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
            if (_media is null) return false;
            foreach (var s in _media.GetSessions())
                if (s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) return true;
        }
        catch { /* אין גישה לבקרי המדיה במחשב הזה */ }
        return false;
    }

    private static bool IsBatteryLow()
    {
        var p = System.Windows.Forms.SystemInformation.PowerStatus;
        if (p.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)) return false;
        return p.PowerLineStatus != System.Windows.Forms.PowerLineStatus.Online && p.BatteryLifePercent < 0.2f;
    }

    // "נא לא להפריע" נשמר במצב WNF פנימי של Windows (אותו מצב שמשמש את מרכז ההודעות): 0 = כבוי, 1 = עדיפות בלבד, 2 = התראות בלבד
    private const ulong WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED = 0x0D83063EA3BF1C75;

    [DllImport("ntdll.dll")]
    private static extern int NtQueryWnfStateData(ref ulong stateName, IntPtr typeId, IntPtr explicitScope, out uint changeStamp, out int buffer, ref uint bufferSize);

    private static bool IsFocusAssistOn()
    {
        try
        {
            var name = WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED;
            uint size = sizeof(int);
            return NtQueryWnfStateData(ref name, IntPtr.Zero, IntPtr.Zero, out _, out var value, ref size) == 0 && size >= sizeof(int) && value != 0;
        }
        catch { return false; }
    }

    public void Dispose() => _timer.Stop();
}

using System;
using System.Windows.Threading;
using static Gadgets.Host.Interop.NativeMethods;

namespace Gadgets.Host.Interop;

/// <summary>
/// בודק כל שתי שניות אם אפליקציה רצה במסך מלא (משחק, מצגת, וידאו).
/// משתמש ב-SHQueryUserNotificationState, אותו מנגנון שבו Windows משתיק התראות.
/// </summary>
internal sealed class FullscreenDetector : IDisposable
{
    private readonly DispatcherTimer _timer;
    public bool IsFullscreen { get; private set; }
    public event Action<bool>? Changed;

    public FullscreenDetector()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Check();
    }

    public void Start() => _timer.Start();
    public void Stop() => _timer.Stop();

    private void Check()
    {
        bool now = false;
        try
        {
            if (SHQueryUserNotificationState(out var state) == 0)
                now = state is QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;
        }
        catch { /* API לא זמין: מתנהגים כאילו אין מסך מלא */ }

        if (now == IsFullscreen) return;
        IsFullscreen = now;
        Changed?.Invoke(now);
    }

    public void Dispose() => _timer.Stop();
}

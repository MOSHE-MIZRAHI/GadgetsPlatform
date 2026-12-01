using System;
using System.Windows.Threading;
using Gadgets.Host.Interop;
using Gadgets.Sdk.Services;

namespace Gadgets.Host.Services;

/// <summary>
/// דוגם מעבד וזיכרון פעם בשנייה עבור כל הגאדג'טים יחד.
/// הדגימה פועלת רק כשיש לפחות מנוי אחד, כדי לא לבזבז משאבים.
/// </summary>
internal sealed class SystemInfoService : ISystemInfoService
{
    private readonly DispatcherTimer _timer;
    private ulong _prevIdle, _prevKernel, _prevUser;
    private EventHandler? _updated;

    private CpuSpeedSampler? _speed;
    private int _speedRequests;

    public double CpuUsagePercent { get; private set; }
    public MemoryStatus Memory { get; private set; }
    public double? CpuSpeedGhz { get; private set; }

    public void TrackCpuSpeed(bool enabled)
    {
        _speedRequests = Math.Max(0, _speedRequests + (enabled ? 1 : -1));
        if (_speedRequests > 0 && _speed is null)
        {
            try { _speed = new CpuSpeedSampler(); }
            catch (Exception ex) { Logger.Warn($"מדידת מהירות מעבד לא זמינה: {ex.Message}"); }
        }
        else if (_speedRequests == 0 && _speed != null)
        {
            // אף גאדג'ט לא צריך את המהירות: משחררים את השאילתה כדי לא לבזבז משאבים
            _speed.Dispose();
            _speed = null;
            CpuSpeedGhz = null;
        }
    }

    public SystemInfoService()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Sample();
        Sample(); // דגימה ראשונה כדי שיהיו ערכים מיידית
    }

    public event EventHandler? Updated
    {
        add
        {
            _updated += value;
            if (!_timer.IsEnabled) _timer.Start();
        }
        remove
        {
            _updated -= value;
            if (_updated is null) _timer.Stop();
        }
    }

    private void Sample()
    {
        // מעבד: ההפרש בזמני idle/kernel/user מאז הדגימה הקודמת. זמן kernel כולל את זמן ה-idle.
        if (NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong i = idle.Value, k = kernel.Value, u = user.Value;
            ulong dIdle = i - _prevIdle, dTotal = (k - _prevKernel) + (u - _prevUser);
            if (_prevKernel != 0 && dTotal > 0)
                CpuUsagePercent = Math.Clamp(100.0 * (dTotal - dIdle) / dTotal, 0, 100);
            _prevIdle = i; _prevKernel = k; _prevUser = u;
        }

        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        if (NativeMethods.GlobalMemoryStatusEx(ref mem))
            Memory = new MemoryStatus(mem.ullTotalPhys, mem.ullAvailPhys);

        if (_speed != null)
        {
            try { CpuSpeedGhz = _speed.Sample(); }
            catch { CpuSpeedGhz = null; }
        }

        // כל מנוי בנפרד: תוסף שקורס לא מונע עדכון מהאחרים, והשגיאה מנותבת לבועה שלו
        if (_updated is null) return;
        foreach (var d in _updated.GetInvocationList())
        {
            try { ((EventHandler)d)(this, EventArgs.Empty); }
            catch (Exception ex) { PluginErrors.Report(ex); }
        }
    }
}

/// <summary>
/// נקודה מרכזית לדיווח על חריגות שמקורן בתוספים. מנהל הבועות מזהה לפי מחסנית הקריאות
/// לאיזה תוסף שייכת החריגה ומציג הודעת שגיאה בתוך הבועה שלו בלבד.
/// </summary>
public static class PluginErrors
{
    public static event Action<Exception>? Raised;

    public static void Report(Exception ex)
    {
        if (Raised is null) Logger.Error("חריגה בתוסף", ex);
        else Raised(ex);
    }
}

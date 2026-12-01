using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Gadgets.Host.Interop;

/// <summary>
/// מודד את מהירות המעבד הנוכחית באותה שיטה כמו מנהל המשימות:
/// מהירות הבסיס (מהרישום) כפול המונה "% Processor Performance" (שעולה מעל 100% ב-Turbo).
/// משתמש ב-PDH ישירות: שאילתה אחת קלה לשנייה, בלי ספריות נוספות.
/// </summary>
internal sealed class CpuSpeedSampler : IDisposable
{
    private const uint PDH_FMT_DOUBLE = 0x00000200;

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE_DOUBLE
    {
        public uint CStatus;
        public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out PDH_FMT_COUNTERVALUE_DOUBLE value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    private IntPtr _query;
    private IntPtr _counter;
    private readonly double _baseMhz;
    private readonly bool _isPercent;

    public bool IsAvailable => _query != IntPtr.Zero && _baseMhz > 0;

    public CpuSpeedSampler()
    {
        _baseMhz = ReadBaseMhz();
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) { _query = IntPtr.Zero; return; }

        // עדיפות למונה האחוזים (כולל Turbo). אם חסר, מהירות ללא Turbo.
        if (PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out _counter) == 0)
            _isPercent = true;
        else if (PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\Processor Frequency", IntPtr.Zero, out _counter) != 0)
        {
            Dispose();
            return;
        }
        PdhCollectQueryData(_query); // דגימה ראשונה; מונה אחוזים צריך שתי דגימות
    }

    /// <summary>דוגם ומחזיר את המהירות ב-GHz, או null אם הדגימה נכשלה.</summary>
    public double? Sample()
    {
        if (_query == IntPtr.Zero) return null;
        if (PdhCollectQueryData(_query) != 0) return null;
        if (PdhGetFormattedCounterValue(_counter, PDH_FMT_DOUBLE, IntPtr.Zero, out var v) != 0) return null;
        if (_isPercent)
            return _baseMhz > 0 ? _baseMhz * v.Value / 100.0 / 1000.0 : null;
        return v.Value / 1000.0;
    }

    private static double ReadBaseMhz()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return key?.GetValue("~MHz") is int mhz ? mhz : 0;
        }
        catch { return 0; }
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }
}

using System.Management;
using System.Runtime.InteropServices;

namespace Gadgets.Plugins.Core.Monitor;

/// <summary>
/// קריאת עומס כרטיס מסך (מוני הביצועים של Windows, כמו במנהל המשימות),
/// טמפרטורת כרטיס מסך (D3DKMT, אותו מקור שמנהל המשימות מציג; דורש מנהל התקן WDDM 2.4 ומעלה)
/// וטמפרטורת מעבד (אזורי חום ACPI דרך WMI; בחלק מהמחשבים לא מדווח או מדווח ערך קבוע).
/// </summary>
internal sealed class GpuThermals : IDisposable
{
    // ---------- עומס GPU (PDH) ----------
    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE_DOUBLE { public uint CStatus; public double Value; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PDH_FMT_COUNTERVALUE_ITEM_DOUBLE { public IntPtr Name; public PDH_FMT_COUNTERVALUE_DOUBLE Value; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQuery(string? src, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr items);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    private const uint PDH_FMT_DOUBLE = 0x00000200, PDH_FMT_NOCAP100 = 0x00008000;
    private const uint PDH_MORE_DATA = 0x800007D2;

    private IntPtr _query, _counter;

    // ---------- טמפרטורת GPU (D3DKMT) ----------
    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_ADAPTERINFO { public uint hAdapter; public long AdapterLuid; public uint NumOfSources; public int bPrecisePresentRegionsPreferred; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_ENUMADAPTERS2 { public uint NumAdapters; public IntPtr pAdapters; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_QUERYADAPTERINFO { public uint hAdapter; public int Type; public IntPtr pPrivateDriverData; public uint PrivateDriverDataSize; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_CLOSEADAPTER { public uint hAdapter; }

    [DllImport("gdi32.dll")] private static extern int D3DKMTEnumAdapters2(ref D3DKMT_ENUMADAPTERS2 args);
    [DllImport("gdi32.dll")] private static extern int D3DKMTQueryAdapterInfo(ref D3DKMT_QUERYADAPTERINFO args);
    [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(ref D3DKMT_CLOSEADAPTER args);
    private const int KMTQAITYPE_ADAPTERPERFDATA = 62;
    private const int PerfDataSize = 64, TemperatureOffset = 56; // D3DKMT_ADAPTER_PERFDATA.Temperature (עשיריות מעלה)

    public GpuThermals()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) { _query = IntPtr.Zero; return; }
            // כל מנועי התלת-ממד של כל התהליכים; Windows מרחיב את ה-* מחדש בכל דגימה
            if (PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _counter) != 0)
                _counter = IntPtr.Zero;
            PdhCollectQueryData(_query);
        }
        catch (Exception) { _query = IntPtr.Zero; }
    }

    /// <summary>עומס GPU באחוזים, או null אם לא זמין.</summary>
    public double? GpuLoad()
    {
        if (_query == IntPtr.Zero || _counter == IntPtr.Zero) return null;
        if (PdhCollectQueryData(_query) != 0) return null;
        uint size = 0;
        var rc = PdhGetFormattedCounterArray(_counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out var count, IntPtr.Zero);
        if (rc != PDH_MORE_DATA || size == 0) return count == 0 ? 0 : null;
        var buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out count, buf) != 0) return null;
            // סכום לפי כרטיס (luid_...), ומחזירים את הכרטיס העמוס ביותר
            var perAdapter = new Dictionary<string, double>();
            var itemSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM_DOUBLE>();
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM_DOUBLE>(buf + i * itemSize);
                if (item.Value.CStatus != 0) continue;
                var name = Marshal.PtrToStringUni(item.Name) ?? "";
                var luidStart = name.IndexOf("luid_", StringComparison.Ordinal);
                var key = luidStart >= 0 && name.Length >= luidStart + 27 ? name.Substring(luidStart, 27) : "gpu";
                perAdapter[key] = perAdapter.GetValueOrDefault(key) + item.Value.Value;
            }
            return perAdapter.Count == 0 ? 0 : Math.Clamp(perAdapter.Values.Max(), 0, 100);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    /// <summary>טמפרטורת ה-GPU החם ביותר במעלות, או null.</summary>
    public static double? GpuTemperature()
    {
        try
        {
            var e = new D3DKMT_ENUMADAPTERS2();
            if (D3DKMTEnumAdapters2(ref e) != 0 || e.NumAdapters == 0) return null;
            var infoSize = Marshal.SizeOf<D3DKMT_ADAPTERINFO>();
            e.pAdapters = Marshal.AllocHGlobal(infoSize * (int)e.NumAdapters);
            var perf = Marshal.AllocHGlobal(PerfDataSize);
            try
            {
                if (D3DKMTEnumAdapters2(ref e) != 0) return null;
                double? best = null;
                for (var i = 0; i < e.NumAdapters; i++)
                {
                    var info = Marshal.PtrToStructure<D3DKMT_ADAPTERINFO>(e.pAdapters + i * infoSize);
                    for (var b = 0; b < PerfDataSize; b++) Marshal.WriteByte(perf, b, 0); // PhysicalAdapterIndex = 0
                    var q = new D3DKMT_QUERYADAPTERINFO { hAdapter = info.hAdapter, Type = KMTQAITYPE_ADAPTERPERFDATA, pPrivateDriverData = perf, PrivateDriverDataSize = PerfDataSize };
                    if (D3DKMTQueryAdapterInfo(ref q) == 0)
                    {
                        var deci = (uint)Marshal.ReadInt32(perf, TemperatureOffset);
                        var c = deci / 10.0;
                        if (c is > 5 and < 130) best = Math.Max(best ?? 0, c);
                    }
                    var close = new D3DKMT_CLOSEADAPTER { hAdapter = info.hAdapter };
                    D3DKMTCloseAdapter(ref close);
                }
                return best;
            }
            finally
            {
                Marshal.FreeHGlobal(e.pAdapters);
                Marshal.FreeHGlobal(perf);
            }
        }
        catch (Exception) { return null; }
    }

    /// <summary>טמפרטורת המעבד (אזור החום החם ביותר) במעלות, או null. איטי יחסית: לקרוא מחוט רקע.</summary>
    public static double? CpuTemperature()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2",
                "SELECT HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            double? best = null;
            foreach (ManagementBaseObject o in searcher.Get())
            {
                using (o)
                {
                    if (o["HighPrecisionTemperature"] is not { } raw) continue;
                    var c = Convert.ToDouble(raw) / 10.0 - 273.15; // עשיריות קלווין
                    if (c is > 5 and < 125) best = Math.Max(best ?? 0, c);
                }
            }
            return best;
        }
        catch (Exception) { return null; }
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }
}

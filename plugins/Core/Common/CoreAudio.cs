using System.Runtime.InteropServices;

namespace Gadgets.Plugins.Core.Common;

/// <summary>
/// גישה ל-Core Audio של Windows (התקני שמע, עוצמה, השתקה, התקן ברירת מחדל).
/// ממשקי COM מוצהרים ידנית כדי לא להוסיף ספריות חיצוניות.
/// כל הקריאות צריכות להגיע מחוט הממשק (STA).
/// </summary>
internal static class CoreAudio
{
    public enum Flow { Render = 0, Capture = 1 }

    private enum ERole { Console = 0, Multimedia = 1, Communications = 2 }

    private const uint DEVICE_STATE_ACTIVE = 0x1;
    private const int CLSCTX_ALL = 0x17;

    private static readonly Guid IID_IAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");
    private static PROPERTYKEY PKEY_FriendlyName = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
    private static PROPERTYKEY PKEY_FormFactor = new(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

    /// <summary>התקן שמע.</summary>
    public sealed record Device(string Id, string Name, bool IsHeadphones);

    // ===================== API ציבורי =====================

    public static List<Device> ListDevices(Flow flow)
    {
        var list = new List<Device>();
        var e = CreateEnumerator();
        try
        {
            if (e.EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE, out var col) != 0) return list;
            col.GetCount(out var n);
            for (uint i = 0; i < n; i++)
            {
                if (col.Item(i, out var dev) != 0) continue;
                try { list.Add(Describe(dev)); }
                finally { Marshal.ReleaseComObject(dev); }
            }
            Marshal.ReleaseComObject(col);
        }
        finally { Marshal.ReleaseComObject(e); }
        return list;
    }

    public static Device? GetDefault(Flow flow)
    {
        var e = CreateEnumerator();
        try
        {
            if (e.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out var dev) != 0) return null;
            try { return Describe(dev); }
            finally { Marshal.ReleaseComObject(dev); }
        }
        finally { Marshal.ReleaseComObject(e); }
    }

    /// <summary>קובע התקן ברירת מחדל לכל התפקידים (ממשק לא מתועד שבו משתמש גם לוח הבקרה של Windows).</summary>
    public static bool SetDefault(string deviceId)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        try
        {
            var ok = true;
            foreach (var role in new[] { ERole.Console, ERole.Multimedia, ERole.Communications })
                ok &= policy.SetDefaultEndpoint(deviceId, role) == 0;
            return ok;
        }
        finally { Marshal.ReleaseComObject(policy); }
    }

    /// <summary>עוצמת ההתקן ברירת המחדל, 0–1. null אם אין התקן.</summary>
    public static float? GetVolume(Flow flow) => WithVolume(flow, v => v.GetMasterVolumeLevelScalar(out var l) == 0 ? l : (float?)null);

    public static void SetVolume(Flow flow, float level)
    {
        var ctx = Guid.Empty;
        WithVolume(flow, v => v.SetMasterVolumeLevelScalar(Math.Clamp(level, 0f, 1f), ref ctx));
    }

    public static bool? GetMute(Flow flow) => WithVolume(flow, v => v.GetMute(out var m) == 0 ? m : (bool?)null);

    public static void SetMute(Flow flow, bool mute)
    {
        var ctx = Guid.Empty;
        WithVolume(flow, v => v.SetMute(mute, ref ctx));
    }

    /// <summary>עוצמת ערוץ אחד (0 = שמאל, 1 = ימין) של התקן ברירת המחדל. null אם אין ערוץ כזה.</summary>
    public static float? GetChannel(Flow flow, uint channel) =>
        WithVolume(flow, v => v.GetChannelCount(out var n) == 0 && channel < n && v.GetChannelVolumeLevelScalar(channel, out var l) == 0 ? l : (float?)null);

    public static void SetChannel(Flow flow, uint channel, float level)
    {
        var ctx = Guid.Empty;
        WithVolume(flow, v => v.GetChannelCount(out var n) == 0 && channel < n ? v.SetChannelVolumeLevelScalar(channel, Math.Clamp(level, 0f, 1f), ref ctx) : -1);
    }

    // ===================== פנימי =====================

    private static IMMDeviceEnumerator CreateEnumerator() => (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();

    private static T? WithVolume<T>(Flow flow, Func<IAudioEndpointVolume, T> action)
    {
        var e = CreateEnumerator();
        try
        {
            if (e.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out var dev) != 0) return default;
            try
            {
                var iid = IID_IAudioEndpointVolume;
                if (dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var obj) != 0) return default;
                var vol = (IAudioEndpointVolume)obj;
                try { return action(vol); }
                finally { Marshal.ReleaseComObject(vol); }
            }
            finally { Marshal.ReleaseComObject(dev); }
        }
        finally { Marshal.ReleaseComObject(e); }
    }

    private static Device Describe(IMMDevice dev)
    {
        dev.GetId(out var id);
        string name = id;
        bool headphones = false;
        if (dev.OpenPropertyStore(0 /* STGM_READ */, out var store) == 0)
        {
            try
            {
                name = ReadString(store, ref PKEY_FriendlyName) ?? id;
                var ff = ReadUInt(store, ref PKEY_FormFactor);
                headphones = ff is 3 /* Headphones */ or 5 /* Headset */;
            }
            finally { Marshal.ReleaseComObject(store); }
        }
        return new Device(id, name, headphones);
    }

    private static string? ReadString(IPropertyStore store, ref PROPERTYKEY key)
    {
        if (store.GetValue(ref key, out var pv) != 0) return null;
        try { return pv.vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(pv.pointerValue) : null; }
        finally { PropVariantClear(ref pv); }
    }

    private static uint? ReadUInt(IPropertyStore store, ref PROPERTYKEY key)
    {
        if (store.GetValue(ref key, out var pv) != 0) return null;
        try { return pv.vt is 19 /* VT_UI4 */ or 3 /* VT_I4 */ ? pv.uintValue : null; }
        finally { PropVariantClear(ref pv); }
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT pv);

    // ===================== הצהרות COM =====================

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPERTYKEY(Guid fmtid, uint pid)
    {
        public Guid fmtid = fmtid;
        public uint pid = pid;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PROPVARIANT
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointerValue;
        [FieldOffset(8)] public uint uintValue;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorCom { }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(Flow dataFlow, uint stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(Flow dataFlow, ERole role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    /// <summary>ממשק לא מתועד לקביעת התקן ברירת מחדל (Windows 7 ומעלה). רק SetDefaultEndpoint בשימוש.</summary>
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetPropertyValue(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
        [PreserveSig] int SetEndpointVisibility(IntPtr a, int b);
    }
}

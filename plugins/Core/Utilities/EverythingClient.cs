using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;

namespace Gadgets.Plugins.Core.Utilities;

/// <summary>
/// חיבור לתוכנת Everything (voidtools) דרך ממשק ה-IPC הרשמי שלה (WM_COPYDATA), בלי DLL חיצוני.
/// עובד רק כש-Everything מותקן ופועל ברקע. השאילתה נשלחת לחלון של Everything,
/// והתוצאות חוזרות בהודעה לחלון ההודעות הנסתר שלנו.
/// </summary>
internal sealed class EverythingClient : IDisposable
{
    private const string EverythingWindowClass = "EVERYTHING_TASKBAR_NOTIFICATION";
    private const int WM_COPYDATA = 0x004A;
    private const int COPYDATA_QUERYW = 2;      // EVERYTHING_IPC_COPYDATAQUERYW
    private const uint IPC_FOLDER = 1;          // EVERYTHING_IPC_FOLDER
    private const uint MSGFLT_ALLOW = 1;

    public sealed record Result(string Name, string Folder, bool IsFolder)
    {
        public string FullPath => Folder.Length == 0 ? Name : System.IO.Path.Combine(Folder, Name);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref COPYDATASTRUCT lParam);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint message, uint action, IntPtr changeInfo);

    private readonly HwndSource _window;
    private uint _lastId = 0x4744; // מזהה תשובה; עולה בכל שאילתה כדי להתעלם מתשובות ישנות

    /// <summary>נורה כשמגיעות תוצאות לשאילתה האחרונה.</summary>
    public event Action<List<Result>, int>? ResultsReceived;

    public EverythingClient()
    {
        // חלון הודעות בלבד (HWND_MESSAGE): לא נראה ולא מופיע בשום מקום
        _window = new HwndSource(new HwndSourceParameters("GadgetsEverythingReply") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        _window.AddHook(WndProc);
        // מאפשר תשובה גם כש-Everything רץ כמנהל
        try { ChangeWindowMessageFilterEx(_window.Handle, WM_COPYDATA, MSGFLT_ALLOW, IntPtr.Zero); } catch { }
    }

    /// <summary>האם Everything פועל כרגע.</summary>
    public static bool IsRunning => FindWindow(EverythingWindowClass, null) != IntPtr.Zero;

    /// <summary>שולח שאילתה. מחזיר false אם Everything לא פועל.</summary>
    public bool Query(string text, int maxResults = 40)
    {
        var target = FindWindow(EverythingWindowClass, null);
        if (target == IntPtr.Zero) return false;

        _lastId++;
        // EVERYTHING_IPC_QUERYW: reply_hwnd, reply_copydata_message, search_flags, offset, max_results, search_string (מסתיים באפס)
        var str = Encoding.Unicode.GetBytes(text + "\0");
        var data = new byte[20 + str.Length];
        BitConverter.GetBytes((uint)_window.Handle.ToInt64()).CopyTo(data, 0);
        BitConverter.GetBytes(_lastId).CopyTo(data, 4);
        BitConverter.GetBytes(0u).CopyTo(data, 8);
        BitConverter.GetBytes(0u).CopyTo(data, 12);
        BitConverter.GetBytes((uint)maxResults).CopyTo(data, 16);
        str.CopyTo(data, 20);

        var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var cds = new COPYDATASTRUCT { dwData = new IntPtr(COPYDATA_QUERYW), cbData = data.Length, lpData = handle.AddrOfPinnedObject() };
            return SendMessage(target, WM_COPYDATA, _window.Handle, ref cds) != IntPtr.Zero;
        }
        finally { handle.Free(); }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_COPYDATA) return IntPtr.Zero;
        var cds = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
        if ((uint)cds.dwData.ToInt64() != _lastId || cds.cbData < 28) return IntPtr.Zero; // תשובה ישנה או לא שלנו
        handled = true;
        var bytes = new byte[cds.cbData];
        Marshal.Copy(cds.lpData, bytes, 0, cds.cbData);
        try
        {
            ResultsReceived?.Invoke(Parse(bytes, out var total), total);
        }
        catch { /* תשובה פגומה: מתעלמים */ }
        return new IntPtr(1);
    }

    /// <summary>EVERYTHING_IPC_LISTW: 7 שדות DWORD ואחריהם פריטים של (flags, filename_offset, path_offset).</summary>
    private static List<Result> Parse(byte[] b, out int total)
    {
        total = (int)BitConverter.ToUInt32(b, 8);       // totitems
        var count = (int)BitConverter.ToUInt32(b, 20);  // numitems
        var list = new List<Result>(count);
        for (var i = 0; i < count; i++)
        {
            var at = 28 + i * 12;
            if (at + 12 > b.Length) break;
            var flags = BitConverter.ToUInt32(b, at);
            var name = ReadString(b, (int)BitConverter.ToUInt32(b, at + 4));
            var path = ReadString(b, (int)BitConverter.ToUInt32(b, at + 8));
            list.Add(new Result(name, path, (flags & IPC_FOLDER) != 0));
        }
        return list;
    }

    private static string ReadString(byte[] b, int offset)
    {
        if (offset <= 0 || offset >= b.Length) return "";
        var end = offset;
        while (end + 1 < b.Length && (b[end] != 0 || b[end + 1] != 0)) end += 2;
        return Encoding.Unicode.GetString(b, offset, end - offset);
    }

    public void Dispose() => _window.Dispose();
}

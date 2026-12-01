using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Gadgets.Plugins.Core.Common;

/// <summary>
/// קיצורי מקלדת גלובליים לתוסף, והדבקה לחלון הפעיל (Ctrl+V מדומה).
/// לפני ההדבקה מחכים שהמשתמש ישחרר את מקשי הקיצור, אחרת החלון היה מקבל Ctrl+Alt+V.
/// </summary>
internal sealed class GlobalHotkeys : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    private const int WM_HOTKEY = 0x0312;
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;

    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = [];

    public GlobalHotkeys()
    {
        _source = new HwndSource(new HwndSourceParameters("GadgetsPluginHotkeys") { Width = 0, Height = 0, WindowStyle = 0 });
        _source.AddHook(WndProc);
    }

    /// <summary>רושם קיצור. מחזיר false אם הוא תפוס.</summary>
    public bool Register(int id, uint mods, uint vk, Action handler)
    {
        Unregister(id);
        if (!RegisterHotKey(_source.Handle, id, mods | MOD_NOREPEAT, vk)) return false;
        _handlers[id] = handler;
        return true;
    }

    public void Unregister(int id)
    {
        if (_handlers.Remove(id)) UnregisterHotKey(_source.Handle, id);
    }

    public void UnregisterAll()
    {
        foreach (var id in _handlers.Keys.ToList()) Unregister(id);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _handlers.TryGetValue(wParam.ToInt32(), out var h))
        {
            handled = true;
            h();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}

internal static class PasteHelper
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    // INPUT ב-x64: 4 בתים type, ריפוד, ואיחוד של 32 בתים (המבנה הגדול בו הוא MOUSEINPUT) = 40
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_V = 0x56;
    private const uint KEYEVENTF_KEYUP = 0x2;

    private static bool AnyModifierDown() =>
        new[] { VK_SHIFT, VK_CONTROL, VK_MENU, VK_LWIN, VK_RWIN }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0);

    /// <summary>מחכה (עד שנייה) לשחרור מקשי הבקרה ואז שולח Ctrl+V לחלון הפעיל.</summary>
    public static void PasteWhenReleased(Dispatcher dispatcher)
    {
        var started = DateTime.UtcNow;
        var timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            if (AnyModifierDown() && DateTime.UtcNow - started < TimeSpan.FromSeconds(1)) return;
            timer.Stop();
            SendCtrlV();
        };
        timer.Start();
    }

    private static void SendCtrlV()
    {
        INPUT Key(int vk, bool up) => new() { type = 1, ki = new KEYBDINPUT { wVk = (ushort)vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } };
        var inputs = new[] { Key(VK_CONTROL, false), Key(VK_V, false), Key(VK_V, true), Key(VK_CONTROL, true) };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }
}

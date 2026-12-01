using System;
using System.Windows.Interop;
using static Gadgets.Host.Interop.NativeMethods;

namespace Gadgets.Host.Interop;

/// <summary>
/// חלון נסתר ברמה העליונה שמקבל הודעות מערכת: קיצור מקלדת גלובלי,
/// ו-TaskbarCreated (נשלחת כש-Explorer עולה מחדש, ואז צריך לחבר מחדש בועות לשולחן העבודה).
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    private const int HotkeyId = 0x4744; // "GD"
    private const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_NOREPEAT = 0x4000;
    private const uint VK_G = 0x47;

    private readonly HwndSource _source;
    private readonly uint _taskbarCreatedMsg;
    private bool _hotkeyRegistered;

    public event Action? HotkeyPressed;
    public event Action? ExplorerRestarted;

    public MessageWindow()
    {
        // חלון עליון בלתי נראה (לא message-only, כי אלה לא מקבלים הודעות broadcast)
        var p = new HwndSourceParameters("GadgetsHostMessages") { Width = 0, Height = 0, WindowStyle = 0 };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
    }

    /// <summary>רושם Ctrl+Alt+G. מחזיר false אם הקיצור תפוס.</summary>
    public bool RegisterHotkey()
    {
        _hotkeyRegistered = RegisterHotKey(_source.Handle, HotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_G);
        return _hotkeyRegistered;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke();
            handled = true;
        }
        else if (_taskbarCreatedMsg != 0 && msg == (int)_taskbarCreatedMsg)
        {
            ExplorerRestarted?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_hotkeyRegistered) UnregisterHotKey(_source.Handle, HotkeyId);
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}

using System;
using System.Collections.Generic;
using System.Windows.Interop;
using static Gadgets.Host.Interop.NativeMethods;

namespace Gadgets.Host.Interop;

/// <summary>
/// חלון נסתר ברמה העליונה שמקבל הודעות מערכת: קיצורי מקלדת גלובליים,
/// ו-TaskbarCreated (נשלחת כש-Explorer עולה מחדש, ואז צריך לחבר מחדש בועות לשולחן העבודה).
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    private readonly HwndSource _source;
    private readonly uint _taskbarCreatedMsg;
    private readonly HashSet<int> _registered = [];

    /// <summary>נקרא עם מזהה הקיצור שנלחץ.</summary>
    public event Action<int>? HotkeyPressed;
    public event Action? ExplorerRestarted;
    /// <summary>הפעלה נוספת של ה-EXE ביקשה להציג את לוח הבקרה.</summary>
    public event Action? ShowPanelRequested;

    /// <summary>הודעה רשומה שמופע שני שולח לפני שהוא יוצא.</summary>
    public static uint ShowPanelMessage => RegisterWindowMessage("GadgetsPlatform.ShowPanel");
    private readonly uint _showPanelMsg = ShowPanelMessage;

    /// <summary>הודעה רשומה שגרסה חדשה שולחת כדי לסגור בצורה מסודרת גרסה ישנה שפתוחה.</summary>
    public static uint ExitMessage => RegisterWindowMessage("GadgetsPlatform.Exit");
    private readonly uint _exitMsg = ExitMessage;
    public event Action? ExitRequested;

    public MessageWindow()
    {
        // חלון עליון בלתי נראה (לא message-only, כי אלה לא מקבלים הודעות broadcast)
        var p = new HwndSourceParameters("GadgetsHostMessages") { Width = 0, Height = 0, WindowStyle = 0 };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
    }

    /// <summary>
    /// רושם (או מחליף) קיצור תחת מזהה. קיצור ריק רק מבטל את הקודם.
    /// מחזיר false אם הקיצור תפוס על ידי תוכנה אחרת או לא תקין.
    /// </summary>
    public bool Register(int id, HotkeyGesture gesture)
    {
        Unregister(id);
        if (gesture.IsEmpty) return true;
        if (!gesture.IsValid) return false;
        if (!RegisterHotKey(_source.Handle, id, gesture.NativeModifiers, gesture.VirtualKey)) return false;
        _registered.Add(id);
        return true;
    }

    public void Unregister(int id)
    {
        if (_registered.Remove(id)) UnregisterHotKey(_source.Handle, id);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _registered.Contains(wParam.ToInt32()))
        {
            HotkeyPressed?.Invoke(wParam.ToInt32());
            handled = true;
        }
        else if (_exitMsg != 0 && msg == (int)_exitMsg)
        {
            ExitRequested?.Invoke();
            handled = true;
        }
        else if (_showPanelMsg != 0 && msg == (int)_showPanelMsg)
        {
            ShowPanelRequested?.Invoke();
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
        foreach (var id in _registered) UnregisterHotKey(_source.Handle, id);
        _registered.Clear();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}

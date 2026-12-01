using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Gadgets.Plugins.Core.Common;

/// <summary>
/// מעקב משותף אחרי טקסט שמועתק ללוח. בודק רק את "מספר הגרסה" של הלוח (קריאה זולה מאוד)
/// פעם בחצי שנייה, וקורא את הטקסט רק כשהוא השתנה. כל הגאדג'טים חולקים טיימר אחד.
/// תוכן שמנהלי סיסמאות מסמנים כ"לא לניטור" לא נקרא בכלל.
/// </summary>
internal static class ClipboardWatcher
{
    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    private static readonly List<Action<string>> s_subscribers = [];
    private static DispatcherTimer? s_timer;
    private static uint s_lastSeq;
    private static string? s_ignoreText;

    /// <summary>הטקסט האחרון שנקרא מהלוח (או null).</summary>
    public static string? LastText { get; private set; }

    public static IDisposable Subscribe(Action<string> onText)
    {
        s_subscribers.Add(onText);
        if (s_timer == null)
        {
            s_lastSeq = GetClipboardSequenceNumber();
            LastText = TryReadText();
            s_timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
            s_timer.Tick += (_, _) => Poll();
            s_timer.Start();
        }
        return new Subscription(onText);
    }

    /// <summary>מעתיק טקסט ללוח, בלי שהגאדג'טים יתייחסו אליו כהעתקה חדשה.</summary>
    public static bool SetText(string text)
    {
        for (var i = 0; i < 5; i++)
        {
            try
            {
                s_ignoreText = text;
                Clipboard.SetDataObject(text, true);
                return true;
            }
            catch (COMException) { Thread.Sleep(40); } // הלוח נעול רגע על ידי תוכנה אחרת
        }
        return false;
    }

    private static void Poll()
    {
        var seq = GetClipboardSequenceNumber();
        if (seq == s_lastSeq) return;
        s_lastSeq = seq;
        var text = TryReadText();
        if (string.IsNullOrWhiteSpace(text)) return;
        if (text == s_ignoreText) { s_ignoreText = null; LastText = text; return; }
        LastText = text;
        foreach (var s in s_subscribers.ToArray()) s(text);
    }

    private static string? TryReadText()
    {
        for (var i = 0; i < 3; i++)
        {
            try
            {
                var data = Clipboard.GetDataObject();
                if (data == null) return null;
                // מנהלי סיסמאות מסמנים כך תוכן רגיש
                if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") ||
                    data.GetDataPresent("Clipboard Viewer Ignore"))
                    return null;
                return data.GetDataPresent(DataFormats.UnicodeText) ? data.GetData(DataFormats.UnicodeText) as string : null;
            }
            catch (COMException) { Thread.Sleep(30); }
            catch (Exception) { return null; }
        }
        return null;
    }

    private sealed class Subscription(Action<string> handler) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            s_subscribers.Remove(handler);
            if (s_subscribers.Count == 0 && s_timer != null)
            {
                s_timer.Stop();
                s_timer = null;
            }
        }
    }
}

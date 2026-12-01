using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;
using Microsoft.Win32;

namespace Gadgets.Plugins.Core.Privacy;

/// <summary>
/// מתג פרטיות: מראה אם מיקרופון או מצלמה בשימוש כרגע ועל ידי מי,
/// ומאפשר להשתיק את המיקרופון או לחסום גישה למצלמה בלחיצה אחת.
///
/// זיהוי שימוש: Windows רושם כל גישה ב-HKCU\...\CapabilityAccessManager\ConsentStore.
/// רשומה עם LastUsedTimeStart ובלי LastUsedTimeStop פירושה "בשימוש עכשיו".
/// חסימת מצלמה: אותה הגדרה כמו "אפשר לאפליקציות לגשת למצלמה" בהגדרות Windows (למשתמש הנוכחי).
/// </summary>
public sealed class PrivacyGadget : GadgetBase
{
    private const string ConsentRoot = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

    private Row _mic = null!, _cam = null!;
    private DispatcherTimer _poll = null!;

    private sealed class Row
    {
        public required System.Windows.Shapes.Ellipse Dot { get; init; }
        public required TextBlock Status { get; init; }
        public required Button Toggle { get; init; }
    }

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        _mic = AddRow(root, Ui.IcoMic, "מיקרופון", ToggleMic);
        _cam = AddRow(root, Ui.IcoCamera, "מצלמה", ToggleCamera);

        _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _poll.Tick += (_, _) => Refresh();
        _poll.Start();
        Refresh();
        return root;
    }

    private static Row AddRow(Panel parent, string glyph, string title, Action onToggle)
    {
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
        var toggle = Ui.RoundButton(glyph, title, 34, 15);
        toggle.Click += (_, _) => onToggle();
        DockPanel.SetDock(toggle, Dock.Right); // ב-RTL: צד שמאל
        row.Children.Add(toggle);

        var dot = Ui.Dot(Ui.Good);
        dot.Margin = new Thickness(0, 0, 0, 0);
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);

        var texts = new StackPanel { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Ui.Label(title, 12.5, weight: FontWeights.SemiBold));
        var status = Ui.Label("", 10.5, Ui.Subtle);
        texts.Children.Add(status);
        row.Children.Add(texts);
        parent.Children.Add(row);
        return new Row { Dot = dot, Status = status, Toggle = toggle };
    }

    private void Refresh()
    {
        // מיקרופון
        var micUsers = ActiveUsers("microphone");
        var micMuted = SafeGet(() => CoreAudio.GetMute(CoreAudio.Flow.Capture)) == true;
        var hasMic = SafeGet(() => CoreAudio.GetDefault(CoreAudio.Flow.Capture)) != null;
        Apply(_mic, micUsers, blocked: micMuted,
            blockedText: "מושתק", idleText: hasMic ? "לא בשימוש" : "לא נמצא מיקרופון",
            glyphOn: Ui.IcoMic, glyphOff: Ui.IcoMicOff);

        // מצלמה
        var camUsers = ActiveUsers("webcam");
        Apply(_cam, camUsers, blocked: IsCameraBlocked(),
            blockedText: "חסומה לאפליקציות", idleText: "לא בשימוש",
            glyphOn: Ui.IcoCamera, glyphOff: Ui.IcoCamera);
    }

    private static void Apply(Row row, List<string> users, bool blocked, string blockedText, string idleText, string glyphOn, string glyphOff)
    {
        var inUse = users.Count > 0;
        row.Dot.Fill = inUse ? Ui.Danger : blocked ? Ui.Warn : Ui.Good;
        row.Status.Text = inUse
            ? "בשימוש: " + string.Join(", ", users.Take(2)) + (blocked ? $" ({blockedText})" : "")
            : blocked ? blockedText : idleText;
        ((TextBlock)row.Toggle.Content).Text = blocked ? glyphOff : glyphOn;
        if (blocked) row.Toggle.Background = Ui.Danger;
        else row.Toggle.ClearValue(Control.BackgroundProperty);
        row.Toggle.ToolTip = blocked ? "לחיצה: ביטול החסימה" : "לחיצה: חסימה";
    }

    private void ToggleMic()
    {
        try
        {
            var muted = CoreAudio.GetMute(CoreAudio.Flow.Capture) == true;
            CoreAudio.SetMute(CoreAudio.Flow.Capture, !muted);
        }
        catch (Exception ex) { Context.Log.Error("השתקת המיקרופון נכשלה", ex); }
        Refresh();
    }

    private void ToggleCamera()
    {
        var block = !IsCameraBlocked();
        try
        {
            var value = block ? "Deny" : "Allow";
            using (var key = Registry.CurrentUser.CreateSubKey(ConsentRoot + @"\webcam"))
                key.SetValue("Value", value);
            // תוכנות שולחן עבודה רגילות (Zoom, Chrome וכו') נשלטות בהגדרה נפרדת
            using (var key = Registry.CurrentUser.CreateSubKey(ConsentRoot + @"\webcam\NonPackaged"))
                key.SetValue("Value", value);
            Context.Log.Info(block ? "המצלמה נחסמה" : "חסימת המצלמה בוטלה");
        }
        catch (Exception ex) { Context.Log.Error("שינוי הרשאת המצלמה נכשל", ex); }
        Refresh();
    }

    private static bool IsCameraBlocked()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ConsentRoot + @"\webcam");
        return string.Equals(key?.GetValue("Value") as string, "Deny", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>אפליקציות שמשתמשות ביכולת כרגע (לפי רישומי ConsentStore).</summary>
    private static List<string> ActiveUsers(string capability)
    {
        var result = new List<string>();
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey($@"{ConsentRoot}\{capability}");
            if (root is null) return result;
            Collect(root, result, isNonPackaged: false);
            using var np = root.OpenSubKey("NonPackaged");
            if (np != null) Collect(np, result, isNonPackaged: true);
        }
        catch { /* אין הרשאה או מבנה שונה: מתנהגים כאילו לא בשימוש */ }
        return result.Distinct().ToList();
    }

    private static void Collect(RegistryKey parent, List<string> result, bool isNonPackaged)
    {
        foreach (var name in parent.GetSubKeyNames())
        {
            if (name == "NonPackaged") continue;
            using var k = parent.OpenSubKey(name);
            if (k is null) continue;
            var start = k.GetValue("LastUsedTimeStart") as long? ?? 0;
            var stop = k.GetValue("LastUsedTimeStop") as long? ?? -1;
            if (start > 0 && stop == 0) result.Add(PrettyName(name, isNonPackaged));
        }
    }

    /// <summary>
    /// NonPackaged: נתיב קובץ שבו \ הוחלף ב-# (C:#Program Files#Zoom#bin#Zoom.exe).
    /// אפליקציות Store: שם החבילה (Microsoft.WindowsCamera_8wekyb3d8bbwe).
    /// </summary>
    private static string PrettyName(string keyName, bool isNonPackaged)
    {
        if (isNonPackaged)
        {
            var file = Path.GetFileNameWithoutExtension(keyName.Replace('#', '\\'));
            return string.IsNullOrEmpty(file) ? keyName : file;
        }
        var pkg = keyName.Split('_')[0];
        var last = pkg.Split('.').Last();
        return last switch
        {
            "WindowsCamera" => "מצלמה",
            "WindowsSoundRecorder" => "רשמקול",
            _ => last,
        };
    }

    private static T? SafeGet<T>(Func<T> f)
    {
        try { return f(); }
        catch { return default; }
    }

    public override void Dispose()
    {
        _poll?.Stop();
        base.Dispose();
    }
}

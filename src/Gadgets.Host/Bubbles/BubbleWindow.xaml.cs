using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Gadgets.Host.Interop;
using Gadgets.Host.Localization;
using Gadgets.Host.Plugins;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;
using Gadgets.Sdk;
using static Gadgets.Host.Interop.NativeMethods;

namespace Gadgets.Host.Bubbles;

/// <summary>
/// חלון "בועה" אחד: מיכל הזכוכית שבתוכו רץ גאדג'ט.
/// אחראי על: שקיפות והתעוררות, גרירה (עכבר ומגע) והצמדה, שכבות (עליון/שולחן עבודה),
/// לוח הגדרות פנימי, ובידוד קריסות של הגאדג'ט.
/// </summary>
public partial class BubbleWindow : Window
{
    // ---------- קבועים ----------
    private const double SettingsMinWidth = 264;
    private const double SettingsMinHeight = 440;
    private const int DragThresholdPx = 5;
    internal const double MinScale = 0.6, MaxScale = 2.5;
    private static readonly TimeSpan WakeDuration = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan SleepDuration = TimeSpan.FromMilliseconds(450);
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int MA_NOACTIVATE = 3;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT pt);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    // ---------- מצב ----------
    private readonly BubbleManager _mgr;
    internal BubbleState State { get; }
    internal PluginInfo? Plugin { get; private set; }
    internal IntPtr Hwnd { get; private set; }

    private IGadget? _gadget;
    private GadgetContext? _ctx;
    private GadgetSettingsStore? _gadgetSettings;

    public bool IsBubbleActive { get; private set; }
    private bool _settingsOpen;
    private double _baseWidth, _baseHeight; // גודל "טבעי" לפני קנה מידה
    private bool _uiInit;
    private bool _allowClose;
    private bool _crashed;

    // גרירה
    private bool _pressing, _dragging;
    private Point _pressScreen;
    private RECT _startRect;
    private TouchDevice? _touch;
    private RECT? _beforeSettings;
    private bool _movedWhileSettingsOpen;

    // שכבת שולחן עבודה במצב BottomMost
    private bool _forceBottom;
    private bool _raisedAboveDesktop;

    // טיימרים
    private readonly DispatcherTimer _leaveTimer;
    private readonly DispatcherTimer _touchIdleTimer;
    private readonly DispatcherTimer _longPressTimer;
    private readonly DispatcherTimer _removeTimer;
    private int _removeCountdown;

    internal BubbleWindow(BubbleManager manager, BubbleState state, PluginInfo? plugin)
    {
        _mgr = manager;
        State = state;
        Plugin = plugin;
        InitializeComponent();
        Panel.SmoothScroll.Attach(SettingsScroll); // גלילה חלקה בהגדרות הבועה, כמו בלוח הבקרה

        var m = plugin?.Manifest;
        _baseWidth = state.Width ?? m?.DefaultWidth ?? 200;
        _baseHeight = state.Height ?? m?.DefaultHeight ?? 200;
        ApplySize();
        Opacity = Math.Clamp(state.IdleOpacity, 0.2, 1.0);
        Title = m?.Name ?? state.GadgetId;
        if (state.IsGroup) { InitGroup(); ApplySize(); }

        _leaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _leaveTimer.Tick += (_, _) =>
        {
            _leaveTimer.Stop();
            if (!IsMouseOver && !_settingsOpen && !_pressing) Sleep();
        };

        _touchIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(1, _mgr.Settings.TouchIdleSeconds)) };
        _touchIdleTimer.Tick += (_, _) =>
        {
            _touchIdleTimer.Stop();
            if (!_settingsOpen && !_pressing) Sleep();
        };

        _longPressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _longPressTimer.Tick += (_, _) =>
        {
            _longPressTimer.Stop();
            if (_pressing && !_dragging)
            {
                EndPress(save: false);
                OpenSettings();
            }
        };

        _removeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _removeTimer.Tick += (_, _) =>
        {
            _removeCountdown--;
            if (_removeCountdown <= 0) DisarmRemove();
            else RemoveButton.Content = Loc.Format("Bubble_RemoveConfirm", _removeCountdown);
        };

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) => LoadGadget();
        // Esc סוגר את לוח ההגדרות. זה קלט מקומי של החלון בלבד: מגיע רק כשהבועה הזו בפוקוס, לא מתוכנות אחרות
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && _settingsOpen) { CloseSettings(); e.Handled = true; }
        };

        MouseEnter += OnMouseEnterBubble;
        MouseLeave += OnMouseLeaveBubble;
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMoveBubble;
        MouseLeftButtonUp += (_, e) => { if (_pressing && _touch is null) { EndPress(save: true); ReleaseMouseCapture(); e.Handled = true; } };
        LostMouseCapture += (_, _) => { if (_pressing && _touch is null) EndPress(save: true); };
        MouseRightButtonUp += OnRightClick;

        // גרירה גם מכפתורים: לחיצה רגילה נשארת לחיצה, אבל תזוזה של יותר מכמה פיקסלים מזיזה את הבועה
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            _pendingPress = e.StylusDevice == null && !_pressing && !State.Locked && IsDraggableButton(e.OriginalSource)
                ? PointToScreen(e.GetPosition(this)) : null;
        };
        PreviewMouseMove += (_, e) =>
        {
            if (_pendingPress is not Point start) return;
            if (e.LeftButton != MouseButtonState.Pressed) { _pendingPress = null; return; }
            var p = PointToScreen(e.GetPosition(this));
            if (Math.Abs(p.X - start.X) < DragThresholdPx && Math.Abs(p.Y - start.Y) < DragThresholdPx) return;
            _pendingPress = null;
            BeginPress(start);
            CaptureMouse(); // הכפתור מאבד את הלכידה ולכן לא נלחץ
            ContinuePress(p);
            e.Handled = true;
        };
        PreviewMouseLeftButtonUp += (_, _) => _pendingPress = null;

        PreviewTouchDown += (_, _) => { _touchIdleTimer.Stop(); Wake(); };
        PreviewTouchUp += (_, _) =>
        {
            _touchIdleTimer.Stop();
            _touchIdleTimer.Interval = TimeSpan.FromSeconds(Math.Max(1, _mgr.Settings.TouchIdleSeconds));
            _touchIdleTimer.Start();
        };
        TouchDown += OnTouchDown;
        ManipulationBoundaryFeedback += (_, e) => e.Handled = true; // הבועה לא "קופצת" בסוף גלילה במגע
        TouchMove += OnTouchMove;
        TouchUp += OnTouchUp;
        LostTouchCapture += (_, e) => { if (e.TouchDevice == _touch) EndPress(save: true); };
    }

    // =====================================================================
    // אתחול חלון
    // =====================================================================

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        Hwnd = new WindowInteropHelper(this).Handle;

        // חלון כלי: לא מופיע ב-Alt+Tab ובשורת המשימות
        var ex = GetWindowLongPtr(Hwnd, GWL_EXSTYLE).ToInt64();
        ex = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(Hwnd, GWL_EXSTYLE, new IntPtr(ex));

        var source = HwndSource.FromHwnd(Hwnd);
        source?.AddHook(WndProc);

        // מצב חיסכון בזיכרון: ציור בתוכנה לכל בועה, חוץ מגאדג'טי HTML.
        // WebView2 מצויר דרך Direct3D ונשאר ריק בציור תוכנה, לכן הבועות שלו מקבלות האצת חומרה.
        if (_mgr.Settings.LowMemoryRendering && !UsesWeb && source?.CompositionTarget is { } target)
            target.RenderMode = RenderMode.SoftwareOnly;

        RestorePosition();
        ApplyLayer();
        RestoreDock();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_WINDOWPOSCHANGING when _forceBottom && !_raisedAboveDesktop:
                // אסטרטגיית BottomMost: כל ניסיון לשנות סדר Z מוחלף ב"לתחתית"
                var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                if ((pos.flags & SWP_NOZORDER) == 0)
                {
                    pos.hwndInsertAfter = HWND_BOTTOM;
                    Marshal.StructureToPtr(pos, lParam, false);
                }
                break;

            case WM_MOUSEHWHEEL:
                if (HandleHorizontalWheel(msg, wParam)) { handled = true; return new IntPtr(1); }
                break;

            case WM_MOUSEACTIVATE:
                // לחיצה על בועה לא "גונבת" את הפוקוס מהאפליקציה הפעילה,
                // אלא אם לוחצים על שדה טקסט או תוכן web שצריך מקלדת, או שלוח ההגדרות פתוח (בשביל Esc)
                if (!_settingsOpen && !CursorIsOverTextInput())
                {
                    handled = true;
                    return new IntPtr(MA_NOACTIVATE);
                }
                break;
        }
        return IntPtr.Zero;
    }

    private bool CursorIsOverTextInput()
    {
        if (!GetCursorPos(out var p)) return false;
        var local = PointFromScreen(new Point(p.X, p.Y));
        var hit = InputHitTest(local) as DependencyObject;
        for (var d = hit; d != null && d != this; d = GetParent(d))
        {
            if (d is TextBoxBase or PasswordBox) return true;
            if (d.GetType().Name.StartsWith("WebView2", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // =====================================================================
    // מיקום
    // =====================================================================

    private void RestorePosition()
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int w = (int)Math.Round(Width * scale), h = (int)Math.Round(Height * scale);

        if (State.X is int x && State.Y is int y && IsOnSomeScreen(x, y, w, h))
        {
            MoveToPx(x, y);
            return;
        }

        // מיקום ברירת מחדל: המקום הפנוי הראשון, מימין למעלה, שלא חופף לבועה אחרת
        var (nx, ny) = _mgr.FindFreeSpot(this, w, h);
        MoveToPx(nx, ny);
        SavePosition();
    }

    /// <summary>אחרי מיקום ראשוני: בועה עגונה מתחילה מוסתרת בקצה המסך.</summary>
    private void RestoreDock() => PlaceDock(shown: false, animate: false);

    private static bool IsOnSomeScreen(int x, int y, int w, int h)
    {
        var rect = new System.Drawing.Rectangle(x, y, w, h);
        foreach (var s in System.Windows.Forms.Screen.AllScreens)
        {
            var inter = System.Drawing.Rectangle.Intersect(s.WorkingArea, rect);
            if (inter.Width >= 40 && inter.Height >= 40) return true;
        }
        return false;
    }

    private void MoveToPx(int x, int y) =>
        SetWindowPos(Hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);

    private void SavePosition()
    {
        if (Hwnd == IntPtr.Zero || !GetWindowRect(Hwnd, out var r)) return;
        State.X = r.Left;
        State.Y = r.Top;
        _mgr.Store.RequestSave();
    }

    /// <summary>מלבן הבועה בפיקסלים פיזיים (לחישובי הצמדה של בועות אחרות).</summary>
    internal RECT? PixelRect => Hwnd != IntPtr.Zero && GetWindowRect(Hwnd, out var r) ? r : null;

    /// <summary>אם הבועה בורחת מגבולות המסך (למשל אחרי הגדלה), מזיזים אותה פנימה.</summary>
    private void KeepOnScreen()
    {
        if (IsDocked) { PlaceDock(IsBubbleActive || _settingsOpen, animate: false); return; }
        if (!GetWindowRect(Hwnd, out var r)) return;
        var wa = System.Windows.Forms.Screen.FromHandle(Hwnd).WorkingArea;
        int x = Math.Clamp(r.Left, wa.Left, Math.Max(wa.Left, wa.Right - r.Width));
        int y = Math.Clamp(r.Top, wa.Top, Math.Max(wa.Top, wa.Bottom - r.Height));
        if (x != r.Left || y != r.Top) MoveToPx(x, y);
    }

    // =====================================================================
    // שכבות: תמיד עליון / שולחן עבודה בלבד
    // =====================================================================

    internal void ApplyLayer()
    {
        if (Hwnd == IntPtr.Zero) return;
        _forceBottom = false;
        _raisedAboveDesktop = false;

        if (_mgr.EffectiveLayer(State) == BubbleLayer.TopMost)
        {
            DesktopLayer.SetOwner(Hwnd, IntPtr.Zero);
            Topmost = true;
            DesktopLayer.SetTopMost(Hwnd, true);
            return;
        }

        Topmost = false;
        DesktopLayer.SetTopMost(Hwnd, false);

        if (_mgr.Settings.DesktopStrategy == DesktopStrategy.DesktopOwner)
        {
            var host = DesktopLayer.FindDesktopIconHost();
            if (host != IntPtr.Zero)
            {
                DesktopLayer.SetOwner(Hwnd, host);
                return;
            }
            Logger.Warn("חלון שולחן העבודה לא נמצא, עוברים לחלופה BottomMost");
        }

        DesktopLayer.SetOwner(Hwnd, IntPtr.Zero);
        _forceBottom = true;
        DesktopLayer.SendToBottom(Hwnd);
    }

    /// <summary>במצב BottomMost: שולחן העבודה קיבל/איבד פוקוס (Win+D, לחיצה על הרקע).</summary>
    internal void OnDesktopForeground(bool desktopIsForeground)
    {
        if (!_forceBottom) return;
        _raisedAboveDesktop = desktopIsForeground;
        if (desktopIsForeground) DesktopLayer.BringAboveDesktop(Hwnd);
        else DesktopLayer.SendToBottom(Hwnd);
    }

    /// <summary>מחזק "תמיד עליון" (אפליקציות אחרות עלולות לדחוף את עצמן מעלינו).</summary>
    internal void ReassertTopMost()
    {
        if (_mgr.EffectiveLayer(State) == BubbleLayer.TopMost && Hwnd != IntPtr.Zero && IsVisible)
            DesktopLayer.SetTopMost(Hwnd, true);
    }

    // =====================================================================
    // טעינת הגאדג'ט ובידוד קריסות
    // =====================================================================

    private void LoadGadget()
    {
        if (IsGroup) { LoadGroup(); return; }
        if (Plugin is null)
        {
            ShowError(Loc.Get("Bubble_LoadFailed"), State.GadgetId);
            return;
        }
        try
        {
            _gadgetSettings ??= new GadgetSettingsStore(State.InstanceId);
            _ctx = new GadgetContext(Plugin.Manifest, State.InstanceId, _gadgetSettings, _mgr.Services, Dispatcher,
                isActive: () => IsBubbleActive,
                isHostHidden: () => _mgr.IsHidden,
                requestSize: ResizeBubble);

            _gadget = _mgr.Catalog.CreateInstance(Plugin);
            _gadget.Initialize(_ctx);
            var view = _gadget.CreateView();
            GadgetHost.Content = view;
            ErrorPanel.Visibility = Visibility.Collapsed;
            _crashed = false;

            // אלמנטים שמסומנים RevealOnActive מוסתרים עד ההתעוררות
            Dispatcher.BeginInvoke(() => SetRevealed(IsBubbleActive, animate: false), DispatcherPriority.Loaded);
        }
        catch (Exception ex)
        {
            Logger.Error($"טעינת הגאדג'ט {State.GadgetId} נכשלה", ex);
            DisposeGadget();
            ShowError(Loc.Get("Bubble_LoadFailed"), ex.Message);
        }
    }

    /// <summary>נקרא על ידי המנהל כשחריגה לא מטופלת יוחסה לתוסף של הבועה הזו.</summary>
    internal void HandleCrash(Exception ex)
    {
        if (_crashed) return;
        _crashed = true;
        Logger.Error($"הגאדג'ט {State.GadgetId} ({State.InstanceId}) קרס", ex);
        DisposeGadget();
        ShowError(Loc.Get("Bubble_Crashed"), ex.Message);
    }

    private void ShowError(string title, string details)
    {
        GadgetHost.Content = null;
        ErrorTitle.Text = title;
        ErrorDetails.Text = details;
        ErrorPanel.Visibility = Visibility.Visible;
    }

    private void RestartGadget_Click(object sender, RoutedEventArgs e)
    {
        DisposeGadget();
        // אם התוסף עודכן בדיסק, ננסה לקחת את הגרסה מהקטלוג
        Plugin = _mgr.Catalog.Find(State.GadgetId) ?? Plugin;
        LoadGadget();
    }

    private void DisposeGadget()
    {
        if (_slots != null) foreach (var slot in _slots) slot.DisposeGadget();
        var g = _gadget;
        _gadget = null;
        GadgetHost.Content = null;
        if (g is null) return;
        try { g.Dispose(); }
        catch (Exception ex) { Logger.Error($"Dispose של {State.GadgetId} נכשל", ex); }
    }

    /// <summary>קורא לקוד של התוסף בצורה מוגנת: חריגה מסמנת את הבועה כקורסת במקום להפיל את המארח.</summary>
    private void SafeGadgetCall(Action<IGadget> call)
    {
        if (_slots != null) { foreach (var slot in _slots) slot.SafeCall(call); return; }
        if (_gadget is null) return;
        try { call(_gadget); }
        catch (Exception ex) { HandleCrash(ex); }
    }

    /// <summary>הגאדג'ט ביקש גודל בסיס חדש (RequestSize).</summary>
    private void ResizeBubble(double w, double h)
    {
        _baseWidth = w;
        _baseHeight = h;
        State.Width = w;
        State.Height = h;
        _mgr.Store.RequestSave();
        if (_settingsOpen) return; // יוחל בסגירת הלוח
        ApplySize();
        Dispatcher.BeginInvoke(KeepOnScreen, DispatcherPriority.Background);
    }

    private double CurrentScale => Math.Clamp(State.Scale <= 0 ? 1 : State.Scale, MinScale, MaxScale);

    /// <summary>
    /// גודל החלון = גודל בסיס × קנה מידה. תוכן הגאדג'ט מוגדל באותו יחס (LayoutTransform),
    /// כך שכל גאדג'ט נראה נכון בכל גודל בלי שיצטרך לטפל בזה בעצמו.
    /// </summary>
    private void ApplySize()
    {
        var sc = CurrentScale;
        Width = _baseWidth * sc;
        Height = _baseHeight * sc;
        GadgetHost.LayoutTransform = Math.Abs(sc - 1) < 0.001 ? Transform.Identity : new ScaleTransform(sc, sc);
    }

    /// <summary>שינוי קנה מידה (מהידית או מהמחוון). save=false בזמן גרירה.</summary>
    internal void SetScale(double scale, bool save)
    {
        var before = State.Scale;
        State.Scale = Math.Round(Math.Clamp(scale, MinScale, MaxScale), 3);
        if (!_settingsOpen) ApplySize();
        if (save)
        {
            // שמירה מיידית (ולא בעוד חצי שנייה), כדי שהגודל לא יאבד אם התוכנה נסגרת או המחשב מופעל מחדש מיד אחרי
            if (Math.Abs(before - State.Scale) > 0.001) Logger.Info($"גודל הבועה {State.GadgetId} ({State.InstanceId}): {before:0.##} ← {State.Scale:0.##}");
            _mgr.Store.SaveNow();
            Dispatcher.BeginInvoke(KeepOnScreen, DispatcherPriority.Background);
        }
    }

    // ---------- ידית שינוי גודל ----------
    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (State.Locked) return;
        // הידית בפינה הימנית-תחתונה: גוררים החוצה כדי להגדיל, שומרים על יחס
        var byW = (Width + e.HorizontalChange) / _baseWidth;
        var byH = (Height + e.VerticalChange) / _baseHeight;
        SetScale(Math.Max(byW, byH), save: false);
    }

    private void ResizeGrip_DragCompleted(object sender, DragCompletedEventArgs e) => SetScale(State.Scale, save: true);

    // =====================================================================
    // התעוררות ומנוחה
    // =====================================================================

    private void OnMouseEnterBubble(object sender, MouseEventArgs e)
    {
        if (e.StylusDevice != null) return; // מגע מטופל בנפרד
        _leaveTimer.Stop();
        Wake();
    }

    private void OnMouseLeaveBubble(object sender, MouseEventArgs e)
    {
        if (e.StylusDevice != null) return;
        _leaveTimer.Stop();
        _leaveTimer.Start(); // השהיה קצרה מונעת הבהוב כשהעכבר עובר על הקצה
    }

    internal void Wake()
    {
        if (IsBubbleActive) return;
        IsBubbleActive = true;
        Animate(this, OpacityProperty, 1.0, WakeDuration);
        Animate(GlowLayer, OpacityProperty, 1.0, WakeDuration);
        Animate(GearButton, OpacityProperty, 1.0, WakeDuration);
        if (!State.Locked) Animate(DragPill, OpacityProperty, 0.7, WakeDuration);
        GearButton.IsHitTestVisible = true;
        if (!State.Locked)
        {
            Animate(ResizeGrip, OpacityProperty, 1.0, WakeDuration);
            ResizeGrip.IsHitTestVisible = true;
        }
        SetRevealed(true, animate: true);
        PlaceDock(shown: true, animate: true);
        SafeGadgetCall(g => g.OnActivated());
    }

    /// <summary>מעיר את הבועה לשנייה וחצי (כדי להראות איפה היא, למשל מלוח הבקרה).</summary>
    internal void Flash()
    {
        Wake();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            if (!IsMouseOver && !_settingsOpen && !_pressing) Sleep();
        };
        t.Start();
    }

    internal void Sleep()
    {
        if (!IsBubbleActive) return;
        IsBubbleActive = false;
        Animate(this, OpacityProperty, Math.Clamp(State.IdleOpacity, 0.2, 1.0), SleepDuration);
        Animate(GlowLayer, OpacityProperty, 0.0, SleepDuration);
        Animate(GearButton, OpacityProperty, 0.0, SleepDuration);
        Animate(DragPill, OpacityProperty, 0.0, SleepDuration);
        GearButton.IsHitTestVisible = false;
        Animate(ResizeGrip, OpacityProperty, 0.0, SleepDuration);
        ResizeGrip.IsHitTestVisible = false;
        SetRevealed(false, animate: true);
        if (!_settingsOpen) PlaceDock(shown: false, animate: true);
        SafeGadgetCall(g => g.OnDeactivated());
    }

    private static void Animate(UIElement target, DependencyProperty prop, double to, TimeSpan duration)
    {
        var anim = new DoubleAnimation(to, new Duration(duration))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        target.BeginAnimation(prop, anim, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>מציג/מסתיר אלמנטים של הגאדג'ט שסומנו BubbleUi.RevealOnActive.</summary>
    private void SetRevealed(bool revealed, bool animate)
    {
        if (GadgetHost.Content is not DependencyObject root) return;
        foreach (var el in Descendants(root).OfType<UIElement>().Where(BubbleUi.GetRevealOnActive))
        {
            el.IsHitTestVisible = revealed;
            if (animate) Animate(el, OpacityProperty, revealed ? 1 : 0, revealed ? WakeDuration : SleepDuration);
            else { el.BeginAnimation(OpacityProperty, null); el.Opacity = revealed ? 1 : 0; }
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            yield return d;
            if (d is Visual or System.Windows.Media.Media3D.Visual3D)
                for (int i = VisualTreeHelper.GetChildrenCount(d) - 1; i >= 0; i--)
                    stack.Push(VisualTreeHelper.GetChild(d, i));
        }
    }

    // =====================================================================
    // גרירה (עכבר ומגע) והצמדה
    // =====================================================================

    private static DependencyObject? GetParent(DependencyObject d) =>
        d is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d)
            : LogicalTreeHelper.GetParent(d);

    /// <summary>האם הלחיצה נפלה על פקד אינטראקטיבי (ואז לא גוררים).</summary>
    private Point? _pendingPress;

    /// <summary>האם הלחיצה על כפתור רגיל (ולא על שדה טקסט, מחוון או אזור גלילה), שממנו מותר להתחיל גרירה אחרי סף תזוזה.</summary>
    private bool IsDraggableButton(object? source)
    {
        if (_settingsOpen) return false;
        for (var d = source as DependencyObject; d != null && d != this; d = GetParent(d))
        {
            if (d is TextBoxBase or PasswordBox or Slider or ScrollBar or Thumb or ComboBox) return false;
            if (d is ScrollViewer { PanningMode: not PanningMode.None } sv && sv.ScrollableHeight > 0) return false;
            if (d.GetType().Name.StartsWith("WebView2", StringComparison.Ordinal)) return false;
            if (d is ButtonBase) return true;
        }
        return false;
    }

    private bool IsInteractive(object? source)
    {
        for (var d = source as DependencyObject; d != null && d != this; d = GetParent(d))
        {
            if (d is ButtonBase or TextBoxBase or PasswordBox or Slider or ScrollBar or Thumb or ComboBox)
                return true;
            // אזור שנגלל באצבע: הגרירה גוללת את התוכן ולא מזיזה את הבועה
            if (d is ScrollViewer { PanningMode: not PanningMode.None } sv && sv.ScrollableHeight > 0)
                return true;
            if (BubbleUi.GetNoDrag(d)) return true;
            if (d.GetType().Name.StartsWith("WebView2", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.StylusDevice != null || IsInteractive(e.OriginalSource)) return;
        BeginPress(PointToScreen(e.GetPosition(this)));
        CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMoveBubble(object sender, MouseEventArgs e)
    {
        if (!_pressing || _touch != null || e.LeftButton != MouseButtonState.Pressed) return;
        ContinuePress(PointToScreen(e.GetPosition(this)));
    }

    private void OnTouchDown(object? sender, TouchEventArgs e)
    {
        if (_pressing || IsInteractive(e.OriginalSource)) return;
        _touch = e.TouchDevice;
        BeginPress(PointToScreen(e.GetTouchPoint(this).Position));
        CaptureTouch(e.TouchDevice);
        e.Handled = true;
    }

    private void OnTouchMove(object? sender, TouchEventArgs e)
    {
        if (e.TouchDevice != _touch || !_pressing) return;
        ContinuePress(PointToScreen(e.GetTouchPoint(this).Position));
        e.Handled = true;
    }

    private void OnTouchUp(object? sender, TouchEventArgs e)
    {
        if (e.TouchDevice != _touch) return;
        EndPress(save: true);
        ReleaseTouchCapture(e.TouchDevice);
        e.Handled = true;
    }

    private void BeginPress(Point screenPt)
    {
        _pressing = true;
        _dragging = false;
        _pressScreen = screenPt;
        GetWindowRect(Hwnd, out _startRect);
        _longPressTimer.Stop();
        _longPressTimer.Start();
    }

    private void ContinuePress(Point screenPt)
    {
        var dx = screenPt.X - _pressScreen.X;
        var dy = screenPt.Y - _pressScreen.Y;
        if (!_dragging)
        {
            if (Math.Abs(dx) < DragThresholdPx && Math.Abs(dy) < DragThresholdPx) return;
            _longPressTimer.Stop();
            if (State.Locked) return; // נעול: אין גרירה
            _dragging = true;
        }
        int x = _startRect.Left + (int)Math.Round(dx);
        int y = _startRect.Top + (int)Math.Round(dy);
        (x, y) = Snap(x, y, _startRect.Width, _startRect.Height);
        if (IsDocked) x = _startRect.Left; // בועה עגונה זזה רק לאורך הקצה
        MoveToPx(x, y);
    }

    private void EndPress(bool save)
    {
        _longPressTimer.Stop();
        var wasDragging = _dragging;
        _pressing = false;
        _dragging = false;
        _touch = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (save && wasDragging)
        {
            SavePosition();
            if (_settingsOpen) _movedWhileSettingsOpen = true; // המשתמש הזיז בכוונה: לא מחזירים
        }
    }

    /// <summary>הצמדה עדינה לקצות אזור העבודה של המסך ולבועות אחרות (בפיקסלים פיזיים).</summary>
    private (int x, int y) Snap(int x, int y, int w, int h)
    {
        if (!_mgr.Settings.SnapToEdges) return (x, y);
        int d = _mgr.Settings.SnapDistance;
        int gap = (int)Math.Round(8 * VisualTreeHelper.GetDpi(this).DpiScaleX);
        var wa = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(x, y, w, h)).WorkingArea;

        var xs = new List<int> { wa.Left, wa.Right - w };
        var ys = new List<int> { wa.Top, wa.Bottom - h };
        foreach (var r in _mgr.OtherBubbleRects(this))
        {
            bool vOverlap = y < r.Bottom + d && y + h > r.Top - d;
            bool hOverlap = x < r.Right + d && x + w > r.Left - d;
            if (vOverlap) xs.AddRange([r.Right + gap, r.Left - w - gap]);
            if (hOverlap) ys.AddRange([r.Bottom + gap, r.Top - h - gap]);
            if (vOverlap || hOverlap) { xs.AddRange([r.Left, r.Right - w]); ys.AddRange([r.Top, r.Bottom - h]); }
        }

        static int Closest(int v, List<int> c, int max)
        {
            int best = v, bestDist = max + 1;
            foreach (var t in c)
            {
                var dist = Math.Abs(t - v);
                if (dist <= max && dist < bestDist) { best = t; bestDist = dist; }
            }
            return best;
        }
        return (Closest(x, xs, d), Closest(y, ys, d));
    }

    // =====================================================================
    // לוח ההגדרות הפנימי
    // =====================================================================

    private void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        if (IsInteractive(e.OriginalSource) || e.Handled) return;
        OpenSettings();
        e.Handled = true;
    }

    private void GearButton_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void CloseSettings_Click(object sender, RoutedEventArgs e) => CloseSettings();

    internal void OpenSettings()
    {
        if (_settingsOpen) return;
        _settingsOpen = true;
        Wake();

        _uiInit = true;
        SettingsTitle.Text = IsGroup ? Loc.Get("Group_Title") : Plugin?.Manifest.Name ?? State.GadgetId;
        OpacitySlider.Value = Math.Round(State.IdleOpacity * 100);
        OpacityValue.Text = $"{OpacitySlider.Value:0}%";
        LayerTopMost.IsChecked = State.Layer == BubbleLayer.TopMost;
        LayerDesktop.IsChecked = State.Layer == BubbleLayer.Desktop;
        LockToggle.IsChecked = State.Locked;
        PermissionsText.Text = DescribePermissions();
        BuildGadgetOptions();
        BuildBehaviorOptions();
        GadgetOptionsSection.Visibility = GadgetOptionsPanel.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DisarmRemove();
        SizeSlider.Value = Math.Round(CurrentScale * 100);
        SizeValue.Text = $"{SizeSlider.Value:0}%";
        _uiInit = false;

        // אם הבועה קטנה מדי ללוח, מגדילים אותה זמנית ומחזירים בסגירה
        // זוכרים איפה הבועה הייתה, כדי להחזיר אותה בדיוק לשם בסגירת ההגדרות
        _beforeSettings = PixelRect;
        _movedWhileSettingsOpen = false;
        if (Width < SettingsMinWidth || Height < SettingsMinHeight)
        {
            Width = Math.Max(Width, SettingsMinWidth);
            Height = Math.Max(Height, SettingsMinHeight);
            Dispatcher.BeginInvoke(KeepOnScreen, DispatcherPriority.Background);
        }

        GearButton.Visibility = Visibility.Collapsed;
        ResizeGrip.Visibility = Visibility.Collapsed;
        DragHandle.Visibility = Visibility.Collapsed;
        GadgetHost.Visibility = Visibility.Hidden; // שהתוכן לא ייראה מבעד ללוח
        SettingsPanel.Visibility = Visibility.Visible;
        // מקבלים פוקוס כדי ש-Esc יגיע לחלון הזה
        Dispatcher.BeginInvoke(() => { if (_settingsOpen) { Activate(); SettingsPanel.Focus(); } }, DispatcherPriority.Input);
    }

    internal void CloseSettings()
    {
        if (!_settingsOpen) return;
        _settingsOpen = false;
        DisarmRemove();
        SettingsPanel.Visibility = Visibility.Collapsed;
        GadgetHost.Visibility = Visibility.Visible;
        GearButton.Visibility = Visibility.Visible;
        ResizeGrip.Visibility = Visibility.Visible;
        DragHandle.Visibility = Visibility.Visible;
        ApplySize();
        if (_beforeSettings is RECT r && !_movedWhileSettingsOpen)
            Dispatcher.BeginInvoke(() => { MoveToPx(r.Left, r.Top); KeepOnScreen(); }, DispatcherPriority.Background);
        else
            Dispatcher.BeginInvoke(KeepOnScreen, DispatcherPriority.Background);
        _beforeSettings = null;
        if (!IsMouseOver) { _leaveTimer.Stop(); _leaveTimer.Start(); }
    }

    /// <summary>בונה את המתגים שהגאדג'ט מבקש להוסיף ללוח ההגדרות.</summary>
    private void BuildGadgetOptions()
    {
        GadgetOptionsPanel.Children.Clear();
        if (IsGroup) { BuildGroupOptions(); return; }
        if (_gadget is null || _gadgetSettings is null || Plugin is null) return;

        // מתגים מה-manifest ומהגאדג'ט עצמו (IHasGadgetOptions)
        var options = Plugin.Manifest.Options
            .Where(o => !string.IsNullOrWhiteSpace(o.Key))
            .Select(o => new GadgetToggleOption(o.Key, o.Label, o.Default))
            .ToList();
        if (_gadget is IHasGadgetOptions withOptions)
        {
            try { options.AddRange(withOptions.Options.Where(o => options.All(x => x.Key != o.Key))); }
            catch (Exception ex) { HandleCrash(ex); return; }
        }

        foreach (var opt in options)
        {
            var box = new CheckBox
            {
                Style = (Style)FindResource("BubbleToggle"),
                Content = opt.Label,
                IsChecked = _gadgetSettings.Get(opt.Key, opt.DefaultValue),
                Margin = new Thickness(0, 0, 0, 10),
            };
            var key = opt.Key;
            box.Checked += (_, _) => OnGadgetOptionChanged(key, true);
            box.Unchecked += (_, _) => OnGadgetOptionChanged(key, false);
            GadgetOptionsPanel.Children.Add(box);
        }
    }

    private void OnGadgetOptionChanged(string key, bool value)
    {
        _gadgetSettings?.Set(key, value);
        SafeGadgetCall(g => (g as IHasGadgetOptions)?.OnOptionChanged(key, value));
    }

    private string DescribePermissions()
    {
        var perms = IsGroup
            ? _slots!.SelectMany(s => s.Plugin?.Manifest.Permissions ?? []).Distinct().ToList()
            : Plugin?.Manifest.Permissions ?? [];
        if (perms.Count == 0) return Loc.Get("Bubble_NoPermissions");
        return Loc.Format("Bubble_Permissions", string.Join(", ", perms.Select(p => Loc.Get("Perm_" + p))));
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OpacityValue is null) return; // נקרא כבר בזמן InitializeComponent
        OpacityValue.Text = $"{e.NewValue:0}%";
        if (_uiInit || !_settingsOpen) return;
        State.IdleOpacity = Math.Clamp(e.NewValue / 100.0, 0.2, 1.0);
        _mgr.Store.RequestSave();
    }

    private void Layer_Checked(object sender, RoutedEventArgs e)
    {
        if (_uiInit) return;
        State.Layer = LayerTopMost.IsChecked == true ? BubbleLayer.TopMost : BubbleLayer.Desktop;
        ApplyLayer();
        _mgr.Store.RequestSave();
    }

    private void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SizeValue is null) return;
        SizeValue.Text = $"{e.NewValue:0}%";
        // רק שינוי שהמשתמש עשה בלוח ההגדרות הפתוח. אירועים שקופצים בזמן יצירת החלון
        // (למשל כשהמחוון מקבל את הערך המינימלי) לא אמורים לשנות את הגודל השמור
        if (_uiInit || !_settingsOpen || !SizeSlider.IsLoaded) return;
        // הלוח פתוח, אז הגודל יוחל בסגירה; שומרים כבר עכשיו
        SetScale(e.NewValue / 100.0, save: true);
    }

    private void LockToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_uiInit) return;
        State.Locked = LockToggle.IsChecked == true;
        _mgr.Store.RequestSave();
    }

    private void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_removeCountdown > 0)
        {
            DisarmRemove();
            _mgr.RemoveBubble(this);
            return;
        }
        // שלב ראשון: הכפתור הופך ל"לאשר? (3)" ומחכה ללחיצה שנייה
        _removeCountdown = 3;
        RemoveButton.Content = Loc.Format("Bubble_RemoveConfirm", _removeCountdown);
        RemoveButton.Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0x6B, 0x6B));
        _removeTimer.Start();
    }

    private void DisarmRemove()
    {
        _removeTimer.Stop();
        _removeCountdown = 0;
        RemoveButton.Content = Loc.Get("Bubble_Remove");
        RemoveButton.ClearValue(BackgroundProperty);
    }

    // =====================================================================
    // סגירה
    // =====================================================================

    /// <summary>סגירה יזומה על ידי המארח (הסרה או יציאה מהתוכנה).</summary>
    internal void CloseByHost(bool deleteSettings)
    {
        _allowClose = true;
        if (_slots != null) foreach (var slot in _slots) slot.Close(deleteSettings);
        DisposeGadget();
        if (deleteSettings) _gadgetSettings?.DeleteFile();
        else _gadgetSettings?.Flush();
        Close();
    }

    internal bool ClosedByHost => _allowClose;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Alt+F4 על בועה לא סוגר אותה בטעות; הסרה רק דרך לוח ההגדרות
        if (!_allowClose) e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _leaveTimer.Stop();
        _touchIdleTimer.Stop();
        _longPressTimer.Stop();
        _removeTimer.Stop();
        if (!_allowClose) DisposeGadget(); // החלון נהרס מבחוץ (למשל Explorer קרס)
        base.OnClosed(e);
    }
}

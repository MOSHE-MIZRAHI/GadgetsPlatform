using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Gadgets.Host.Bubbles;
using Gadgets.Host.Interop;
using Gadgets.Host.Localization;
using Gadgets.Host.Plugins;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;
using Gadgets.Host.Tray;
using Gadgets.Sdk.Services;

namespace Gadgets.Host;

/// <summary>
/// נקודת הכניסה: מופע יחיד, טעינת הגדרות ותוספים, יצירת מנהל הבועות ואייקון המגש.
/// </summary>
public partial class App : Application
{
    private Mutex? _singleInstance;
    private SettingsStore? _store;
    private BubbleManager? _manager;
    private TrayIcon? _tray;
    private MessageWindow? _messages;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // ממשק בעברית
        var he = new CultureInfo("he-IL");
        CultureInfo.DefaultThreadCurrentUICulture = he;
        Thread.CurrentThread.CurrentUICulture = he;

        // מופע יחיד: הפעלה שנייה מבקשת מהמופע הפועל לפתוח את לוח הבקרה, ויוצאת
        _singleInstance = new Mutex(true, @"Local\GadgetsPlatform.SingleInstance", out var isNew);
        if (!isNew && OldVersion.TryReplace())
        {
            // הגרסה הישנה נסגרה: לוקחים את המופע היחיד
            _singleInstance.Dispose();
            _singleInstance = new Mutex(true, @"Local\GadgetsPlatform.SingleInstance", out isNew);
            if (!isNew) try { isNew = _singleInstance.WaitOne(3000); } catch (AbandonedMutexException) { isNew = true; }
        }
        if (!isNew)
        {
            var m = Interop.MessageWindow.ShowPanelMessage;
            if (m == 0 || !Interop.NativeMethods.PostMessage(new IntPtr(0xffff), m, IntPtr.Zero, IntPtr.Zero))
                MessageBox.Show(Loc.Get("Error_AlreadyRunning"), Loc.Get("AppName"),
                    MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            _singleInstance = null;
            Shutdown();
            return;
        }
        var autoStart = e.Args.Any(a => string.Equals(a, Tray.StartupManager.AutoStartArg, StringComparison.OrdinalIgnoreCase));

        InstallCrashHandlers();
        Logger.Info("---- הפעלה ----");
        Tray.StartupManager.FollowCurrentExe();

        _store = new SettingsStore();
        _store.Load();
        Themes.ThemeManager.UseSystemAccent = _store.Current.UseWindowsAccent;
        Themes.ThemeManager.Apply(_store.Current.Theme);

        // מצב חיסכון בזיכרון: כל בועה (חוץ מ-HTML) ולוח הבקרה מצוירים בתוכנה, ראו BubbleWindow.OnSourceInitialized.
        // לא קובעים זאת לכל התהליך, כי אז גאדג'טי HTML (WebView2) נשארים ריקים.

        BuiltInPlugins.Prepare();
        var catalog = new PluginCatalog();
        catalog.Scan();

        var services = new HostServices();
        services.Add<ISystemInfoService>(new SystemInfoService());

        _manager = new BubbleManager(_store, catalog, services);
        services.Add<IBubblesService>(new BubblesService(_manager));
        _tray = new TrayIcon(_manager, ExitApp);

        _messages = new MessageWindow();
        _messages.ExplorerRestarted += () => _manager.OnExplorerRestarted();
        _messages.ShowPanelRequested += () => _tray.ShowPanel();
        _messages.ExitRequested += ExitApp;
        var hotkeys = new HotkeyService(_messages, _store, () => _manager.ToggleAll(), () => _tray.ShowPanel());
        hotkeys.RegisterAll();

        _manager.RestoreAll();

        // הפעלה ראשונה: לא פותחים אף בועה אוטומטית. מסבירים איפה האייקון ופותחים את לוח הבקרה והסיור
        if (!_store.Current.FirstRunDone)
        {
            _store.Current.FirstRunDone = true;
            _store.RequestSave();
            _tray.ShowBalloon(Loc.Get("Tray_Running"));
            _tray.ShowPanel("gadgets", tour: !_store.Current.TourDone); // בהפעלה הראשונה: לוח הבקרה וסיור מהיר
        }
        else if (!autoStart)
        {
            // פתיחה ידנית של ה-EXE (לא עם Windows): מציגים את לוח הבקרה במקום להתחיל רק במגש
            _tray.ShowPanel("gadgets");
        }
        _tray.PromoteSoon();
        RequestExit = ExitApp;
        _ = Updater.CheckOnStartupAsync(_store);

        MemoryTrimmer.Start();

        if (catalog.Errors.Count > 0)
            _tray.ShowBalloon(string.Join(Environment.NewLine, catalog.Errors), System.Windows.Forms.ToolTipIcon.Warning);
    }

    /// <summary>
    /// בידוד קריסות: חריגה שמקורה בתוסף מוצגת בבועה שלו בלבד, והמארח ממשיך לרוץ.
    /// </summary>
    private void InstallCrashHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            if (_manager?.TryRouteCrash(args.Exception) == true)
            {
                args.Handled = true;
                return;
            }
            Logger.Error("חריגה לא מטופלת בחוט הממשק", args.Exception);
            args.Handled = true; // תוכנת מגש עדיף שתמשיך לרוץ; השגיאה נרשמת ביומן
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Logger.Error("חריגה קטלנית בחוט רקע", args.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_manager?.TryRouteCrash(args.Exception) != true)
                    Logger.Error("חריגה במשימת רקע", args.Exception);
            });
            args.SetObserved();
        };
    }

    /// <summary>יציאה מסודרת מבחוץ (למשל אחרי הורדת עדכון).</summary>
    public static Action? RequestExit;

    private void ExitApp()
    {
        Logger.Info("יציאה");
        MemoryTrimmer.Stop();
        _messages?.Dispose();
        _manager?.Dispose();
        _tray?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _store?.SaveNow();
        _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        // כיבוי/התנתקות של Windows: שומרים הכל מיד
        _manager?.Dispose();
        base.OnSessionEnding(e);
    }
}

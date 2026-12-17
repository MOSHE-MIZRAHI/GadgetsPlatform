using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Gadgets.Host.Bubbles;
using Gadgets.Host.Interop;
using Gadgets.Host.Localization;
using Gadgets.Host.Plugins;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;
using Gadgets.Host.Themes;
using Gadgets.Host.Tray;

namespace Gadgets.Host.Panel;

/// <summary>
/// לוח הבקרה: חלון התוכנה הראשי. ארבעה עמודים: גאדג'טים, ערכות נושא, הגדרות, אודות.
/// נבנה בקוד (לא XAML) כדי שהעמודים יתעדכנו בקלות לפי מצב הבועות.
/// סגירת החלון משחררת אותו מהזיכרון; התוכנה ממשיכה לרוץ במגש.
/// </summary>
internal sealed class ControlPanelWindow : Window
{
    private readonly BubbleManager _mgr;
    private readonly TrayIcon _tray;
    private readonly ContentControl _page = new();
    private Grid _root = null!;
    private Border? _tour;
    private readonly Dictionary<string, RadioButton> _nav = [];
    private string _current = "gadgets";

    private static ResourceDictionary? s_styles;

    public ControlPanelWindow(BubbleManager mgr, TrayIcon tray)
    {
        _mgr = mgr;
        _tray = tray;
        Title = Loc.Get("Panel_Title") + " · " + Loc.Get("AppName");
        // גרירת קובץ zip של תוסף לחלון מתקינה אותו
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetData(DataFormats.FileDrop) is string[] f && f.Any(x => x.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += OnDropFiles;
        Icon = AppIcon.Image;
        Width = 900;
        Height = 620;
        MinWidth = 700;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Maximized; // נפתח על כל המסך
        // החלון כולו RTL: כפתורי המזעור, ההגדלה והסגירה בצד שמאל, כמו בתוכנות בעברית
        FlowDirection = FlowDirection.RightToLeft;
        FontFamily = (FontFamily)FindResource("UiFont");
        SetResourceReference(BackgroundProperty, "WindowBackground");
        SetResourceReference(ForegroundProperty, "TextBrush");
        Resources.MergedDictionaries.Add(Styles);

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // --- ניווט (בצד ימין, כי החלון RTL) ---
        var side = new Border { Padding = new Thickness(14, 20, 14, 14) };
        side.SetResourceReference(Border.BackgroundProperty, "CardFill");
        var nav = new StackPanel();
        var logo = new DockPanel { Margin = new Thickness(6, 0, 6, 18) };
        var logoImg = new Image { Source = AppIcon.Image, Width = 34, Height = 34, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(logoImg, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(logoImg, Dock.Left); // ב-RTL: Left = ימין
        logo.Children.Add(logoImg);
        logo.Children.Add(new TextBlock { Text = Loc.Get("AppName"), FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        nav.Children.Add(logo);
        AddNav(nav, "gadgets", "", "Panel_NavGadgets");
        AddNav(nav, "profiles", "", "Panel_Profiles");
        AddNav(nav, "themes", "", "Panel_NavThemes");
        AddNav(nav, "settings", "", "Panel_NavSettings");
        AddNav(nav, "about", "", "Panel_NavAbout");
        // בתחתית הסרגל: שם התוכנה, הגרסה והקרדיט
        var sideDock = new DockPanel();
        var credit = new StackPanel { Margin = new Thickness(6, 10, 6, 0) };
        var appVer = Assembly.GetExecutingAssembly().GetName().Version;
        credit.Children.Add(new TextBlock { Text = $"{Loc.Get("AppName")} {appVer?.Major}.{appVer?.Minor}.{appVer?.Build}", FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        credit.Children.Add(new TextBlock { Text = Loc.Get("Panel_Credit"), FontSize = 11.5, Foreground = Subtle(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        DockPanel.SetDock(credit, Dock.Bottom);
        sideDock.Children.Add(credit);
        sideDock.Children.Add(nav);
        side.Child = sideDock;
        root.Children.Add(side);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _page,
            Padding = new Thickness(28, 22, 28, 22),
            PanningMode = PanningMode.VerticalOnly, // גלילה באצבע במסך מגע
        };
        SmoothScroll.Attach(scroll);
        // בלי "קפיצה" של כל החלון כשמגיעים לסוף הגלילה במגע
        ManipulationBoundaryFeedback += (_, e) => e.Handled = true;
        // באנר "נא לא להפריע" מעל התוכן, ומתחתיו העמוד
        var main = new DockPanel();
        _dndBanner = BuildDndBanner();
        DockPanel.SetDock(_dndBanner, Dock.Top);
        main.Children.Add(_dndBanner);
        main.Children.Add(scroll);
        Grid.SetColumn(main, 1);
        root.Children.Add(main);
        UpdateDndBanner();
        _mgr.ContextChanged += UpdateDndBanner;
        _root = root;
        root.FlowDirection = FlowDirection.RightToLeft;
        Content = root;

        _mgr.BubblesChanged += OnBubblesChanged;
        ThemeManager.Changed += OnThemeChanged;
        SourceInitialized += (_, _) =>
        {
            ApplyTitleBarTheme();
            if (_mgr.Settings.LowMemoryRendering && PresentationSource.FromVisual(this) is HwndSource src && src.CompositionTarget is { } target)
                target.RenderMode = RenderMode.SoftwareOnly; // חיסכון בזיכרון
        };
        Navigate("gadgets");
    }

    // =====================================================================
    // ניווט
    // =====================================================================

    private void AddNav(System.Windows.Controls.Panel parent, string id, string glyph, string key)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 0) });
        content.Children.Add(new TextBlock { Text = Loc.Get(key), FontSize = 14, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
        var rb = new RadioButton { Content = content, GroupName = "nav", Style = (Style)Styles["NavItem"] };
        rb.Checked += (_, _) => Navigate(id);
        _nav[id] = rb;
        parent.Children.Add(rb);
    }

    public void Navigate(string id)
    {
        _current = id;
        if (_nav.TryGetValue(id, out var rb) && rb.IsChecked != true) rb.IsChecked = true;
        _page.Content = id switch
        {
            "themes" => BuildThemesPage(),
            "profiles" => BuildProfilesPage(),
            "settings" => BuildSettingsPage(),
            "about" => BuildAboutPage(),
            _ => BuildGadgetsPage(),
        };
    }

    private void OnBubblesChanged()
    {
        // כמה שינויים ברצף (למשל שחזור) מתאחדים לרענון אחד
        if (_current == "gadgets" && IsVisible)
            Dispatcher.BeginInvoke(() => { if (_current == "gadgets") Navigate("gadgets"); }, DispatcherPriority.Background);
    }

    private void OnThemeChanged(Theme t)
    {
        ApplyTitleBarTheme();
        Navigate(_current); // חלק מהצבעים נקבעים בבנייה, לכן בונים את העמוד מחדש
    }

    // =====================================================================
    // עמוד גאדג'טים
    // =====================================================================

    private UIElement BuildGadgetsPage()
    {
        var page = new StackPanel();
        page.Children.Add(PageHeader("Panel_GadgetsTitle", "Panel_GadgetsSubtitle"));

        var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        tools.Children.Add(Button(Loc.Get(_mgr.IsHiddenByUser ? "Tray_ShowAll" : "Tray_HideAll"), () => { _mgr.ToggleAll(); Navigate("gadgets"); }));
        tools.Children.Add(Button(Loc.Get("Tray_ReloadPlugins"), () =>
        {
            _mgr.Catalog.Scan();
            Navigate("gadgets");
            _tray.ShowBalloon(Loc.Format("Tray_PluginsReloaded", _mgr.Catalog.All.Count, _mgr.Catalog.Errors.Count));
        }));
        tools.Children.Add(Button(Loc.Get("Tray_OpenPluginsFolder"), () => OpenPath(PluginCatalog.UserDirectory, isFolder: true)));
        tools.Children.Add(Button(Loc.Get("Panel_NewGroup"), () => { if (_editGroup != null) { _editGroup = null; _groupPick.Clear(); _groupBuilder = true; } else _groupBuilder = !_groupBuilder; Navigate("gadgets"); }, accent: _groupBuilder && _editGroup == null));
        if (_mgr.BubbleCount > 0)
            tools.Children.Add(ConfirmButton(Loc.Get("Panel_RemoveAll"), () => { _mgr.RemoveAllBubbles(); Navigate("gadgets"); }));
        page.Children.Add(tools);
        if (_groupBuilder) page.Children.Add(GroupBuilder());
        if (_mgr.Groups.Any()) page.Children.Add(GroupList());

        // חיפוש חי לפי שם ותיאור (בלי לבנות את העמוד מחדש, כדי שהתיבה לא תאבד את הפוקוס)
        var (searchBox, search) = SearchField(_search, Loc.Get("Panel_Search"));
        page.Children.Add(searchBox);

        // חמש קטגוריות קבועות בלשוניות; קטגוריות של תוספים חיצוניים מצטרפות אחריהן
        var cats = Categories.Concat(_mgr.Catalog.All.Select(CategoryOf).Where(c => !Categories.Contains(c)).Distinct().OrderBy(c => c)).ToList();
        if (_category.Length > 0 && !cats.Contains(_category)) _category = "";
        var tabs = new WrapPanel { Margin = new Thickness(0, 4, 0, 12) };
        foreach (var c in new[] { "" }.Concat(cats))
        {
            var count = _mgr.Catalog.All.Count(p => c.Length == 0 || CategoryOf(p) == c);
            if (count == 0 && c.Length > 0) continue;
            var tab = new RadioButton
            {
                Content = $"{(c.Length == 0 ? Loc.Get("Panel_CategoryAll") : c)} ({count})",
                GroupName = "gadgetCategory", IsChecked = c == _category, MinWidth = 90, Margin = new Thickness(0, 0, 6, 6),
            };
            if (TryFindResource("BubblePill") is Style st) tab.Style = st;
            var value = c;
            tab.Checked += (_, _) => { _category = value; Navigate("gadgets"); };
            tabs.Children.Add(tab);
        }
        page.Children.Add(tabs);

        var sections = new List<(TextBlock header, WrapPanel wrap, List<(Border card, PluginInfo p)> cards)>();
        foreach (var group in _mgr.Catalog.All.Where(p => _category.Length == 0 || CategoryOf(p) == _category)
                     .GroupBy(CategoryOf).OrderBy(g => cats.IndexOf(g.Key)))
        {
            var header = new TextBlock
            {
                Text = group.Key,
                FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 2, 8),
                Foreground = Subtle(),
            };
            page.Children.Add(header);
            var wrap = new WrapPanel();
            var cards = new List<(Border, PluginInfo)>();
            foreach (var p in group.OrderBy(p => p.Manifest.Name))
            {
                var card = GadgetCard(p);
                cards.Add((card, p));
                wrap.Children.Add(card);
            }
            page.Children.Add(wrap);
            sections.Add((header, wrap, cards));
        }
        var empty = new TextBlock { Text = Loc.Get("Panel_SearchEmpty"), FontSize = 13, Foreground = Subtle(), Margin = new Thickness(2, 8, 2, 8), Visibility = Visibility.Collapsed };
        page.Children.Add(empty);

        void Filter()
        {
            _search = search.Text;
            var q = search.Text.Trim();
            var any = false;
            foreach (var (header, wrap, cards) in sections)
            {
                var shown = 0;
                foreach (var (card, p) in cards)
                {
                    var match = q.Length == 0
                        || p.Manifest.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || p.Manifest.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || p.Manifest.Id.Contains(q, StringComparison.OrdinalIgnoreCase);
                    card.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                    if (match) shown++;
                }
                header.Visibility = wrap.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
                any |= shown > 0;
            }
            empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        }
        search.TextChanged += (_, _) => Filter();
        Filter();
        if (_search.Length > 0) Dispatcher.BeginInvoke(() => { search.Focus(); search.CaretIndex = search.Text.Length; }, DispatcherPriority.Input);
        return page;
    }

    /// <summary>הקטגוריות הקבועות של לוח הבקרה, לפי הסדר.</summary>
    private static readonly string[] Categories = ["מערכת וחומרה", "מדיה ושמע", "תצוגה וכלים חזותיים", "פרודוקטיביות וטקסט", "רשת וכלים"];
    private string _category = "";
    private static string CategoryOf(PluginInfo p) => string.IsNullOrWhiteSpace(p.Manifest.Category) ? "כללי" : p.Manifest.Category.Trim();

    // ---------- פרופילים ----------

    private string _search = "";

    private UIElement BuildProfilesPage()
    {
        var page = new StackPanel();
        page.Children.Add(PageHeader("Panel_Profiles", "Panel_ProfilesHint"));
        page.Children.Add(ProfilesCard());
        return page;
    }

    // ---------- באנר "נא לא להפריע" ----------

    private Border _dndBanner = null!;
    private bool _dndDismissed;

    private Border BuildDndBanner()
    {
        var row = new DockPanel();
        var close = new Button { Content = "✕", Padding = new Thickness(8, 2, 8, 2), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = Loc.Get("Bubble_Close") };
        close.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        close.Click += (_, _) => { _dndDismissed = true; UpdateDndBanner(); };
        DockPanel.SetDock(close, Dock.Right);
        row.Children.Add(close);
        // Windows לא מאפשר לתוכנה לכבות את "נא לא להפריע" בעצמה, אז הכפתור פותח ישר את המתג בהגדרות של Windows
        var off = new Button { Content = Loc.Get("Panel_DndTurnOff"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 4, 0), Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        off.Click += (_, _) =>
        {
            var uri = Environment.OSVersion.Version.Build >= 22000 ? "ms-settings:notifications" : "ms-settings:quiethours";
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
        };
        DockPanel.SetDock(off, Dock.Right);
        row.Children.Add(off);
        row.Children.Add(new TextBlock { Text = "🌙  " + Loc.Get("Panel_DndBanner"), FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        return new Border
        {
            Child = row, Padding = new Thickness(16, 10, 12, 10), Margin = new Thickness(20, 14, 20, 0), CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xC1, 0x5E)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xA0, 0xFF, 0xC1, 0x5E)), BorderThickness = new Thickness(1),
        };
    }

    private void UpdateDndBanner()
    {
        var on = _mgr.DndDemoting;
        if (!on) _dndDismissed = false; // בפעם הבאה ש"נא לא להפריע" יופעל, הבאנר יופיע שוב
        _dndBanner.Visibility = on && !_dndDismissed ? Visibility.Visible : Visibility.Collapsed;
    }


    /// <summary>פרופילים: שמירת הסידור הנוכחי בשם, ומעבר בין סידורים שמורים.</summary>
    private UIElement ProfilesCard()
    {
        var stack = new StackPanel();

        var saveRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var name = new TextBox { MinWidth = 200, FontSize = 13, Padding = new Thickness(6, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center };
        var save = Button(Loc.Get("Panel_ProfileSave"), () =>
        {
            if (name.Text.Trim().Length == 0) return;
            _mgr.SaveProfile(name.Text);
            Navigate("profiles");
        }, accent: true);
        save.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(save, Dock.Right);
        saveRow.Children.Add(save);
        saveRow.Children.Add(RoundInput(name));
        stack.Children.Add(saveRow);

        foreach (var p in _mgr.Settings.Profiles.ToList())
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var n = p.Name;
            buttons.Children.Add(Button(Loc.Get("Panel_ProfileLoad"), () => { _mgr.LoadProfile(n); Navigate("profiles"); }));
            buttons.Children.Add(ConfirmButton(Loc.Get("Panel_Remove"), () => { _mgr.DeleteProfile(n); Navigate("profiles"); }));
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);
            row.Children.Add(new TextBlock { Text = $"🗂 {p.Name}  ·  {Loc.Format("Panel_ProfileCount", p.Bubbles.Count)}", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(row);
        }
        var card = Card(stack);
        card.Margin = new Thickness(0, 0, 14, 18);
        card.MaxWidth = 680;
        card.HorizontalAlignment = HorizontalAlignment.Left;
        return card;
    }

    // ---------- התקנת תוסף בגרירת zip ----------

    private void OnDropFiles(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        var installed = new List<string>();
        foreach (var f in files.Where(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
        {
            try { installed.Add(PluginInstaller.Install(f)); }
            catch (Exception ex)
            {
                Logger.Warn($"התקנת התוסף {f} נכשלה: {ex.Message}");
                MessageBox.Show(this, Loc.Format("Panel_InstallFailed", Path.GetFileName(f), ex.Message), Loc.Get("AppName"),
                    MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            }
        }
        if (installed.Count == 0) return;
        _mgr.Catalog.Scan();
        _category = "";
        Navigate("gadgets");
        _tray.ShowBalloon(Loc.Format("Panel_Installed", string.Join(", ", installed)));
    }

    // ---------- בועה משולבת ----------
    private bool _groupBuilder;
    private readonly List<string> _groupPick = [];
    private string _groupLayout = GroupLayouts.Row;
    private BubbleWindow? _editGroup; // בועה משולבת שנמצאת בעריכה (null = יצירת חדשה)

    /// <summary>בונה בועה משולבת: בחירת 2 עד 12 גאדג'טים וצורת תצוגה.</summary>
    private UIElement GroupBuilder()
    {
        var stack = new StackPanel();
        if (_editGroup != null && !_mgr.Groups.Contains(_editGroup)) _editGroup = null;
        var editing = _editGroup?.State.Members?.Select(m => m.GadgetId).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        stack.Children.Add(new TextBlock { Text = Loc.Get(_editGroup != null ? "Panel_EditGroup" : "Panel_NewGroup"), FontSize = 15, FontWeight = FontWeights.SemiBold });
        stack.Children.Add(new TextBlock { Text = Loc.Get("Panel_GroupPick"), FontSize = 12.5, Foreground = Subtle(), Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap });

        _groupPick.RemoveAll(id => _mgr.Catalog.Find(id) is null);
        Button create = null!;
        var limitError = new TextBlock
        {
            Text = "⚠ " + Loc.Get("Panel_GroupLimit"), FontSize = 13, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed,
        };
        limitError.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
        stack.Children.Add(limitError);
        var (groupSearchBox, groupSearch) = SearchField("", Loc.Get("Panel_Search"));
        stack.Children.Add(groupSearchBox);
        var picks = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var boxes = new List<CheckBox>();
        var order = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        var orderRows = new List<Border>();
        var dragFrom = -1;
        foreach (var p in _mgr.Catalog.All.OrderBy(p => p.Manifest.Category).ThenBy(p => p.Manifest.Name))
        {
            var m = p.Manifest;
            var blocked = !m.AllowMultiple && _mgr.IsGadgetOpen(m.Id) && !editing.Contains(m.Id);
            var cb = new CheckBox
            {
                Content = $"{(m.Icon.Length <= 4 ? m.Icon : "◻")} {m.Name}",
                IsChecked = _groupPick.Contains(m.Id),
                IsEnabled = !blocked,
                Width = 250,
                Margin = new Thickness(0, 0, 10, 6),
                ToolTip = blocked ? Loc.Get("Panel_GroupAlreadyOpen") : m.Description,
            };
            if (TryFindResource("BubbleToggle") is Style st) cb.Style = st;
            cb.FontSize = 12.5;
            var id = m.Id;
            cb.Checked += (_, _) =>
            {
                if (_groupPick.Count >= GroupLayouts.MaxMembers)
                {
                    // עד 12 גאדג'טים בבועה: מבטלים את הסימון ומציגים הודעה
                    cb.IsChecked = false;
                    limitError.Visibility = Visibility.Visible;
                    return;
                }
                limitError.Visibility = Visibility.Collapsed;
                if (!_groupPick.Contains(id)) _groupPick.Add(id);
                create.IsEnabled = _groupPick.Count >= 2;
                RenderOrder();
            };
            cb.Unchecked += (_, _) => { _groupPick.Remove(id); create.IsEnabled = _groupPick.Count >= 2; if (_groupPick.Count < GroupLayouts.MaxMembers) limitError.Visibility = Visibility.Collapsed; RenderOrder(); };
            cb.Tag = m;
            boxes.Add(cb);
            picks.Children.Add(cb);
        }
        stack.Children.Add(picks);
        groupSearch.TextChanged += (_, _) =>
        {
            var q = groupSearch.Text.Trim();
            foreach (var b in boxes)
            {
                var gm = (Gadgets.Sdk.GadgetManifest)b.Tag;
                b.Visibility = q.Length == 0 || gm.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || gm.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                    ? Visibility.Visible : Visibility.Collapsed;
            }
        };

        // סדר הגאדג'טים בבועה: הראשון מופיע ראשון (מימין, או למעלה, או כראשי / כלשונית הראשונה)
        stack.Children.Add(new TextBlock { Text = Loc.Get("Panel_GroupOrder"), FontSize = 13, Margin = new Thickness(0, 0, 0, 2) });
        stack.Children.Add(new TextBlock { Text = Loc.Get("Panel_GroupOrderHint"), FontSize = 12, Foreground = Subtle(), Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(order);
        // גרירה: מחזיקים שורה וגוררים אותה למקום אחר; השורה שעליה היא תנחת מסומנת ברקע
        int TargetIndex(DragEventArgs e)
        {
            for (var i = 0; i < orderRows.Count; i++)
            {
                var y = e.GetPosition(orderRows[i]).Y;
                if (y < orderRows[i].ActualHeight) return i;
            }
            return orderRows.Count - 1;
        }
        void Mark(int target)
        {
            for (var i = 0; i < orderRows.Count; i++)
            {
                orderRows[i].SetResourceReference(Border.BackgroundProperty, i == target && target != dragFrom ? "AccentSoftBrush" : "ControlFill");
            }
        }
        order.AllowDrop = true;
        order.Background = Brushes.Transparent;
        order.DragOver += (_, e) =>
        {
            if (dragFrom < 0) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
            e.Effects = DragDropEffects.Move;
            Mark(TargetIndex(e));
            e.Handled = true;
        };
        order.DragLeave += (_, _) => Mark(-1);
        order.Drop += (_, e) =>
        {
            var to = TargetIndex(e);
            if (dragFrom >= 0 && to != dragFrom && to >= 0 && to < _groupPick.Count)
            {
                var item = _groupPick[dragFrom];
                _groupPick.RemoveAt(dragFrom);
                _groupPick.Insert(to, item);
            }
            dragFrom = -1;
            RenderOrder();
            e.Handled = true;
        };

        void RenderOrder()
        {
            order.Children.Clear();
            orderRows.Clear();
            for (var i = 0; i < _groupPick.Count; i++)
            {
                var gm = _mgr.Catalog.Find(_groupPick[i])?.Manifest;
                if (gm is null) continue;
                var idx = i;
                // כרטיס נקי: ידית גרירה, מספר בעיגול ושם. החצים מופיעים בקצה השורה רק כשהעכבר עליה
                var line = new DockPanel { LastChildFill = true };
                var up = Button("▲", () => { (_groupPick[idx - 1], _groupPick[idx]) = (_groupPick[idx], _groupPick[idx - 1]); RenderOrder(); });
                var down = Button("▼", () => { (_groupPick[idx + 1], _groupPick[idx]) = (_groupPick[idx], _groupPick[idx + 1]); RenderOrder(); });
                up.ToolTip = Loc.Get("Panel_MoveUp"); down.ToolTip = Loc.Get("Panel_MoveDown");
                up.Padding = down.Padding = new Thickness(8, 0, 8, 0);
                up.FontSize = down.FontSize = 10.5;
                up.Margin = down.Margin = new Thickness(4, 0, 0, 0);
                var arrows = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0, VerticalAlignment = VerticalAlignment.Center };
                if (i > 0) arrows.Children.Add(up);
                if (i < _groupPick.Count - 1) arrows.Children.Add(down);
                DockPanel.SetDock(arrows, Dock.Right); // ב-RTL: Right = קצה השורה (שמאל)
                line.Children.Add(arrows);
                var start = new StackPanel { Orientation = Orientation.Horizontal };
                start.Children.Add(new TextBlock { Text = "⠿", FontSize = 16, Foreground = Subtle(), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0), Cursor = System.Windows.Input.Cursors.SizeAll, ToolTip = Loc.Get("Panel_DragHint") });
                var badge = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                badge.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
                start.Children.Add(badge);
                start.Children.Add(new TextBlock { Text = $"{(gm.Icon.Length <= 4 ? gm.Icon : "◻")} {gm.Name}", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                line.Children.Add(start);
                var row = new Border { Child = line, CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 5), Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand };
                row.SetResourceReference(Border.BackgroundProperty, "ControlFill");
                row.MouseEnter += (_, _) => arrows.Opacity = 1;
                row.MouseLeave += (_, _) => arrows.Opacity = 0;
                System.Windows.Point? press = null;
                row.PreviewMouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not DependencyObject d || !IsInsideButton(d, row)) press = e.GetPosition(order); };
                row.PreviewMouseLeftButtonUp += (_, _) => press = null;
                row.PreviewMouseMove += (_, e) =>
                {
                    if (press is not System.Windows.Point p0 || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
                    var p = e.GetPosition(order);
                    if (Math.Abs(p.Y - p0.Y) < 4 && Math.Abs(p.X - p0.X) < 4) return;
                    press = null;
                    dragFrom = idx;
                    row.Opacity = 0.5;
                    DragDrop.DoDragDrop(row, "group-order", DragDropEffects.Move);
                    row.Opacity = 1;
                    if (dragFrom >= 0) { dragFrom = -1; Mark(-1); } // השחרור היה מחוץ לרשימה
                };
                orderRows.Add(row);
                order.Children.Add(row);
            }
            if (_groupPick.Count == 0)
                order.Children.Add(new TextBlock { Text = Loc.Get("Panel_GroupOrderEmpty"), FontSize = 12, Foreground = Subtle() });
        }
        RenderOrder();

        stack.Children.Add(new TextBlock { Text = Loc.Get("Group_Layout"), FontSize = 13, Margin = new Thickness(0, 0, 0, 6) });
        var layout = Choice("newGroupLayout", _groupLayout,
            GroupLayouts.All.Select(l => (l, "Group_Layout_" + l)).ToArray(), v => _groupLayout = v);
        if (layout is FrameworkElement fe) { fe.MaxWidth = 620; fe.HorizontalAlignment = HorizontalAlignment.Left; fe.Margin = new Thickness(0, 0, 0, 12); }
        stack.Children.Add(layout);

        var buttons = new WrapPanel();
        create = Button(Loc.Get(_editGroup != null ? "Panel_GroupSave" : "Panel_GroupCreate"), () =>
        {
            if (_groupPick.Count < 2) return;
            if (_editGroup != null) _mgr.UpdateGroup(_editGroup, _groupPick.ToList(), _groupLayout);
            else _mgr.AddGroup(_groupPick.ToList(), _groupLayout);
            _groupPick.Clear();
            _groupBuilder = false;
            _editGroup = null;
            Navigate("gadgets");
        }, accent: true);
        create.IsEnabled = _groupPick.Count >= 2;
        buttons.Children.Add(create);
        buttons.Children.Add(Button(Loc.Get("Bubble_Close"), () => { _groupBuilder = false; if (_editGroup != null) { _editGroup = null; _groupPick.Clear(); } Navigate("gadgets"); }));
        stack.Children.Add(buttons);
        var card = Card(stack);
        card.Margin = new Thickness(0, 0, 14, 18);
        return card;
    }

    /// <summary>רשימת הבועות המשולבות הפתוחות, עם הצגה והסרה.</summary>
    private UIElement GroupList()
    {
        var page = new StackPanel();
        page.Children.Add(new TextBlock
        {
            Text = Loc.Get("Panel_GroupsTitle"),
            FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 2, 8),
            Foreground = Subtle(),
        });
        var wrap = new WrapPanel();
        foreach (var g in _mgr.Groups.ToList())
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = "🫧 " + Loc.Get("Group_Title"), FontSize = 14.5, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI") });
            stack.Children.Add(new TextBlock
            {
                Text = g.DisplayName + " · " + Loc.Get("Group_Layout_" + (g.State.GroupLayout ?? GroupLayouts.Row)),
                FontSize = 12, TextWrapping = TextWrapping.Wrap, Height = 34,
                Margin = new Thickness(0, 6, 0, 10), Foreground = Subtle(), TextTrimming = TextTrimming.CharacterEllipsis,
            });
            var buttons = new WrapPanel();
            var bubble = g;
            buttons.Children.Add(Button(Loc.Get("Panel_Show"), () => { if (_mgr.IsHiddenByUser) _mgr.ShowAll(); bubble.Flash(); }));
            buttons.Children.Add(Button(Loc.Get("Panel_GroupEdit"), () =>
            {
                _editGroup = bubble;
                _groupPick.Clear();
                _groupPick.AddRange(bubble.State.Members!.Select(x => x.GadgetId));
                _groupLayout = bubble.State.GroupLayout ?? GroupLayouts.Row;
                _groupBuilder = true;
                Navigate("gadgets");
            }));
            buttons.Children.Add(ConfirmButton(Loc.Get("Panel_Remove"), () => _mgr.RemoveBubble(bubble)));
            stack.Children.Add(buttons);
            wrap.Children.Add(Card(stack, width: 268));
        }
        page.Children.Add(wrap);
        return page;
    }

    private Border GadgetCard(PluginInfo p)
    {
        var m = p.Manifest;
        var openCount = _mgr.BubblesOf(m.Id).Count();

        var stack = new StackPanel();
        var head = new DockPanel();
        var icon = new TextBlock { Text = m.Icon.Length <= 4 ? m.Icon : "◻", FontSize = 24, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Segoe UI Emoji") };
        DockPanel.SetDock(icon, Dock.Left); // ב-RTL: Left = תחילת השורה (ימין)
        head.Children.Add(icon);
        if (openCount > 0)
        {
            var badge = new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 2), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = openCount > 1 ? $"{Loc.Get("Panel_OpenCount")} ×{openCount}" : Loc.Get("Panel_OpenCount"), FontSize = 11 },
            };
            badge.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
        }
        head.Children.Add(new TextBlock { Text = m.Name, FontSize = 14.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        stack.Children.Add(head);

        stack.Children.Add(new TextBlock
        {
            Text = m.Description, FontSize = 12, TextWrapping = TextWrapping.Wrap, Height = 34,
            Margin = new Thickness(0, 6, 0, 10), Foreground = Subtle(), TextTrimming = TextTrimming.CharacterEllipsis,
        });

        var buttons = new WrapPanel();
        if (openCount == 0)
            buttons.Children.Add(Button(Loc.Get("Panel_Add"), () => _mgr.AddGadget(m.Id), accent: true));
        else
        {
            buttons.Children.Add(Button(Loc.Get("Panel_Show"), () => _mgr.ShowGadget(m.Id)));
            if (m.AllowMultiple) buttons.Children.Add(Button(Loc.Get("Panel_AddAnother"), () => _mgr.AddGadget(m.Id)));
            if (_mgr.BubblesOf(m.Id).Any(b => Math.Abs(b.State.Scale - 1) > 0.01))
                buttons.Children.Add(Button(Loc.Get("Panel_ResetSize"), () => _mgr.ResetScale(m.Id)));
            buttons.Children.Add(ConfirmButton(Loc.Get("Panel_Remove"), () => _mgr.RemoveGadget(m.Id)));
        }
        stack.Children.Add(buttons);

        return Card(stack, width: 268);
    }

    // =====================================================================
    // עמוד ערכות נושא
    // =====================================================================

    private UIElement BuildThemesPage()
    {
        var page = new StackPanel();
        page.Children.Add(PageHeader("Panel_ThemesTitle", "Panel_ThemesSubtitle"));
        var wrap = new WrapPanel();
        foreach (var t in ThemeManager.All) wrap.Children.Add(ThemeCard(t));
        page.Children.Add(wrap);
        return page;
    }

    private UIElement ThemeCard(Theme t)
    {
        var selected = ThemeManager.Current.Id == t.Id;

        // תצוגה מקדימה: בועה קטנה בצבעי הערכה
        var preview = new Border
        {
            Height = 96,
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(t.BorderIdle),
            Background = new LinearGradientBrush(t.FillTop, t.FillBottom, 90),
            Padding = new Thickness(14, 10, 14, 10),
        };
        var inner = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        inner.Children.Add(new TextBlock { Text = "מעבד", FontSize = 11.5, Foreground = new SolidColorBrush(t.Subtle) });
        inner.Children.Add(new TextBlock { Text = "23%", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(t.Text), FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Right });
        var bar = new Grid { Height = 5, Margin = new Thickness(0, 6, 0, 0) };
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(t.Track) });
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(t.Accent), Width = 60, HorizontalAlignment = HorizontalAlignment.Right });
        inner.Children.Add(bar);
        preview.Child = inner;

        // רקע "שולחן עבודה" מאחורי התצוגה המקדימה, כדי לראות את השקיפות
        var desk = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12),
            Background = new LinearGradientBrush(Color.FromRgb(0x5B, 0x86, 0xE5), Color.FromRgb(0xE0, 0x7A, 0x5F), 45),
            Child = preview,
        };

        var name = new TextBlock { Text = (selected ? "✓  " : "") + t.Name, FontSize = 13.5, FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(2, 10, 2, 0) };
        var stack = new StackPanel();
        stack.Children.Add(desk);
        stack.Children.Add(name);

        var btn = new Button { Content = stack, Style = (Style)Styles["CardButton"], Width = 210, Margin = new Thickness(0, 0, 14, 14) };
        if (selected) btn.SetResourceReference(Control.BorderBrushProperty, "AccentBrush");
        btn.Click += (_, _) =>
        {
            _mgr.Settings.Theme = t.Id;
            _mgr.Store.RequestSave();
            ThemeManager.Apply(t.Id);
        };
        return btn;
    }

    // =====================================================================
    // עמוד הגדרות
    // =====================================================================

    private UIElement BuildSettingsPage()
    {
        var s = _mgr.Settings;
        var page = new StackPanel { MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left }; // ב-RTL: Left = צד ימין במסך
        page.Children.Add(PageHeader("Panel_SettingsTitle", null));

        // התנהגות
        var behavior = new StackPanel();
        behavior.Children.Add(SectionTitle("Panel_Behavior"));
        behavior.Children.Add(Toggle("Tray_RunAtStartup", StartupManager.IsEnabled, StartupManager.SetEnabled));
        behavior.Children.Add(Toggle("Tray_HideOnFullscreen", s.HideOnFullscreen, v => { s.HideOnFullscreen = v; Save(); _mgr.OnSettingsChanged(); }));
        behavior.Children.Add(Toggle("Tray_SnapToEdges", s.SnapToEdges, v => { s.SnapToEdges = v; Save(); }));
        behavior.Children.Add(Toggle("Panel_FocusAssistDemote", s.FocusAssistDemote, v => { s.FocusAssistDemote = v; Save(); _mgr.ReapplyLayers(); }));
        behavior.Children.Add(Toggle("Panel_WindowsAccent", s.UseWindowsAccent, v =>
        {
            s.UseWindowsAccent = v;
            Save();
            ThemeManager.UseSystemAccent = v;
            ThemeManager.Apply(s.Theme);
        }));

        var touchValue = new TextBlock { FlowDirection = FlowDirection.LeftToRight, Foreground = Subtle(), FontSize = 12.5 };
        var touchRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(touchValue, Dock.Right);
        touchRow.Children.Add(touchValue);
        touchRow.Children.Add(new TextBlock { Text = Loc.Get("Panel_TouchIdle"), FontSize = 13 });
        behavior.Children.Add(touchRow);
        var touch = new Slider { Minimum = 2, Maximum = 10, SmallChange = 1, IsSnapToTickEnabled = true, TickFrequency = 1, Value = s.TouchIdleSeconds, Margin = new Thickness(0, 4, 0, 4) };
        if (TryFindResource("BubbleSlider") is Style ss) touch.Style = ss;
        touchValue.Text = $"{touch.Value:0}";
        touch.ValueChanged += (_, e) => { touchValue.Text = $"{e.NewValue:0}"; s.TouchIdleSeconds = e.NewValue; Save(); };
        behavior.Children.Add(touch);
        behavior.Children.Add(new TextBlock { Text = Loc.Get("Panel_DefaultLayer"), FontSize = 13, Margin = new Thickness(0, 10, 0, 6) });
        behavior.Children.Add(Choice("deflayer", s.DefaultLayer.ToString(),
            [(BubbleLayer.TopMost.ToString(), "Bubble_Layer_TopMost"), (BubbleLayer.Desktop.ToString(), "Bubble_Layer_Desktop")],
            v => { s.DefaultLayer = Enum.Parse<BubbleLayer>(v); Save(); }));
        var applyAll = Button(Loc.Get("Panel_ApplyLayerAll"), () => _mgr.SetLayerForAll(s.DefaultLayer));
        applyAll.Margin = new Thickness(0, 8, 0, 0);
        applyAll.HorizontalAlignment = HorizontalAlignment.Left;
        behavior.Children.Add(applyAll);
        page.Children.Add(Card(behavior));

        // קיצורי מקלדת
        var keys = new StackPanel();
        keys.Children.Add(SectionTitle("Panel_Hotkeys"));
        var keysError = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        keysError.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
        keys.Children.Add(HotkeyRow("Panel_HotkeyToggle", HotkeyService.ToggleId, keysError));
        keys.Children.Add(HotkeyRow("Panel_HotkeyPanel", HotkeyService.PanelId, keysError));
        keys.Children.Add(keysError);
        keys.Children.Add(new TextBlock { Text = Loc.Get("Panel_HotkeyHint"), FontSize = 11.5, Foreground = Subtle(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        page.Children.Add(Card(keys));

        // ביצועים
        var perf = new StackPanel();
        perf.Children.Add(SectionTitle("Panel_Performance"));
        perf.Children.Add(Toggle("Panel_LowMemory", s.LowMemoryRendering, v => { s.LowMemoryRendering = v; Save(); }));
        perf.Children.Add(new TextBlock { Text = Loc.Get("Panel_LowMemoryNote"), FontSize = 11.5, Foreground = Subtle(), TextWrapping = TextWrapping.Wrap });
        page.Children.Add(Card(perf));

        // מתקדם
        var adv = new StackPanel();
        adv.Children.Add(SectionTitle("Panel_Advanced"));
        adv.Children.Add(new TextBlock { Text = Loc.Get("Panel_DesktopStrategy"), FontSize = 13, Margin = new Thickness(0, 0, 0, 6) });
        adv.Children.Add(Choice("desk", s.DesktopStrategy.ToString(),
            [(DesktopStrategy.DesktopOwner.ToString(), "Panel_Desktop_Owner"), (DesktopStrategy.BottomMost.ToString(), "Panel_Desktop_Bottom")],
            v => { s.DesktopStrategy = Enum.Parse<DesktopStrategy>(v); Save(); _mgr.ReapplyLayers(); }));
        page.Children.Add(Card(adv));

        // גיבוי
        var backup = new StackPanel();
        backup.Children.Add(SectionTitle("Panel_Backup"));
        var row = new WrapPanel();
        row.Children.Add(Button(Loc.Get("Tray_ExportSettings"), _tray.ExportSettings));
        row.Children.Add(Button(Loc.Get("Tray_ImportSettings"), () => { _tray.ImportSettings(); Navigate("settings"); }));
        row.Children.Add(Button(Loc.Get("Tray_OpenLog"), () => OpenPath(Logger.LogPath, isFolder: false)));
        backup.Children.Add(row);
        page.Children.Add(Card(backup));
        return page;
    }

    private void Save() => _mgr.Store.RequestSave();

    /// <summary>
    /// שורת קיצור: שם הפעולה וכפתור שמציג את הצירוף. לחיצה על הכפתור מתחילה הקלטה:
    /// המקש הבא (עם מקשי בקרה) נקבע כקיצור. Esc מבטל, Backspace/Delete מוחק.
    /// </summary>
    private UIElement HotkeyRow(string labelKey, int id, TextBlock error)
    {
        var svc = HotkeyService.Current;
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
        var btn = new Button { MinWidth = 150, Padding = new Thickness(12, 6, 12, 6), FontSize = 12.5, FlowDirection = FlowDirection.LeftToRight, Focusable = true };
        if (TryFindResource("BubbleButton") is Style st) btn.Style = st;
        DockPanel.SetDock(btn, Dock.Right); // ב-RTL: Right = סוף השורה (שמאל)
        row.Children.Add(btn);
        row.Children.Add(new TextBlock { Text = Loc.Get(labelKey), FontSize = 13, VerticalAlignment = VerticalAlignment.Center });

        var recording = false;
        string Current() => svc?.Get(id) is { Length: > 0 } k ? k : Loc.Get("Panel_HotkeyNone");
        void Show() { btn.Content = Current(); btn.ClearValue(BackgroundProperty); }
        void Stop()
        {
            if (!recording) return;
            recording = false;
            svc?.Resume();
            Show();
        }
        void Fail(string message) { error.Text = message; error.Visibility = Visibility.Visible; }
        Show();

        btn.Click += (_, _) =>
        {
            if (recording) { Stop(); return; }
            recording = true;
            error.Visibility = Visibility.Collapsed;
            svc?.Suspend(); // כדי שהצירוף הקיים לא ייתפס על ידי Windows בזמן ההקלטה
            btn.Content = Loc.Get("Panel_HotkeyRecording");
            btn.SetResourceReference(BackgroundProperty, "AccentSoftBrush");
            btn.Focus();
        };
        btn.LostKeyboardFocus += (_, _) => Stop();
        btn.PreviewKeyDown += (_, e) =>
        {
            if (!recording) return;
            e.Handled = true;
            var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            var mods = System.Windows.Input.Keyboard.Modifiers;
            if (HotkeyGesture.IsModifierKey(key)) return; // מחכים למקש הרגיל
            if (mods == System.Windows.Input.ModifierKeys.None && key == System.Windows.Input.Key.Escape) { Stop(); return; }

            HotkeyGesture gesture = default;
            if (!(mods == System.Windows.Input.ModifierKeys.None && key is System.Windows.Input.Key.Back or System.Windows.Input.Key.Delete))
            {
                gesture = new HotkeyGesture(mods, key);
                if (!gesture.IsValid) { Fail(Loc.Get("Panel_HotkeyInvalid")); return; }
            }

            recording = false;
            svc?.Resume();
            if (svc != null && !svc.TrySet(id, gesture)) Fail(Loc.Format("Panel_HotkeyTaken", gesture.ToString()));
            Show();
        };
        return row;
    }

    // =====================================================================
    // עמוד אודות
    // =====================================================================

    private UIElement BuildAboutPage()
    {
        var page = new StackPanel { MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left }; // ב-RTL: Left = צד ימין במסך
        page.Children.Add(PageHeader("Panel_AboutTitle", null));

        var info = new StackPanel();
        var big = new Image { Source = AppIcon.Image, Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        RenderOptions.SetBitmapScalingMode(big, BitmapScalingMode.HighQuality);
        info.Children.Add(big);
        info.Children.Add(new TextBlock { Text = Loc.Get("AppName"), FontSize = 20, FontWeight = FontWeights.SemiBold });
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        info.Children.Add(new TextBlock { Text = Loc.Format("Panel_Version", $"{ver?.Major}.{ver?.Minor}.{ver?.Build}"), Foreground = Subtle(), Margin = new Thickness(0, 4, 0, 0) });
        var tourBtn = Button(Loc.Get("Panel_StartTour"), StartTour, accent: true);
        tourBtn.HorizontalAlignment = HorizontalAlignment.Left;
        tourBtn.Margin = new Thickness(0, 12, 0, 0);
        info.Children.Add(new TextBlock { Text = Loc.Get("Panel_Author"), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) });
        info.Children.Add(tourBtn);
        var toggleKey = HotkeyService.Current?.Get(HotkeyService.ToggleId);
        if (!string.IsNullOrEmpty(toggleKey))
            info.Children.Add(new TextBlock { Text = Loc.Format("Panel_Hotkey", toggleKey), Foreground = Subtle(), Margin = new Thickness(0, 6, 0, 0) });
        page.Children.Add(Card(info));
        page.Children.Add(UpdatesCard());

        var paths = new StackPanel();
        paths.Children.Add(SectionTitle("Panel_Paths"));
        paths.Children.Add(PathRow("Panel_SettingsFolder", SettingsStore.AppDataRoot, true));
        paths.Children.Add(PathRow("Panel_PluginsFolder", PluginCatalog.UserDirectory, true));
        paths.Children.Add(PathRow("Panel_LogFile", Logger.LogPath, false));
        page.Children.Add(Card(paths));
        return page;
    }

    private UIElement UpdatesCard()
    {
        var s = _mgr.Store.Current;
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("Update_Title"));
        var status = new TextBlock { Text = Loc.Get("Update_Hint"), Foreground = Subtle(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        stack.Children.Add(status);
        Button? btn = null;
        btn = Button(Loc.Get("Update_Check"), async () =>
        {
            btn!.IsEnabled = false;
            status.Text = Loc.Get("Update_Checking");
            var info = await Updater.CheckAsync(s);
            _mgr.Store.RequestSave();
            btn.IsEnabled = true;
            if (info == null) status.Text = Loc.Get("Update_NoConnection");
            else if (info.Version <= Updater.Current) status.Text = Loc.Format("Update_UpToDate", Updater.Current);
            else { status.Text = Loc.Format("Update_Available", info.Version, Updater.Current); Updater.Offer(info, _mgr.Store, manual: true); }
        }, accent: true);
        btn.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(btn);
        stack.Children.Add(Toggle("Update_Auto", s.AutoCheckUpdates, v => { s.AutoCheckUpdates = v; s.SkippedUpdate = null; Save(); }));
        return Card(stack);
    }

    private UIElement PathRow(string key, string path, bool isFolder)
    {
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
        var open = Button(Loc.Get("Panel_Open"), () => OpenPath(path, isFolder));
        DockPanel.SetDock(open, Dock.Right); // ב-RTL: Right = סוף השורה (שמאל)
        row.Children.Add(open);
        var texts = new StackPanel();
        texts.Children.Add(new TextBlock { Text = Loc.Get(key), FontSize = 13 });
        texts.Children.Add(new TextBlock { Text = path, FontSize = 11.5, Foreground = Subtle(), FlowDirection = FlowDirection.LeftToRight, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Right });
        row.Children.Add(texts);
        return row;
    }

    // =====================================================================
    // רכיבים
    // =====================================================================

    private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private Brush Subtle() => (Brush)FindResource("SubtleTextBrush");

    private UIElement PageHeader(string titleKey, string? subtitleKey)
    {
        var s = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        s.Children.Add(new TextBlock { Text = Loc.Get(titleKey), FontSize = 24, FontWeight = FontWeights.SemiBold });
        if (subtitleKey != null)
            s.Children.Add(new TextBlock { Text = Loc.Get(subtitleKey), FontSize = 13, Margin = new Thickness(0, 4, 0, 0), Foreground = Subtle(), TextWrapping = TextWrapping.Wrap });
        return s;
    }

    private static TextBlock SectionTitle(string key) =>
        new() { Text = Loc.Get(key), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };

    /// <summary>
    /// תיבת טקסט בעיצוב הלוח: רקע שקוף-כהה לפי ערכת הנושא, טקסט קריא ופינות מעוגלות
    /// (במקום התיבה הלבנה של Windows).
    /// </summary>
    /// <summary>
    /// שורת חיפוש: תיבה מעוגלת בצבעי ערכת הנושא, טקסט עזר כשהיא ריקה, ואיקס קטן בסוף השורה שמנקה הכל.
    /// </summary>
    private (Grid box, TextBox input) SearchField(string text, string hint, double minWidth = 320, double maxWidth = 420)
    {
        var tb = new TextBox { Text = text, FontSize = 13.5, Padding = new Thickness(8, 6, 30, 6), MinWidth = minWidth, MaxWidth = maxWidth, HorizontalAlignment = HorizontalAlignment.Left };
        var hintText = new TextBlock { Text = "🔎 " + hint, FontSize = 13, Foreground = Subtle(), IsHitTestVisible = false, Margin = new Thickness(12, 7, 12, 0) };
        var clear = new Button
        {
            Content = "✕", FontSize = 11, Width = 22, Height = 22, Padding = new Thickness(0), Focusable = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, // ב-RTL: Right = סוף השורה (שמאל)
            Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = Loc.Get("Panel_ClearSearch"),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
        };
        clear.Template = FlatButtonTemplate();
        clear.SetResourceReference(ForegroundProperty, "SubtleTextBrush");
        void Sync()
        {
            hintText.Visibility = tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = tb.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        clear.Click += (_, _) => { tb.Clear(); tb.Focus(); };
        tb.TextChanged += (_, _) => Sync();
        Sync();
        var box = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        var round = RoundInput(tb);
        box.Children.Add(round);
        box.Children.Add(hintText);
        box.Children.Add(clear);
        return (box, tb);
    }

    private static bool IsInsideButton(DependencyObject d, DependencyObject stop)
    {
        for (var cur = d; cur != null && cur != stop; cur = cur is Visual ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur))
            if (cur is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    private static ControlTemplate? s_flatButton;
    private static ControlTemplate FlatButtonTemplate()
    {
        if (s_flatButton != null) return s_flatButton;
        var t = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        t.VisualTree = border;
        t.Seal();
        return s_flatButton = t;
    }

    private static Border RoundInput(TextBox tb)
    {
        tb.Background = Brushes.Transparent;
        tb.BorderThickness = new Thickness(0);
        tb.VerticalContentAlignment = VerticalAlignment.Center;
        tb.SetResourceReference(ForegroundProperty, "TextBrush");
        tb.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
        tb.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "AccentBrush");
        var b = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 1, 4, 1),
            Child = tb,
            HorizontalAlignment = tb.HorizontalAlignment,
            MinWidth = tb.MinWidth,
            MaxWidth = tb.MaxWidth,
        };
        b.SetResourceReference(Border.BackgroundProperty, "ControlFill");
        b.SetResourceReference(Border.BorderBrushProperty, "TrackBrush");
        tb.GotKeyboardFocus += (_, _) => b.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        tb.LostKeyboardFocus += (_, _) => b.SetResourceReference(Border.BorderBrushProperty, "TrackBrush");
        return b;
    }

    private static Border Card(UIElement content, double? width = null)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 14, 16, 14),
            Margin = new Thickness(0, 0, 14, 14),
            Child = content,
        };
        if (width is double w) b.Width = w;
        b.SetResourceReference(Border.BackgroundProperty, "CardFill");
        return b;
    }

    private Button Button(string text, Action onClick, bool accent = false)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 6), Padding = new Thickness(12, 6, 12, 6) };
        if (TryFindResource("BubbleButton") is Style st) b.Style = st;
        b.FontSize = 12.5;
        if (accent) b.SetResourceReference(BackgroundProperty, "AccentSoftBrush");
        b.Click += (_, _) => onClick();
        return b;
    }

    /// <summary>כפתור עם אישור כפול (לחיצה ראשונה: "לאשר? (3)").</summary>
    private Button ConfirmButton(string text, Action onConfirm)
    {
        var armed = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        Button? b = null;
        b = Button(text, () =>
        {
            if (armed) { timer.Stop(); onConfirm(); return; }
            armed = true;
            b!.Content = Loc.Format("Bubble_RemoveConfirm", 3);
            b.SetResourceReference(ForegroundProperty, "DangerBrush");
            timer.Start();
        });
        timer.Tick += (_, _) => { timer.Stop(); armed = false; b.Content = text; b.ClearValue(ForegroundProperty); };
        return b;
    }

    private UIElement Toggle(string key, bool value, Action<bool> onChange)
    {
        var cb = new CheckBox { Content = Loc.Get(key), IsChecked = value, Margin = new Thickness(0, 4, 0, 8), FontSize = 13 };
        if (TryFindResource("BubbleToggle") is Style st) cb.Style = st;
        cb.FontSize = 13;
        cb.Checked += (_, _) => onChange(true);
        cb.Unchecked += (_, _) => onChange(false);
        return cb;
    }

    private UIElement Choice(string group, string current, (string value, string key)[] options, Action<string> onChange)
    {
        var grid = new UniformGridLite(options.Length);
        foreach (var (value, key) in options)
        {
            // טקסט שנשבר לשורות במקום להיחתך, ותמיד בכיוון עברית
            var text = new TextBlock { Text = Loc.Get(key), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, FlowDirection = FlowDirection.RightToLeft };
            var rb = new RadioButton { Content = text, HorizontalContentAlignment = HorizontalAlignment.Center, GroupName = group, IsChecked = value == current, Margin = new Thickness(0, 0, 4, 0) };
            if (TryFindResource("BubblePill") is Style st) rb.Style = st;
            var v = value;
            rb.Checked += (_, _) => onChange(v);
            grid.Children.Add(rb);
        }
        return grid;
    }

    /// <summary>UniformGrid פשוט בשורה אחת.</summary>
    private sealed class UniformGridLite : System.Windows.Controls.Primitives.UniformGrid
    {
        public UniformGridLite(int columns) { Columns = columns; Rows = 1; }
    }

    private static void OpenPath(string path, bool isFolder)
    {
        try
        {
            if (isFolder) Directory.CreateDirectory(path);
            else if (!File.Exists(path)) return;
            Process.Start(new ProcessStartInfo(isFolder ? "explorer.exe" : path, isFolder ? $"\"{path}\"" : "") { UseShellExecute = true });
        }
        catch (Exception ex) { Logger.Warn($"פתיחת {path} נכשלה: {ex.Message}"); }
    }

    /// <summary>שורת כותרת כהה ב-Windows 10/11 כשערכת הנושא כהה.</summary>
    private void ApplyTitleBarTheme()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var dark = ThemeManager.Current.IsDark ? 1 : 0;
        _ = NativeMethods.DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }

    /// <summary>הצגה והבאה לקדמת המסך.</summary>
    public void ShowAndFocus(string? page = null)
    {
        if (page != null) Navigate(page);
        else Navigate(_current);
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
        Activate();
    }

    // =====================================================================
    // סיור מהיר: שכבה מעל החלון עם כרטיס הסבר לכל שלב
    // =====================================================================

    private static readonly (string emoji, string page)[] TourSteps =
        [("🫧", "gadgets"), ("➕", "gadgets"), ("✋", "gadgets"), ("⚙️", "gadgets"), ("🎨", "themes"), ("🔔", "about")];

    public void StartTour()
    {
        CloseTour(markDone: false);
        ShowTourStep(0);
    }

    private void ShowTourStep(int i)
    {
        if (_tour != null) _root.Children.Remove(_tour);
        var (emoji, page) = TourSteps[i];
        Navigate(page);

        var card = new Border
        {
            Width = 520,
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(32, 28, 32, 24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.5 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardFill");
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = emoji, FontSize = 44, FontFamily = new FontFamily("Segoe UI Emoji"), HorizontalAlignment = HorizontalAlignment.Center });
        stack.Children.Add(new TextBlock { Text = Loc.Get($"Tour_{i + 1}_Title"), FontSize = 22, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 10) });
        stack.Children.Add(new TextBlock { Text = Loc.Get($"Tour_{i + 1}_Text"), FontSize = 14.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, LineHeight = 22, Foreground = Subtle() });

        // נקודות התקדמות
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 16) };
        for (var d = 0; d < TourSteps.Length; d++)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = d == i ? 10 : 7, Height = d == i ? 10 : 7, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, d == i ? "AccentBrush" : "TrackBrush");
            dots.Children.Add(dot);
        }
        stack.Children.Add(dots);

        // סדר הכפתורים לפי כיוון ההתקדמות בעברית (מימין לשמאל): "הקודם" בימין, "הבא" בשמאל, "דילוג" באמצע
        var buttons = new DockPanel { LastChildFill = true };
        var last = i == TourSteps.Length - 1;
        var next = Button(Loc.Get(last ? "Tour_Done" : "Tour_Next") + (last ? "" : "  ←"), () => { if (last) CloseTour(true); else ShowTourStep(i + 1); }, accent: true);
        next.Margin = new Thickness(0);
        DockPanel.SetDock(next, Dock.Right); // ב-RTL: Right = צד שמאל במסך
        if (i > 0)
        {
            var back = Button("→  " + Loc.Get("Tour_Back"), () => ShowTourStep(i - 1));
            back.Margin = new Thickness(0);
            DockPanel.SetDock(back, Dock.Left); // ב-RTL: Left = צד ימין במסך
            buttons.Children.Add(back);
        }
        buttons.Children.Add(next);
        if (!last)
        {
            var skip = Button(Loc.Get("Tour_Skip"), () => CloseTour(true));
            skip.HorizontalAlignment = HorizontalAlignment.Center;
            skip.Margin = new Thickness(0);
            buttons.Children.Add(skip);
        }
        else buttons.Children.Add(new Border());
        stack.Children.Add(buttons);
        card.Child = stack;

        _tour = new Border { Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), Child = card };
        Grid.SetColumnSpan(_tour, 2);
        _root.Children.Add(_tour);
        next.Focus();
    }

    private void CloseTour(bool markDone)
    {
        if (_tour != null)
        {
            _root.Children.Remove(_tour);
            _tour = null;
        }
        if (markDone && !_mgr.Settings.TourDone)
        {
            _mgr.Settings.TourDone = true;
            Save();
        }
        if (markDone) Navigate("gadgets");
    }

    /// <summary>סגירה אמיתית (ביציאה מהתוכנה).</summary>
    public void CloseForExit()
    {
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _mgr.BubblesChanged -= OnBubblesChanged;
        _mgr.ContextChanged -= UpdateDndBanner;
        ThemeManager.Changed -= OnThemeChanged;
        base.OnClosed(e);
    }

    // =====================================================================
    // סגנונות של לוח הבקרה
    // =====================================================================

    private static ResourceDictionary Styles => s_styles ??= (ResourceDictionary)XamlReader.Parse("""
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style x:Key="NavItem" TargetType="RadioButton">
            <Setter Property="Foreground" Value="{DynamicResource TextBrush}" />
            <Setter Property="Cursor" Value="Hand" />
            <Setter Property="Focusable" Value="False" />
            <Setter Property="Margin" Value="0,2" />
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="RadioButton">
                  <Border x:Name="Bd" Background="Transparent" CornerRadius="10" Padding="12,9">
                    <Grid>
                      <Border x:Name="Bar" Width="3" CornerRadius="2" HorizontalAlignment="Right" Margin="-12,2,0,2"
                              Background="{DynamicResource AccentBrush}" Visibility="Collapsed" />
                      <ContentPresenter VerticalAlignment="Center" />
                    </Grid>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Bd" Property="Background" Value="{DynamicResource ControlFill}" />
                    </Trigger>
                    <Trigger Property="IsChecked" Value="True">
                      <Setter TargetName="Bd" Property="Background" Value="{DynamicResource ControlFillHover}" />
                      <Setter TargetName="Bar" Property="Visibility" Value="Visible" />
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style x:Key="CardButton" TargetType="Button">
            <Setter Property="Foreground" Value="{DynamicResource TextBrush}" />
            <Setter Property="Background" Value="{DynamicResource CardFill}" />
            <Setter Property="BorderBrush" Value="Transparent" />
            <Setter Property="Cursor" Value="Hand" />
            <Setter Property="Focusable" Value="False" />
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="Button">
                  <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                          BorderThickness="2" CornerRadius="16" Padding="12">
                    <ContentPresenter />
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Bd" Property="Background" Value="{DynamicResource ControlFillHover}" />
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
        </ResourceDictionary>
        """);
}

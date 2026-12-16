using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Gadgets.Host.Interop;
using Gadgets.Host.Plugins;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;

namespace Gadgets.Host.Bubbles;

/// <summary>
/// מנהל את כל הבועות: יצירה ושחזור, הסרה, הצגה/הסתרה, מסך מלא, שכבת שולחן העבודה
/// וניתוב קריסות תוספים לבועה הנכונה.
/// </summary>
internal sealed class BubbleManager : IDisposable
{
    private readonly List<BubbleWindow> _bubbles = [];
    private readonly FullscreenDetector _fullscreen = new();
    private readonly ForegroundWatcher _foreground = new();
    private readonly DispatcherTimer _topMostTimer;
    private readonly ContextWatcher _context = new();
    private readonly Dictionary<string, List<DateTime>> _respawns = [];
    private bool _hiddenByUser;
    private bool _hiddenByFullscreen;
    private int _cascade;

    public SettingsStore Store { get; }
    public PluginCatalog Catalog { get; }
    public HostServices Services { get; }
    public AppSettings Settings => Store.Current;

    /// <summary>האם הבועות מוסתרות כרגע (על ידי המשתמש או בגלל מסך מלא).</summary>
    public bool IsHidden => _hiddenByUser || _hiddenByFullscreen;
    public bool IsHiddenByUser => _hiddenByUser;

    public IReadOnlyList<BubbleWindow> Bubbles => _bubbles;

    /// <summary>נורה כשנוספה או הוסרה בועה (לעדכון לוח הבקרה).</summary>
    public event Action? BubblesChanged;

    public BubbleManager(SettingsStore store, PluginCatalog catalog, HostServices services)
    {
        Store = store;
        Catalog = catalog;
        Services = services;

        _fullscreen.Changed += _ => UpdateFullscreenVisibility();
        _fullscreen.Start();

        _foreground.ForegroundChanged += hwnd =>
        {
            // לחיצה על בועה עצמה לא נחשבת "יציאה משולחן העבודה"
            if (_bubbles.Any(b => b.Hwnd == hwnd)) return;
            var onDesktop = DesktopLayer.IsDesktopWindow(hwnd);
            foreach (var b in _bubbles) b.OnDesktopForeground(onDesktop);
        };

        _topMostTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        _topMostTimer.Tick += (_, _) => { foreach (var b in _bubbles) b.ReassertTopMost(); };
        _topMostTimer.Start();

        // מצב המחשב השתנה (מדיה, סוללה, נא לא להפריע): מחילים מחדש הצגה ושכבות
        _context.Changed += () => { ApplyVisibility(); ReapplyLayers(); ContextChanged?.Invoke(); };

        PluginErrors.Raised += ex => { if (!TryRouteCrash(ex)) Logger.Error("חריגה בתוסף לא מזוהה", ex); };
    }

    /// <summary>פותח מחדש את כל הבועות שנשמרו בהגדרות.</summary>
    public void RestoreAll()
    {
        foreach (var state in Settings.Bubbles.ToList())
        {
            if (!GadgetSettingsStore.IsSafeId(state.InstanceId) ||
                (state.Members != null && state.Members.Any(m => !GadgetSettingsStore.IsSafeId(m.InstanceId))))
            {
                Settings.Bubbles.Remove(state);
                continue;
            }
            Spawn(state);
        }
    }

    /// <summary>מוסיף בועה חדשה של גאדג'ט (מתפריט המגש). אם הגאדג'ט כבר פתוח ואינו מרובה, מעירים את הקיים.</summary>
    public void AddGadget(string gadgetId)
    {
        var plugin = Catalog.Find(gadgetId);
        if (plugin is null) return;

        // גאדג'ט שאינו מרובה עשוי להיות פתוח גם בתוך בועה משולבת
        var existing = _bubbles.FirstOrDefault(b => b.ContainsGadget(gadgetId));
        if (existing != null && !plugin.Manifest.AllowMultiple)
        {
            if (_hiddenByUser) ShowAll();
            existing.Wake();
            return;
        }

        var state = new BubbleState
        {
            InstanceId = Guid.NewGuid().ToString("N")[..12],
            GadgetId = plugin.Manifest.Id,
            Layer = Settings.DefaultLayer,
            IdleOpacity = Math.Clamp(plugin.Manifest.DefaultOpacity ?? 0.6, 0.2, 1.0),
        };
        Settings.Bubbles.Add(state);
        Store.RequestSave();
        if (_hiddenByUser) ShowAll();
        Spawn(state);
    }

    /// <summary>יוצר בועה משולבת עם 2 עד 12 גאדג'טים, בצורת התצוגה שנבחרה.</summary>
    public void AddGroup(IReadOnlyList<string> gadgetIds, string layout)
    {
        var ids = gadgetIds.Where(id => Catalog.Find(id) != null).Distinct(StringComparer.OrdinalIgnoreCase).Take(GroupLayouts.MaxMembers).ToList();
        if (ids.Count < 2) return;
        if (!GroupLayouts.All.Contains(layout)) layout = GroupLayouts.Row;
        if (ids.Count > GroupLayouts.MaxInLine && layout is GroupLayouts.Row or GroupLayouts.Column) layout = GroupLayouts.Grid;
        var state = new BubbleState
        {
            InstanceId = Guid.NewGuid().ToString("N")[..12],
            GadgetId = GroupLayouts.GroupGadgetId,
            Layer = Settings.DefaultLayer,
            GroupLayout = layout,
            Members = ids.Select(id => new GroupMember { GadgetId = Catalog.Find(id)!.Manifest.Id, InstanceId = Guid.NewGuid().ToString("N")[..12] }).ToList(),
        };
        Settings.Bubbles.Add(state);
        Store.RequestSave();
        if (_hiddenByUser) ShowAll();
        Spawn(state);
    }

    /// <summary>האם גאדג'ט פתוח כרגע באיזושהי בועה (רגילה או משולבת).</summary>
    public bool IsGadgetOpen(string gadgetId) => _bubbles.Any(b => b.ContainsGadget(gadgetId));

    /// <summary>
    /// עריכת בועה משולבת קיימת: מוסיפים/מסירים גאדג'טים ומשנים צורה. גאדג'טים שנשארים שומרים
    /// על ההגדרות שלהם (אותו InstanceId), והבועה נשארת באותו מקום ובאותו גודל.
    /// </summary>
    public void UpdateGroup(BubbleWindow w, IReadOnlyList<string> gadgetIds, string layout)
    {
        if (!w.IsGroup || w.State.Members is null) return;
        var ids = gadgetIds.Where(id => Catalog.Find(id) != null).Distinct(StringComparer.OrdinalIgnoreCase).Take(GroupLayouts.MaxMembers).ToList();
        if (ids.Count < 2) return;
        if (!GroupLayouts.All.Contains(layout)) layout = GroupLayouts.Row;
        if (ids.Count > GroupLayouts.MaxInLine && layout is GroupLayouts.Row or GroupLayouts.Column) layout = GroupLayouts.Grid;
        var old = w.State.Members;
        var members = ids.Select(id =>
            old.FirstOrDefault(m => m.GadgetId.Equals(id, StringComparison.OrdinalIgnoreCase))
            ?? new GroupMember { GadgetId = Catalog.Find(id)!.Manifest.Id, InstanceId = Guid.NewGuid().ToString("N")[..12] }).ToList();
        var state = w.State;
        w.FlushState();
        w.CloseByHost(deleteSettings: false);
        _bubbles.Remove(w);
        state.Members = members;
        state.GroupLayout = layout;
        state.ActiveIndex = 0;
        Store.SaveNow();
        Spawn(state);
    }

    /// <summary>כל הבועות המשולבות שעל המסך.</summary>
    public IEnumerable<BubbleWindow> Groups => _bubbles.Where(b => b.IsGroup);

    private void Spawn(BubbleState state)
    {
        var plugin = Catalog.Find(state.GadgetId);
        var w = new BubbleWindow(this, state, plugin);
        w.Closed += OnBubbleClosed;
        _bubbles.Add(w);
        w.Show();
        if (IsHidden && ShouldHide(w)) w.Hide();
        BubblesChanged?.Invoke();
    }

    public void RemoveBubble(BubbleWindow w)
    {
        Settings.Bubbles.Remove(w.State);
        Store.RequestSave();
        // אם הבועה שמורה בפרופיל, משאירים את קובץ ההגדרות שלה כדי שהפרופיל ייפתח כמו שנשמר
        var inProfile = Settings.Profiles.Any(p => p.Bubbles.Any(b => b.InstanceId == w.State.InstanceId));
        w.CloseByHost(deleteSettings: !inProfile);
    }

    private void OnBubbleClosed(object? sender, EventArgs e)
    {
        if (sender is not BubbleWindow w) return;
        _bubbles.Remove(w);
        BubblesChanged?.Invoke();
        if (w.ClosedByHost || !Settings.Bubbles.Contains(w.State)) return;

        // הבועה נסגרה בלי שביקשנו (למשל החלון שבבעלותו נהרס כש-Explorer קרס): יוצרים מחדש,
        // אבל לא יותר מ-3 פעמים בדקה כדי לא להיכנס ללולאה
        var id = w.State.InstanceId;
        var list = _respawns.TryGetValue(id, out var l) ? l : _respawns[id] = [];
        list.RemoveAll(t => DateTime.Now - t > TimeSpan.FromMinutes(1));
        if (list.Count >= 3)
        {
            Logger.Error($"הבועה {id} נסגרה שוב ושוב, לא נוצרת מחדש עד ההפעלה הבאה");
            return;
        }
        list.Add(DateTime.Now);
        Logger.Warn($"הבועה {id} נסגרה באופן לא צפוי, יוצרים מחדש");
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        t.Tick += (_, _) => { t.Stop(); Spawn(w.State); };
        t.Start();
    }

    /// <summary>מראה למשתמש איפה הבועות של גאדג'ט מסוים (מעיר אותן לרגע).</summary>
    public void ShowGadget(string gadgetId)
    {
        if (_hiddenByUser) ShowAll();
        foreach (var b in _bubbles.Where(b => b.ContainsGadget(gadgetId))) b.Flash();
    }

    /// <summary>מסיר את כל הבועות של גאדג'ט (מלוח הבקרה).</summary>
    public void RemoveGadget(string gadgetId)
    {
        foreach (var b in BubblesOf(gadgetId).ToList()) RemoveBubble(b);
    }

    /// <summary>סוגר ומסיר את כל הבועות שעל המסך (מלוח הבקרה).</summary>
    public void RemoveAllBubbles()
    {
        foreach (var b in _bubbles.ToList()) RemoveBubble(b);
    }

    /// <summary>מחיל שכבה על כל הבועות הקיימות.</summary>
    public void SetLayerForAll(BubbleLayer layer)
    {
        foreach (var b in _bubbles)
        {
            b.State.Layer = layer;
            b.ApplyLayer();
        }
        Store.RequestSave();
    }

    public int BubbleCount => _bubbles.Count;

    /// <summary>מחזיר את כל הבועות של גאדג'ט לגודל המקורי.</summary>
    public void ResetScale(string gadgetId)
    {
        foreach (var b in BubblesOf(gadgetId)) b.SetScale(1.0, save: true);
    }

    /// <summary>הבועות הרגילות (לא משולבות) של גאדג'ט.</summary>
    public IEnumerable<BubbleWindow> BubblesOf(string gadgetId) =>
        _bubbles.Where(b => !b.IsGroup && b.State.GadgetId.Equals(gadgetId, StringComparison.OrdinalIgnoreCase));

    /// <summary>מחיל מחדש את השכבה על כל הבועות (אחרי שינוי אסטרטגיית שולחן העבודה).</summary>
    public void ReapplyLayers()
    {
        foreach (var b in _bubbles) b.ApplyLayer();
    }

    // ---------- הצגה והסתרה ----------

    private string? _keepOnly;

    /// <summary>מסתיר את כל הבועות חוץ מאחת (מצב מצגת/ריכוז), או מבטל (null).</summary>
    public void HideOthers(string? keepInstanceId)
    {
        _keepOnly = keepInstanceId;
        ApplyVisibility();
    }

    public bool OthersHidden => _keepOnly != null;

    public void ToggleAll()
    {
        if (_hiddenByUser) ShowAll(); else HideAll();
    }

    public void HideAll()
    {
        _hiddenByUser = true;
        ApplyVisibility();
    }

    public void ShowAll()
    {
        _hiddenByUser = false;
        ApplyVisibility();
    }

    private void UpdateFullscreenVisibility()
    {
        _hiddenByFullscreen = Settings.HideOnFullscreen && _fullscreen.IsFullscreen;
        ApplyVisibility();
    }

    public void OnSettingsChanged() => UpdateFullscreenVisibility();

    /// <summary>
    /// מתי להסתיר בועה: כשהמשתמש הסתיר הכל; במסך מלא (רק בועות "תמיד עליון", חוץ מבועות שהחוק שלהן הוא "רק במסך מלא");
    /// ולפי חוק ההקשר של הבועה (רק במסך מלא / רק כשמתנגנת מדיה).
    /// </summary>
    private bool ShouldHide(BubbleWindow b)
    {
        if (_hiddenByUser) return true;
        if (_keepOnly != null && b.State.InstanceId != _keepOnly) return true;
        switch (b.State.ShowRule)
        {
            case "fullscreen": return !_fullscreen.IsFullscreen;
            case "media": if (!_context.MediaPlaying) return true; break;
        }
        return _hiddenByFullscreen && EffectiveLayer(b.State) == BubbleLayer.TopMost;
    }

    /// <summary>
    /// השכבה בפועל: סוללה חלשה מעלה ל"תמיד עליון" (אם הבועה ביקשה), ו"נא לא להפריע" מוריד
    /// בועות "תמיד עליון" לשולחן העבודה (אם ההגדרה פעילה).
    /// </summary>
    public BubbleLayer EffectiveLayer(BubbleState s)
    {
        if (s.TopOnLowBattery && _context.LowBattery) return BubbleLayer.TopMost;
        if (s.Layer == BubbleLayer.TopMost && Settings.FocusAssistDemote && _context.DoNotDisturb) return BubbleLayer.Desktop;
        return s.Layer;
    }

    /// <summary>האם "נא לא להפריע" מוריד כרגע בועות "תמיד עליון" לשולחן העבודה.</summary>
    public bool DndDemoting => Settings.FocusAssistDemote && _context.DoNotDisturb && Settings.Bubbles.Any(b => b.Layer == BubbleLayer.TopMost);

    /// <summary>מצב המחשב השתנה (מדיה, סוללה, נא לא להפריע).</summary>
    public event Action? ContextChanged;

    /// <summary>הבועה שינתה חוק הקשר: מחילים מיד.</summary>
    public void OnRulesChanged()
    {
        Store.RequestSave();
        ApplyVisibility();
        ReapplyLayers();
    }

    // ---------- פרופילים ----------

    private static List<BubbleState> Clone(List<BubbleState> list) =>
        System.Text.Json.JsonSerializer.Deserialize<List<BubbleState>>(
            System.Text.Json.JsonSerializer.Serialize(list, SettingsStore.JsonOptions), SettingsStore.JsonOptions) ?? [];

    /// <summary>שומר את סידור הבועות הנוכחי בשם (דורס פרופיל קיים באותו שם).</summary>
    public void SaveProfile(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return;
        foreach (var b in _bubbles) b.FlushState();
        Settings.Profiles.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Settings.Profiles.Add(new WorkspaceProfile { Name = name, Bubbles = Clone(Settings.Bubbles) });
        Store.RequestSave();
    }

    /// <summary>עובר לפרופיל: סוגר את הבועות הנוכחיות (ההגדרות שלהן נשמרות) ופותח את הבועות של הפרופיל.</summary>
    public void LoadProfile(string name)
    {
        var p = Settings.Profiles.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (p is null) return;
        foreach (var b in _bubbles.ToList()) b.CloseByHost(deleteSettings: false);
        _bubbles.Clear();
        _cascade = 0;
        Settings.Bubbles = Clone(p.Bubbles);
        Store.RequestSave();
        if (_hiddenByUser) _hiddenByUser = false;
        RestoreAll();
        UpdateFullscreenVisibility();
        BubblesChanged?.Invoke();
    }

    public void DeleteProfile(string name)
    {
        Settings.Profiles.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Store.RequestSave();
    }

    private void ApplyVisibility()
    {
        foreach (var b in _bubbles)
        {
            if (ShouldHide(b)) { if (b.IsVisible) b.Hide(); }
            else if (!b.IsVisible) { b.Show(); b.ApplyLayer(); }
        }
    }

    // ---------- Explorer, תוספים, קריסות ----------

    /// <summary>Explorer עלה מחדש: חלון שולחן העבודה השתנה, מחברים מחדש את הבועות.</summary>
    public void OnExplorerRestarted()
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        t.Tick += (_, _) => { t.Stop(); foreach (var b in _bubbles) b.ApplyLayer(); };
        t.Start();
    }

    /// <summary>מנסה לייחס חריגה לתוסף ולהציג שגיאה בבועות שלו. מחזיר false אם החריגה לא שייכת לתוסף.</summary>
    public bool TryRouteCrash(Exception ex)
    {
        var plugins = Catalog.FindByException(ex);
        if (plugins.Count == 0) return false;
        foreach (var b in _bubbles.Where(b => b.HostsAny(plugins)).ToList())
            b.HandleCrash(ex, plugins);
        return true;
    }

    public IEnumerable<NativeMethods.RECT> OtherBubbleRects(BubbleWindow self) =>
        _bubbles.Where(b => b != self).Select(b => b.PixelRect).OfType<NativeMethods.RECT>();

    public int NextCascadeIndex() => _cascade++;

    /// <summary>
    /// מוצא מקום פנוי לבועה חדשה (בפיקסלים): סורק את אזור העבודה של כל מסך, מימין למעלה
    /// ושמאלה בעמודות, עד שנמצא מלבן שלא חופף לאף בועה קיימת (כולל מרווח).
    /// אם הכל תפוס, חוזרים למדרגות.
    /// </summary>
    public (int x, int y) FindFreeSpot(BubbleWindow self, int w, int h)
    {
        const int margin = 24, step = 16;
        var gap = 12;
        var taken = OtherBubbleRects(self).ToList();

        bool Free(int x, int y) => taken.All(r =>
            x + w + gap <= r.Left || x >= r.Right + gap || y + h + gap <= r.Top || y >= r.Bottom + gap);

        var screens = System.Windows.Forms.Screen.AllScreens
            .OrderByDescending(sc => sc.Primary).ToList();
        foreach (var sc in screens)
        {
            var wa = sc.WorkingArea;
            for (var x = wa.Right - w - margin; x >= wa.Left + margin / 2; x -= step)
                for (var y = wa.Top + margin; y + h <= wa.Bottom - margin / 2; y += step)
                    if (Free(x, y)) return (x, y);
        }

        var p = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        var i = NextCascadeIndex();
        return (Math.Max(p.Left, p.Right - w - 40 - i * 30), Math.Min(p.Top + 40 + i * 30, p.Bottom - h));
    }

    /// <summary>
    /// מייבא הגדרות: קודם סוגרים ושומרים את כל הבועות (כדי ששמירה מאוחרת שלהן לא תדרוס
    /// את הקבצים המיובאים), אחר כך מייבאים, ובכל מקרה פותחים מחדש לפי מה שבהגדרות.
    /// </summary>
    public void ImportAndReload(string file)
    {
        foreach (var b in _bubbles.ToList()) b.CloseByHost(deleteSettings: false);
        _bubbles.Clear();
        _cascade = 0;
        try
        {
            Store.Import(file);
        }
        finally
        {
            RestoreAll();
            UpdateFullscreenVisibility();
        }
    }

    /// <summary>שמירה וסגירה מסודרת ביציאה מהתוכנה.</summary>
    public void Dispose()
    {
        _topMostTimer.Stop();
        _context.Dispose();
        _fullscreen.Dispose();
        _foreground.Dispose();
        Store.SaveNow();
        foreach (var b in _bubbles.ToList()) b.CloseByHost(deleteSettings: false);
        _bubbles.Clear();
    }
}

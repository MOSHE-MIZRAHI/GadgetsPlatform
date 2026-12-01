using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Gadgets.Host.Bubbles;
using Gadgets.Host.Interop;
using Gadgets.Host.Localization;
using Gadgets.Host.Plugins;
using Gadgets.Host.Services;

namespace Gadgets.Host.Tray;

/// <summary>
/// אייקון מגש המערכת: מרכז הניהול של כל הגאדג'טים.
/// התפריט נבנה מחדש בכל פתיחה, כדי לשקף תוספים ובועות עדכניים.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly BubbleManager _mgr;
    private readonly Action _exit;
    private readonly Icon _appIcon;
    private Panel.ControlPanelWindow? _panel;

    /// <summary>פותח את לוח הבקרה (יוצר אותו בפעם הראשונה).</summary>
    public void ShowPanel(string? page = null)
    {
        if (_panel == null)
        {
            // החלון נבנה מחדש בכל פתיחה ומשתחרר בסגירה, כדי שלא יחזיק זיכרון כשהוא סגור
            _panel = new Panel.ControlPanelWindow(_mgr, this);
            _panel.Closed += (_, _) => { _panel = null; MemoryTrimmer.TrimSoon(); };
        }
        _panel.ShowAndFocus(page);
    }

    public TrayIcon(BubbleManager manager, Action exit)
    {
        _mgr = manager;
        _exit = exit;
        _appIcon = CreateIcon();

        _menu = new ContextMenuStrip
        {
            RightToLeft = RightToLeft.Yes,
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9.5f),
        };
        _menu.Opening += (_, _) => BuildMenu();

        _icon = new NotifyIcon
        {
            Icon = _appIcon,
            Text = Loc.Get("AppName"),
            ContextMenuStrip = _menu,
            Visible = true,
        };
        // לחיצה שמאלית: לוח הבקרה. (הצגה/הסתרה של כל הבועות: בתפריט או בקיצור המקלדת)
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowPanel(); };
    }

    public void ShowBalloon(string text, ToolTipIcon kind = ToolTipIcon.Info) =>
        _icon.ShowBalloonTip(4000, Loc.Get("AppName"), text, kind);

    private void BuildMenu()
    {
        _menu.Items.Clear();

        var panel = new ToolStripMenuItem(Loc.Get("Tray_OpenPanel"), null, (_, _) => ShowPanel());
        panel.Font = new Font(_menu.Font, System.Drawing.FontStyle.Bold);
        _menu.Items.Add(panel);
        _menu.Items.Add(new ToolStripSeparator());

        // --- הוספת גאדג'ט, מקובץ לפי קטגוריה ---
        var add = new ToolStripMenuItem(Loc.Get("Tray_AddGadget"));
        var plugins = _mgr.Catalog.All.OrderBy(p => p.Manifest.Category).ThenBy(p => p.Manifest.Name).ToList();
        if (plugins.Count == 0)
            add.DropDownItems.Add(new ToolStripMenuItem(Loc.Get("Tray_NoGadgets")) { Enabled = false });
        string? lastCategory = null;
        foreach (var p in plugins)
        {
            if (lastCategory != null && p.Manifest.Category != lastCategory) add.DropDownItems.Add(new ToolStripSeparator());
            lastCategory = p.Manifest.Category;
            var open = _mgr.Bubbles.Any(b => b.State.GadgetId.Equals(p.Manifest.Id, StringComparison.OrdinalIgnoreCase));
            var label = (IsGlyph(p.Manifest.Icon) ? p.Manifest.Icon + "  " : "") + p.Manifest.Name;
            var item = new ToolStripMenuItem(label)
            {
                Checked = open,
                ToolTipText = p.Manifest.Description,
            };
            var id = p.Manifest.Id;
            item.Click += (_, _) => _mgr.AddGadget(id);
            add.DropDownItems.Add(item);
        }
        add.DropDown.RightToLeft = RightToLeft.Yes;
        _menu.Items.Add(add);

        _menu.Items.Add(new ToolStripMenuItem(
            Loc.Get(_mgr.IsHiddenByUser ? "Tray_ShowAll" : "Tray_HideAll"), null, (_, _) => _mgr.ToggleAll())
        { ShortcutKeyDisplayString = HotkeyService.Current?.Get(HotkeyService.ToggleId) ?? "" });

        _menu.Items.Add(new ToolStripSeparator());

        _menu.Items.Add(new ToolStripMenuItem(Loc.Get("Tray_ReloadPlugins"), null, (_, _) => ReloadPlugins()));
        _menu.Items.Add(new ToolStripMenuItem(Loc.Get("Tray_OpenPluginsFolder"), null, (_, _) => OpenFolder(PluginCatalog.UserDirectory)));

        // --- אפשרויות ---
        var options = new ToolStripMenuItem(Loc.Get("Tray_Options"));
        options.DropDown.RightToLeft = RightToLeft.Yes;
        options.DropDownItems.Add(Toggle("Tray_RunAtStartup", StartupManager.IsEnabled, v => StartupManager.SetEnabled(v)));
        options.DropDownItems.Add(Toggle("Tray_HideOnFullscreen", _mgr.Settings.HideOnFullscreen, v =>
        {
            _mgr.Settings.HideOnFullscreen = v;
            _mgr.Store.RequestSave();
            _mgr.OnSettingsChanged();
        }));
        options.DropDownItems.Add(Toggle("Tray_SnapToEdges", _mgr.Settings.SnapToEdges, v =>
        {
            _mgr.Settings.SnapToEdges = v;
            _mgr.Store.RequestSave();
        }));
        options.DropDownItems.Add(new ToolStripSeparator());
        options.DropDownItems.Add(new ToolStripMenuItem(Loc.Get("Tray_ExportSettings"), null, (_, _) => ExportSettings()));
        options.DropDownItems.Add(new ToolStripMenuItem(Loc.Get("Tray_ImportSettings"), null, (_, _) => ImportSettings()));
        options.DropDownItems.Add(new ToolStripMenuItem(Loc.Get("Tray_OpenLog"), null, (_, _) => OpenFile(Logger.LogPath)));
        _menu.Items.Add(options);

        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem(Loc.Get("Tray_Exit"), null, (_, _) => _exit()));
    }

    private static ToolStripMenuItem Toggle(string key, bool value, Action<bool> onChange)
    {
        var item = new ToolStripMenuItem(Loc.Get(key)) { Checked = value, CheckOnClick = true };
        item.CheckedChanged += (_, _) => onChange(item.Checked);
        return item;
    }

    private static bool IsGlyph(string icon) => !string.IsNullOrEmpty(icon) && icon.Length <= 4;

    private void ReloadPlugins()
    {
        _mgr.Catalog.Scan();
        ShowBalloon(Loc.Format("Tray_PluginsReloaded", _mgr.Catalog.All.Count, _mgr.Catalog.Errors.Count),
            _mgr.Catalog.Errors.Count > 0 ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }

    internal void ExportSettings()
    {
        using var dlg = new SaveFileDialog
        {
            Filter = Loc.Get("Dialog_JsonFilter"),
            FileName = $"gadgets-settings-{DateTime.Now:yyyy-MM-dd}.json",
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            _mgr.Store.Export(dlg.FileName);
            ShowBalloon(Loc.Format("Tray_ExportDone", dlg.FileName));
        }
        catch (Exception ex)
        {
            Logger.Error("ייצוא נכשל", ex);
            ShowBalloon(ex.Message, ToolTipIcon.Error);
        }
    }

    internal void ImportSettings()
    {
        using var dlg = new OpenFileDialog { Filter = Loc.Get("Dialog_JsonFilter") };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            _mgr.ImportAndReload(dlg.FileName);
            ShowBalloon(Loc.Get("Tray_ImportDone"));
        }
        catch (Exception ex)
        {
            Logger.Error("ייבוא נכשל", ex);
            ShowBalloon(Loc.Format("Tray_ImportFailed", ex.Message), ToolTipIcon.Error);
        }
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private static void OpenFile(string path)
    {
        if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    /// <summary>מצייר אייקון פשוט (בועת זכוכית) בקוד, כדי לא להיות תלויים בקובץ ico.</summary>
    private static Icon CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var fill = new LinearGradientBrush(new Rectangle(2, 2, 28, 28),
                Color.FromArgb(255, 110, 198, 255), Color.FromArgb(255, 40, 90, 170), 45f);
            g.FillEllipse(fill, 2, 2, 28, 28);
            using var shine = new SolidBrush(Color.FromArgb(150, 255, 255, 255));
            g.FillEllipse(shine, 8, 6, 12, 7);
            using var pen = new Pen(Color.FromArgb(220, 255, 255, 255), 1.5f);
            g.DrawEllipse(pen, 2, 2, 28, 28);
        }
        var h = bmp.GetHicon();
        // משכפלים כדי שאפשר יהיה לשחרר את ה-handle המקורי
        var icon = (Icon)Icon.FromHandle(h).Clone();
        NativeMethods.DestroyIcon(h);
        return icon;
    }

    public void Dispose()
    {
        _panel?.CloseForExit();
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _appIcon.Dispose();
    }
}

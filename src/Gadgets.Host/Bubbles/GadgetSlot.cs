using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gadgets.Host.Localization;
using Gadgets.Host.Plugins;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;
using Gadgets.Sdk;

namespace Gadgets.Host.Bubbles;

/// <summary>
/// "תא" של גאדג'ט אחד בתוך בועה משולבת: מחזיק את מופע הגאדג'ט, ההקשר וההגדרות שלו,
/// ומבודד קריסות כך שגאדג'ט שקרס מציג שגיאה רק בתא שלו ושאר הבועה ממשיכה לעבוד.
/// </summary>
internal sealed class GadgetSlot
{
    private readonly BubbleManager _mgr;
    private readonly Func<bool> _isActive;
    private readonly Action<GadgetSlot> _sizeChanged;
    private readonly ContentControl _host = new();
    private readonly Border _error;
    private readonly TextBlock _errorText;
    private IGadget? _gadget;
    private GadgetSettingsStore? _settings;
    private bool _crashed;

    public GroupMember Member { get; }
    public PluginInfo? Plugin { get; private set; }
    public IGadget? Gadget => _gadget;
    public GadgetSettingsStore? Settings => _settings;

    /// <summary>שורש התצוגה של התא (התוכן + לוח השגיאה שלו). הבועה ממקמת אותו לפי צורת התצוגה.</summary>
    public Grid Root { get; } = new();

    /// <summary>גודל הבסיס של הגאדג'ט כאילו היה בבועה משלו (כולל שולי הבועה).</summary>
    public double BaseWidth => Member.Width ?? Plugin?.Manifest.DefaultWidth ?? 200;
    public double BaseHeight => Member.Height ?? Plugin?.Manifest.DefaultHeight ?? 200;

    public string Name => Plugin?.Manifest.Name ?? Member.GadgetId;
    public string Icon => Plugin?.Manifest.Icon is { Length: > 0 and <= 4 } i ? i : "◻";

    public GadgetSlot(BubbleManager mgr, GroupMember member, Func<bool> isActive, Action<GadgetSlot> sizeChanged)
    {
        _mgr = mgr;
        Member = member;
        _isActive = isActive;
        _sizeChanged = sizeChanged;
        Plugin = mgr.Catalog.Find(member.GadgetId);

        _errorText = new TextBlock { FontSize = 10.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxHeight = 48, TextTrimming = TextTrimming.CharacterEllipsis };
        _errorText.SetResourceReference(TextBlock.ForegroundProperty, "SubtleTextBrush");
        var restart = new Button { Content = Loc.Get("Bubble_Restart"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        if (Application.Current.TryFindResource("BubbleButton") is Style st) restart.Style = st;
        restart.Click += (_, _) => Restart();
        var warn = new TextBlock { Text = "⚠", FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center };
        warn.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(warn);
        stack.Children.Add(_errorText);
        stack.Children.Add(restart);
        _error = new Border { Child = stack, Visibility = Visibility.Collapsed, Padding = new Thickness(6) };

        Root.Children.Add(_host);
        Root.Children.Add(_error);
    }

    public void Load()
    {
        if (Plugin is null)
        {
            ShowError(Loc.Get("Bubble_LoadFailed") + " (" + Member.GadgetId + ")");
            return;
        }
        try
        {
            _settings ??= new GadgetSettingsStore(Member.InstanceId);
            var ctx = new GadgetContext(Plugin.Manifest, Member.InstanceId, _settings, _mgr.Services, Dispatcher.CurrentDispatcher,
                isActive: _isActive,
                isHostHidden: () => _mgr.IsHidden,
                requestSize: (w, h) => { Member.Width = w; Member.Height = h; _mgr.Store.RequestSave(); _sizeChanged(this); });
            _gadget = _mgr.Catalog.CreateInstance(Plugin);
            _gadget.Initialize(ctx);
            _host.Content = _gadget.CreateView();
            _error.Visibility = Visibility.Collapsed;
            _crashed = false;
        }
        catch (Exception ex)
        {
            Logger.Error($"טעינת הגאדג'ט {Member.GadgetId} בבועה משולבת נכשלה", ex);
            DisposeGadget();
            ShowError(ex.Message);
        }
    }

    /// <summary>קריאה מוגנת לקוד התוסף: חריגה מסמנת רק את התא הזה כקורס.</summary>
    public void SafeCall(Action<IGadget> call)
    {
        if (_gadget is null) return;
        try { call(_gadget); }
        catch (Exception ex) { HandleCrash(ex); }
    }

    public void HandleCrash(Exception ex)
    {
        if (_crashed) return;
        _crashed = true;
        Logger.Error($"הגאדג'ט {Member.GadgetId} ({Member.InstanceId}) קרס בתוך בועה משולבת", ex);
        DisposeGadget();
        ShowError(Loc.Get("Bubble_Crashed") + "\n" + ex.Message);
    }

    private void ShowError(string text)
    {
        _host.Content = null;
        _errorText.Text = text;
        _error.Visibility = Visibility.Visible;
    }

    private void Restart()
    {
        DisposeGadget();
        Plugin = _mgr.Catalog.Find(Member.GadgetId) ?? Plugin;
        Load();
    }

    public void DisposeGadget()
    {
        var g = _gadget;
        _gadget = null;
        _host.Content = null;
        if (g is null) return;
        try { g.Dispose(); }
        catch (Exception ex) { Logger.Error($"Dispose של {Member.GadgetId} נכשל", ex); }
    }

    /// <summary>סגירה: שחרור הגאדג'ט, ושמירה או מחיקה של קובץ ההגדרות שלו.</summary>
    public void Close(bool deleteSettings)
    {
        DisposeGadget();
        if (deleteSettings)
        {
            if (_settings != null) _settings.DeleteFile();
            else try { System.IO.File.Delete(GadgetSettingsStore.PathFor(Member.InstanceId)); } catch { }
        }
        else _settings?.Flush();
    }
}

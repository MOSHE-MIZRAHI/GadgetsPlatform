using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Threading;
using Gadgets.Host.Services;
using Gadgets.Host.Settings;
using Gadgets.Sdk;

namespace Gadgets.Host.Plugins;

/// <summary>
/// המימוש של IGadgetContext שכל בועה מקבלת.
/// אוכף את ההרשאות שהוצהרו ב-manifest.
/// </summary>
internal sealed class GadgetContext : IGadgetContext
{
    private readonly IServiceProvider _services;
    private readonly Action<double, double> _requestSize;
    private readonly Func<bool> _isHostHidden;
    private readonly Func<bool> _isActive;

    public GadgetContext(GadgetManifest manifest, string instanceId, GadgetSettingsStore settings,
        IServiceProvider services, Dispatcher dispatcher,
        Func<bool> isActive, Func<bool> isHostHidden, Action<double, double> requestSize)
    {
        Manifest = manifest;
        InstanceId = instanceId;
        SettingsStore = settings;
        _services = services;
        Dispatcher = dispatcher;
        _isActive = isActive;
        _isHostHidden = isHostHidden;
        _requestSize = requestSize;
        Log = new PluginLogger(manifest.Id);
    }

    public GadgetManifest Manifest { get; }
    public string InstanceId { get; }
    public GadgetSettingsStore SettingsStore { get; }
    public IGadgetSettings Settings => SettingsStore;
    public IGadgetLogger Log { get; }
    public Dispatcher Dispatcher { get; }
    public string PluginDirectory => Manifest.Directory;
    public bool IsActive => _isActive();
    public bool IsHostHidden => _isHostHidden();

    public string DataDirectory
    {
        get
        {
            var dir = Path.Combine(Settings_.AppDataRoot, "data", Manifest.Id, InstanceId);
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public bool HasPermission(string permission) =>
        Manifest.Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase);

    public T? GetService<T>() where T : class
    {
        var attr = typeof(T).GetCustomAttribute<RequiresPermissionAttribute>();
        if (attr != null && !HasPermission(attr.Permission))
            throw new UnauthorizedAccessException(
                $"התוסף '{Manifest.Id}' ביקש את {typeof(T).Name} בלי להצהיר על ההרשאה '{attr.Permission}' ב-manifest.json.");
        return _services.GetService(typeof(T)) as T;
    }

    public void RequestSize(double width, double height) =>
        _requestSize(Math.Clamp(width, Manifest.MinWidth, Manifest.MaxWidth),
                     Math.Clamp(height, Manifest.MinHeight, Manifest.MaxHeight));

    // כינוי קצר כדי לא להתנגש עם המאפיין SettingsStore
    private static class Settings_
    {
        public static string AppDataRoot => Gadgets.Host.Settings.SettingsStore.AppDataRoot;
    }
}

/// <summary>מאגר שירותים פשוט של המארח.</summary>
internal sealed class HostServices : IServiceProvider
{
    private readonly System.Collections.Generic.Dictionary<Type, object> _map = [];
    public void Add<T>(T instance) where T : class => _map[typeof(T)] = instance;
    public object? GetService(Type serviceType) => _map.GetValueOrDefault(serviceType);
}

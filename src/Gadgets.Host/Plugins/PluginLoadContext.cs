using System;
using System.Reflection;
using System.Runtime.Loader;

namespace Gadgets.Host.Plugins;

/// <summary>
/// הקשר טעינה נפרד לכל תוסף DLL, כדי שתלויות של תוסף אחד לא יתנגשו בתלויות של אחר.
/// Gadgets.Sdk וספריות WPF נטענים תמיד מהמארח (משותפים), אחרת ממשק IGadget לא יזוהה.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string mainAssemblyPath, string name) : base(name, isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(mainAssemblyPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // הספרייה המשותפת חייבת להגיע מהמארח
        if (assemblyName.Name is "Gadgets.Sdk") return null;

        // אם המארח כבר טען ספרייה בשם הזה (למשל ספריות WPF), משתמשים בה
        foreach (var a in Default.Assemblies)
            if (string.Equals(a.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase))
                return null;

        // ספריות שנמצאות ליד המארח (למשל Microsoft.Windows.SDK.NET ל-WinRT) נטענות משם,
        // כדי שלא יהיו שני עותקים בזיכרון וכדי שתוסף לא יצטרך לארוז אותן
        if (assemblyName.Name != null &&
            System.IO.File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, assemblyName.Name + ".dll")))
            return null;

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path != null && System.IO.File.Exists(path) ? LoadFromAssemblyPath(path) : null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path != null ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
    }
}

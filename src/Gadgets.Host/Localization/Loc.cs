using System;
using System.Globalization;
using System.Resources;
using System.Windows.Markup;

namespace Gadgets.Host.Localization;

/// <summary>
/// גישה למחרוזות הממשק מתוך Resources/Strings.resx.
/// כל טקסט שמוצג למשתמש עובר דרך כאן, כדי שבעתיד אפשר יהיה להוסיף שפות.
/// </summary>
public static class Loc
{
    private static readonly ResourceManager s_rm =
        new("Gadgets.Host.Resources.Strings", typeof(Loc).Assembly);

    /// <summary>מחזיר מחרוזת לפי מפתח. אם חסרה, מחזיר את המפתח עצמו (כדי שיהיה קל לזהות).</summary>
    public static string Get(string key)
    {
        try { return s_rm.GetString(key, CultureInfo.CurrentUICulture) ?? key; }
        catch (MissingManifestResourceException) { return key; }
    }

    /// <summary>מחרוזת עם פרמטרים, בסגנון string.Format.</summary>
    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);
}

/// <summary>הרחבת XAML: Text="{loc:Loc Bubble_Settings}"</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;
    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.Get(Key);
}

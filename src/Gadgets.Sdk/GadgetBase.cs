using System.Windows;

namespace Gadgets.Sdk;

/// <summary>
/// מחלקת בסיס נוחה: שומרת את ההקשר ומספקת מימוש ריק לאירועים שאינם חובה.
/// מומלץ לרשת ממנה במקום לממש את IGadget ישירות.
/// </summary>
public abstract class GadgetBase : IGadget
{
    private IGadgetContext? _context;

    /// <summary>ההקשר שהמארח העביר. זמין מרגע Initialize.</summary>
    protected IGadgetContext Context =>
        _context ?? throw new InvalidOperationException("הגאדג'ט עדיין לא אותחל (Initialize לא נקרא).");

    public virtual void Initialize(IGadgetContext context) => _context = context;

    public abstract FrameworkElement CreateView();

    public virtual void OnActivated() { }

    public virtual void OnDeactivated() { }

    public virtual void Dispose() => GC.SuppressFinalize(this);
}

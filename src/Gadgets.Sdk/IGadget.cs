using System.Windows;

namespace Gadgets.Sdk;

/// <summary>
/// החוזה שכל גאדג'ט (מובנה או חיצוני) מממש.
/// המארח יוצר מופע אחד של המחלקה לכל בועה על המסך.
/// סדר הקריאות: Initialize → CreateView → (OnActivated / OnDeactivated שוב ושוב) → Dispose.
/// כל הקריאות מגיעות על חוט הממשק (UI thread).
/// </summary>
public interface IGadget : IDisposable
{
    /// <summary>נקרא פעם אחת, מיד אחרי יצירת המופע. כאן שומרים את ההקשר וטוענים הגדרות.</summary>
    void Initialize(IGadgetContext context);

    /// <summary>מחזיר את התוכן הוויזואלי שיוצג בתוך הבועה. נקרא פעם אחת.</summary>
    FrameworkElement CreateView();

    /// <summary>הבועה "התעוררה" (ריחוף עכבר או מגע). כאן חושפים פקדים אינטראקטיביים.</summary>
    void OnActivated();

    /// <summary>הבועה חזרה למצב מנוחה (שקיפות בסיס).</summary>
    void OnDeactivated();
}

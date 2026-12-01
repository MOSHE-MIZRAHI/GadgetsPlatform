namespace Gadgets.Sdk;

/// <summary>
/// מתג הגדרה שהגאדג'ט מוסיף ללוח ההגדרות של הבועה (מתחת לשקיפות ולשכבה).
/// המארח שומר את הערך בהגדרות הבועה תחת Key, ומודיע לגאדג'ט כשהוא משתנה.
/// </summary>
/// <param name="Key">מפתח בהגדרות הגאדג'ט (Context.Settings).</param>
/// <param name="Label">הטקסט שמוצג ליד המתג (בעברית).</param>
/// <param name="DefaultValue">ערך התחלתי.</param>
public sealed record GadgetToggleOption(string Key, string Label, bool DefaultValue = false);

/// <summary>
/// גאדג'ט שמממש את הממשק הזה מקבל מתגים משלו בתוך לוח ההגדרות של הבועה.
/// </summary>
public interface IHasGadgetOptions
{
    /// <summary>רשימת המתגים. נקראת בכל פתיחה של לוח ההגדרות.</summary>
    IReadOnlyList<GadgetToggleOption> Options { get; }

    /// <summary>נקרא אחרי שהמשתמש שינה מתג (הערך כבר נשמר בהגדרות).</summary>
    void OnOptionChanged(string key, bool value);
}

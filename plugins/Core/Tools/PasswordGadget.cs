using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Tools;

/// <summary>
/// מחולל סיסמאות: סיסמה אקראית חזקה (מחולל קריפטוגרפי), בוחרים אורך וסוגי תווים, ולחיצה מעתיקה.
/// הסיסמה לא נשמרת בשום מקום.
/// </summary>
public sealed class PasswordGadget : GadgetBase
{
    private const string Lower = "abcdefghijkmnopqrstuvwxyz", Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", Digits = "23456789", Symbols = "!@#$%&*?-_+=";
    private TextBlock _pwd = null!, _info = null!;
    private Slider _len = null!;
    private bool _symbols;

    public override FrameworkElement CreateView()
    {
        _symbols = Context.Settings.Get("symbols", true);
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _pwd = Ui.Label("", 15, null, FontWeights.SemiBold, ltr: true);
        _pwd.FontFamily = new System.Windows.Media.FontFamily("Consolas");
        _pwd.HorizontalAlignment = HorizontalAlignment.Center;
        var pwdBtn = Ui.RowButton(_pwd, "לחיצה מעתיקה");
        pwdBtn.Click += (_, _) => { if (ClipboardWatcher.SetText(_pwd.Text)) _info.Text = "✓ הועתק ללוח"; };
        root.Children.Add(pwdBtn);
        _info = Ui.Label("", 11, Ui.Subtle);
        _info.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(_info);

        _len = Ui.NoDrag(Ui.Slider(8, 40));
        _len.Value = Context.Settings.Get("length", 16);
        _len.ValueChanged += (_, _) => { Context.Settings.Set("length", (int)_len.Value); Generate(); };
        root.Children.Add(Ui.Reveal(_len));
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var again = Ui.NoDrag(Ui.Chip("🎲 חדשה"));
        again.Click += (_, _) => Generate();
        var sym = Ui.NoDrag(Ui.Chip("#$ סימנים"));
        sym.Opacity = _symbols ? 1 : 0.45;
        sym.Click += (_, _) => { _symbols = !_symbols; sym.Opacity = _symbols ? 1 : 0.45; Context.Settings.Set("symbols", _symbols); Generate(); };
        bar.Children.Add(again); bar.Children.Add(sym);
        root.Children.Add(Ui.Reveal(bar));
        Generate();
        return root;
    }

    private void Generate()
    {
        var len = (int)_len.Value;
        var sets = _symbols ? new[] { Lower, Upper, Digits, Symbols } : new[] { Lower, Upper, Digits };
        var all = string.Concat(sets);
        var chars = new char[len];
        // תו אחד לפחות מכל סוג, והשאר אקראי
        for (var i = 0; i < len; i++)
        {
            var set = i < sets.Length ? sets[i] : all;
            chars[i] = set[RandomNumberGenerator.GetInt32(set.Length)];
        }
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        _pwd.Text = new string(chars);
        _info.Text = $"{len} תווים · לחיצה מעתיקה";
    }
}

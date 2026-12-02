using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gadgets.Plugins.Core.Common;
using Gadgets.Sdk;

namespace Gadgets.Plugins.Core.Text;

/// <summary>
/// מחשבון מהיר: מקלידים ביטוי (150 * 1.18, ‎(2+3)^2, ‎15%‎ מ-200 כ-200*15%) והתוצאה מופיעה מיד.
/// מספרים בבסיסים אחרים (0xFF, 0b1010, 0o17) מומרים, ותוצאה שלמה מוצגת גם בהקסה ובבינארי.
/// Enter מעתיק את התוצאה.
/// </summary>
public sealed class QuickCalcGadget : GadgetBase
{
    private TextBox _input = null!;
    private TextBlock _result = null!, _bases = null!;

    public override FrameworkElement CreateView()
    {
        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _input = Ui.NoDrag(Ui.Input(Context.Settings.Get("expr", ""), ltr: true));
        _input.FontSize = 15;
        _input.ToolTip = "למשל 150 * 1.18 או 0xFF";
        _input.TextChanged += (_, _) => { Context.Settings.Set("expr", _input.Text); Evaluate(); };
        _input.KeyDown += (_, e) => { if (e.Key == Key.Enter && _result.Tag is string r) { ClipboardWatcher.SetText(r); _bases.Text = "הועתק: " + r; } };
        root.Children.Add(_input);
        _result = Ui.Label("", 24, null, FontWeights.SemiBold, ltr: true);
        _result.HorizontalAlignment = HorizontalAlignment.Right;
        _result.Margin = new Thickness(0, 4, 2, 0);
        root.Children.Add(_result);
        _bases = Ui.Label("", 11, Ui.Subtle, ltr: true);
        _bases.HorizontalAlignment = HorizontalAlignment.Right;
        _bases.Margin = new Thickness(0, 0, 2, 0);
        root.Children.Add(_bases);
        Evaluate();
        return root;
    }

    private void Evaluate()
    {
        var text = _input.Text.Trim();
        if (text.Length == 0) { _result.Text = "="; _bases.Text = "Enter מעתיק את התוצאה"; _result.Tag = null; return; }
        try
        {
            var v = new Parser(text).Run();
            var s = Math.Abs(v) >= 1e15 || (Math.Abs(v) < 1e-6 && v != 0) ? v.ToString("G10", CultureInfo.InvariantCulture) : v.ToString("#,0.##########", CultureInfo.InvariantCulture);
            _result.Text = "= " + s;
            _result.Tag = s.Replace(",", "");
            _bases.Text = v == Math.Floor(v) && Math.Abs(v) < long.MaxValue
                ? $"0x{(long)v:X} · 0b{Convert.ToString((long)v, 2)}"
                : "";
            if (_bases.Text.Length > 60) _bases.Text = $"0x{(long)v:X}";
        }
        catch (Exception) { _result.Text = "…"; _result.Tag = null; _bases.Text = ""; }
    }

    /// <summary>מפענח ביטויים פשוט: + - * / % ^, סוגריים, ומספרים בבסיסים 2/8/10/16.</summary>
    private sealed class Parser(string s)
    {
        private int _i;

        public double Run()
        {
            var v = Sum();
            Skip();
            if (_i < s.Length) throw new FormatException();
            return v;
        }

        private void Skip() { while (_i < s.Length && char.IsWhiteSpace(s[_i])) _i++; }
        private bool Eat(char c) { Skip(); if (_i < s.Length && s[_i] == c) { _i++; return true; } return false; }

        private double Sum()
        {
            var v = Product();
            while (true)
            {
                if (Eat('+')) v += Product();
                else if (Eat('-')) v -= Product();
                else return v;
            }
        }

        private double Product()
        {
            var v = Power();
            while (true)
            {
                if (Eat('*') || Eat('×')) v *= Power();
                else if (Eat('/') || Eat('÷')) v /= Power();
                else return v;
            }
        }

        private double Power()
        {
            var v = Unary();
            return Eat('^') ? Math.Pow(v, Power()) : v;
        }

        private double Unary()
        {
            if (Eat('-')) return -Unary();
            if (Eat('+')) return Unary();
            var v = Atom();
            if (Eat('%')) v /= 100; // 15% = 0.15
            return v;
        }

        private double Atom()
        {
            if (Eat('('))
            {
                var v = Sum();
                if (!Eat(')')) throw new FormatException();
                return v;
            }
            Skip();
            var start = _i;
            if (_i + 1 < s.Length && s[_i] == '0' && "xXbBoO".Contains(s[_i + 1]))
            {
                var radix = char.ToLowerInvariant(s[_i + 1]) switch { 'x' => 16, 'b' => 2, _ => 8 };
                _i += 2;
                var digits = _i;
                while (_i < s.Length && Uri.IsHexDigit(s[_i])) _i++;
                return Convert.ToInt64(s[digits.._i], radix);
            }
            while (_i < s.Length && (char.IsDigit(s[_i]) || s[_i] is '.' or ',')) _i++;
            if (start == _i) throw new FormatException();
            return double.Parse(s[start.._i].Replace(",", ""), CultureInfo.InvariantCulture);
        }
    }
}

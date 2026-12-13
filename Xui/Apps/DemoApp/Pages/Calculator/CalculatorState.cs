using System.Globalization;

namespace Xui.Apps.DemoApp.Pages.Calculator;

public sealed class CalculatorState
{
    private readonly List<string> tokens = [];
    private bool finished;
    public bool Degrees { get; private set; } = true;
    public string Expression { get; private set; } = "";
    public string Display { get; private set; } = "0";

    public void Press(string key)
    {
        if (key == "Angle")
        {
            Degrees = !Degrees;
            if (!finished) Refresh(false);
            return;
        }
        if (key == "AC")
        {
            tokens.Clear();
            finished = false;
        }
        else if (key == "=")
        {
            if (!finished && tokens.Count > 0) Refresh(true);
            return;
        }
        else if (key == "⌫")
        {
            if (tokens.Count > 0)
            {
                string last = tokens[^1];
                if (!finished && IsNumber(last) && last.Length > 1 && !last.Contains('E'))
                    tokens[^1] = last[..^1];
                else tokens.RemoveAt(tokens.Count - 1);
            }
            finished = false;
        }
        else
        {
            bool numberKey = key == "." || (key.Length == 1 && char.IsAsciiDigit(key[0]));
            bool function = key is "sin" or "cos" or "tan" or "log" or "ln" or "√";
            bool primary = numberKey || function || key is "(" or "π" or "e";
            if (!primary && key is not ("+" or "−" or "×" or "÷" or "^" or ")" or "%")) return;
            if (finished && primary) tokens.Clear();
            finished = false;
            if (tokens.Count >= 128) return;
            string last = tokens.LastOrDefault() ?? "";
            if (numberKey && IsNumber(last))
            {
                if (last.Length >= 16 || (key == "." && last.Contains('.'))) return;
                tokens[^1] = last == "0" && key != "." ? key : last + key;
            }
            else
            {
                if (primary && (IsNumber(last) || last is ")" or "%" or "π" or "e")) tokens.Add("×");
                tokens.Add(function ? key + "(" : key == "." ? "0." : key);
            }
        }
        Refresh(false);
    }

    private static bool IsNumber(string token) => token.Length > 0 && (char.IsAsciiDigit(token[0]) || token[0] == '-');

    private void Refresh(bool commit)
    {
        Expression = string.Concat(tokens);
        if (tokens.Count == 0) { Display = "0"; return; }
        try
        {
            double value = new Evaluator(tokens, Degrees).Evaluate();
            if (!double.IsFinite(value)) throw new ArithmeticException();
            Display = value.ToString("G14", CultureInfo.InvariantCulture);
            if (commit)
            {
                Expression += " =";
                tokens.Clear();
                tokens.Add(Display);
                finished = true;
            }
        }
        catch (FormatException) { Display = commit ? "Incomplete" : "…"; }
        catch (ArithmeticException) { Display = "Undefined"; }
    }

    private sealed class Evaluator(IReadOnlyList<string> input, bool degrees)
    {
        private int index;
        private string Next => index < input.Count ? input[index] : "";
        private bool Take(string token)
        {
            if (Next != token) return false;
            index++;
            return true;
        }

        public double Evaluate()
        {
            double result = Sum();
            if (index != input.Count) throw new FormatException();
            return result;
        }

        private double Sum()
        {
            double value = Product();
            while (true)
                if (Take("+")) value += Product();
                else if (Take("−")) value -= Product();
                else return value;
        }

        private double Product()
        {
            double value = SignedPower();
            while (true)
                if (Take("×")) value *= SignedPower();
                else if (Take("÷"))
                {
                    double divisor = SignedPower();
                    if (divisor == 0) throw new ArithmeticException();
                    value /= divisor;
                }
                else return value;
        }

        private double SignedPower()
        {
            if (Take("−")) return -SignedPower();
            double value = Primary();
            while (Take("%")) value /= 100;
            return Take("^") ? Math.Pow(value, SignedPower()) : value;
        }

        private double Primary()
        {
            string token = Next;
            if (token.Length == 0) throw new FormatException();
            index++;
            if (token == "π") return Math.PI;
            if (token == "e") return Math.E;
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return n;
            if (!token.EndsWith('(')) throw new FormatException();
            double arg = Sum();
            if (!Take(")")) throw new FormatException();
            double angle = degrees ? arg * (Math.PI / 180) : arg;
            return token switch
            {
                "(" => arg, "√(" => Math.Sqrt(arg), "log(" => Math.Log10(arg), "ln(" => Math.Log(arg),
                "sin(" => Math.Sin(angle), "cos(" => Math.Cos(angle),
                "tan(" => Math.Abs(Math.Cos(angle)) < 1e-15 ? double.NaN : Math.Tan(angle),
                _ => throw new FormatException()
            };
        }
    }
}

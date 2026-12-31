using System.Globalization;

namespace CalculatorMcpServer.Calculator;

/// <summary>
/// Recursive-descent evaluator for arithmetic expressions.
/// Supports + - * / % ^, parentheses, unary minus, constants (pi, e)
/// and functions (sqrt, abs, sin, cos, tan, ln, log, floor, ceil, round).
/// </summary>
public sealed class ExpressionEvaluator
{
    private readonly string _text;
    private int _pos;

    private ExpressionEvaluator(string text) => _text = text;

    public static double Evaluate(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
            throw new ArgumentException("Expression is empty.");
        var p = new ExpressionEvaluator(expression);
        var value = p.ParseExpression();
        p.SkipWs();
        if (p._pos < p._text.Length)
            throw new ArgumentException($"Unexpected '{p._text[p._pos]}' at position {p._pos}.");
        return value;
    }

    private double ParseExpression()
    {
        var left = ParseTerm();
        while (true)
        {
            SkipWs();
            if (Match('+')) left += ParseTerm();
            else if (Match('-')) left -= ParseTerm();
            else return left;
        }
    }

    private double ParseTerm()
    {
        var left = ParseUnary();
        while (true)
        {
            SkipWs();
            if (Match('*')) left *= ParseUnary();
            else if (Match('/'))
            {
                var d = ParseUnary();
                if (d == 0) throw new DivideByZeroException("Division by zero.");
                left /= d;
            }
            else if (Match('%'))
            {
                var d = ParseUnary();
                if (d == 0) throw new DivideByZeroException("Modulo by zero.");
                left %= d;
            }
            else return left;
        }
    }

    private double ParseUnary()
    {
        SkipWs();
        if (Match('-')) return -ParseUnary();
        if (Match('+')) return ParseUnary();
        return ParsePower();
    }

    private double ParsePower()
    {
        var b = ParsePrimary();
        SkipWs();
        // right-associative
        return Match('^') ? Math.Pow(b, ParseUnary()) : b;
    }

    private double ParsePrimary()
    {
        SkipWs();
        if (Match('('))
        {
            var v = ParseExpression();
            SkipWs();
            if (!Match(')')) throw new ArgumentException("Missing closing ')'.");
            return v;
        }

        if (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] == '.'))
        {
            var start = _pos;
            while (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] == '.')) _pos++;
            var token = _text[start.._pos];
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                throw new ArgumentException($"Invalid number '{token}'.");
            return n;
        }

        if (_pos < _text.Length && char.IsLetter(_text[_pos]))
        {
            var start = _pos;
            while (_pos < _text.Length && char.IsLetter(_text[_pos])) _pos++;
            var name = _text[start.._pos].ToLowerInvariant();
            SkipWs();
            if (Match('('))
            {
                var arg = ParseExpression();
                SkipWs();
                if (!Match(')')) throw new ArgumentException("Missing closing ')'.");
                return CallFunction(name, arg);
            }
            return name switch
            {
                "pi" => Math.PI,
                "e" => Math.E,
                _ => throw new ArgumentException($"Unknown identifier '{name}'.")
            };
        }

        throw new ArgumentException(_pos >= _text.Length
            ? "Unexpected end of expression."
            : $"Unexpected '{_text[_pos]}' at position {_pos}.");
    }

    private static double CallFunction(string name, double x) => name switch
    {
        "sqrt" => x < 0 ? throw new ArgumentException("sqrt of a negative number.") : Math.Sqrt(x),
        "abs" => Math.Abs(x),
        "sin" => Math.Sin(x),
        "cos" => Math.Cos(x),
        "tan" => Math.Tan(x),
        "ln" => x <= 0 ? throw new ArgumentException("ln requires a positive number.") : Math.Log(x),
        "log" => x <= 0 ? throw new ArgumentException("log requires a positive number.") : Math.Log10(x),
        "floor" => Math.Floor(x),
        "ceil" => Math.Ceiling(x),
        "round" => Math.Round(x, MidpointRounding.AwayFromZero),
        _ => throw new ArgumentException($"Unknown function '{name}'.")
    };

    private void SkipWs()
    {
        while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos])) _pos++;
    }

    private bool Match(char c)
    {
        if (_pos < _text.Length && _text[_pos] == c) { _pos++; return true; }
        return false;
    }
}

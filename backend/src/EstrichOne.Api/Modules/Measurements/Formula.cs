using System.Globalization;

namespace EstrichOne.Api.Modules.Measurements;

/// <summary>
/// Rechenansatz eines Aufmaßes: Zahlen mit Komma oder Punkt, + - * / und Klammern; „x“ und „×“ gelten als mal, „:“ als geteilt.
/// Gerechnet wird mit Dezimalzahlen, ohne Zwischenrundung.
/// </summary>
internal static class Formula
{
    public const int MaxLength = 200;

    /// <summary>Wert des Ansatzes oder <c>null</c> mit Erklärung in <paramref name="error"/>.</summary>
    public static decimal? Evaluate(string? text, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Der Rechenansatz fehlt.";
            return null;
        }

        if (text.Length > MaxLength)
        {
            error = $"Der Rechenansatz ist zu lang (höchstens {MaxLength} Zeichen).";
            return null;
        }

        var parser = new Parser(text);
        try
        {
            return parser.Run();
        }
        catch (FormatException exception)
        {
            error = exception.Message;
        }
        catch (DivideByZeroException)
        {
            error = "Durch null lässt sich nicht teilen.";
        }
        catch (OverflowException)
        {
            error = "Das Ergebnis ist zu groß.";
        }

        return null;
    }

    /// <summary>Seiten eines Rechtecks, wenn der Ansatz genau „Länge * Breite“ ist (für den Umfang einer Aussparung).</summary>
    public static (decimal A, decimal B)? Rectangle(string text)
    {
        var parts = Normalize(text).Split('*');
        return parts.Length == 2 && Evaluate(parts[0], out _) is { } a && Evaluate(parts[1], out _) is { } b
            && parts.All(p => p.IndexOfAny(['+', '-', '/', '(', ')']) < 0) && a > 0 && b > 0 ? (a, b) : null;
    }

    private static string Normalize(string text) =>
        text.Replace('x', '*').Replace('X', '*').Replace('×', '*').Replace(':', '/').Replace('−', '-').Replace(',', '.');

    private sealed class Parser(string text)
    {
        private readonly string _s = string.Concat(Normalize(text).Where(c => !char.IsWhiteSpace(c)));
        private int _i;
        private int _depth;

        public decimal Run()
        {
            var value = Sum();
            return _i == _s.Length ? value : throw new FormatException($"Unerwartetes Zeichen „{_s[_i]}“ im Rechenansatz.");
        }

        private decimal Sum()
        {
            var value = Product();
            while (_i < _s.Length && (_s[_i] == '+' || _s[_i] == '-'))
            {
                value = _s[_i++] == '+' ? value + Product() : value - Product();
            }

            return value;
        }

        private decimal Product()
        {
            var value = Factor();
            while (_i < _s.Length && (_s[_i] == '*' || _s[_i] == '/'))
            {
                value = _s[_i++] == '*' ? value * Factor() : value / Factor();
            }

            return value;
        }

        private decimal Factor()
        {
            if (_i >= _s.Length)
            {
                throw new FormatException("Der Rechenansatz ist unvollständig.");
            }

            if (_s[_i] == '-')
            {
                _i++;
                return ++_depth > 50 ? throw new FormatException("Der Rechenansatz ist zu verschachtelt.") : -Factor();
            }

            if (_s[_i] == '(')
            {
                _i++;
                if (++_depth > 50)
                {
                    throw new FormatException("Der Rechenansatz ist zu verschachtelt.");
                }

                var inner = Sum();
                if (_i >= _s.Length || _s[_i] != ')')
                {
                    throw new FormatException("Eine Klammer ist nicht geschlossen.");
                }

                _i++;
                return inner;
            }

            var start = _i;
            while (_i < _s.Length && (char.IsAsciiDigit(_s[_i]) || _s[_i] == '.'))
            {
                _i++;
            }

            if (start == _i)
            {
                throw new FormatException($"Unerwartetes Zeichen „{_s[_i]}“ im Rechenansatz.");
            }

            return decimal.TryParse(_s.AsSpan(start, _i - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                ? number
                : throw new FormatException($"„{_s[start.._i].Replace('.', ',')}“ ist keine gültige Zahl.");
        }
    }
}

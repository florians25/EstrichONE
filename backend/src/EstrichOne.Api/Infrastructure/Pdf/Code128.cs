namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Strichcode Code 128 (ISO/IEC 15417) mit den Zeichensätzen B (druckbare ASCII-Zeichen) und C (Ziffernpaare). Der Zeichensatz wird je Stelle so
/// gewählt, dass möglichst wenige Zeichen entstehen (z. B. „2026-041“: Start C, 20, 26, Wechsel nach B, „-041“). Ergebnis sind die Breiten der
/// Striche und Lücken in Modulen, beginnend mit einem Strich, ohne Ruhezonen.
/// </summary>
public static class Code128
{
    public const int StartB = 104;
    public const int StartC = 105;
    public const int CodeB = 100;
    public const int CodeC = 99;
    public const int Stop = 106;

    /// <summary>Mindestbreite der Ruhezone links und rechts in Modulen.</summary>
    public const int QuietZone = 10;

    /// <summary>Breiten (Strich, Lücke, Strich, ...) der Zeichen 0 bis 106; 106 ist das Stoppzeichen mit Abschlussstrich.</summary>
    internal static readonly string[] Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    /// <summary>Lässt sich der Text darstellen (nur druckbare ASCII-Zeichen, nicht leer)?</summary>
    public static bool CanEncode(string? value) => !string.IsNullOrEmpty(value) && value.All(c => c is >= ' ' and <= '~');

    /// <summary>Zeichenwerte einschließlich Start-, Wechsel-, Prüf- und Stoppzeichen.</summary>
    public static IReadOnlyList<int> Symbols(string value)
    {
        if (!CanEncode(value))
        {
            throw new ArgumentException("Code 128 (B/C) kennt nur druckbare ASCII-Zeichen.", nameof(value));
        }

        // Kürzeste Folge von hinten nach vorn: cost[i, s] = Zeichen ab Stelle i, wenn Zeichensatz s (0 = B, 1 = C) aktiv ist.
        var n = value.Length;
        var cost = new int[n + 1, 2];
        for (var i = n - 1; i >= 0; i--)
        {
            var pair = i + 1 < n && char.IsAsciiDigit(value[i]) && char.IsAsciiDigit(value[i + 1]);
            var inB = 1 + cost[i + 1, 0];
            var inC = pair ? 1 + cost[i + 2, 1] : int.MaxValue / 2;
            cost[i, 0] = Math.Min(inB, inC + 1);
            cost[i, 1] = Math.Min(inC, inB + 1);
        }

        var symbols = new List<int>();
        var set = cost[0, 1] < cost[0, 0] ? 1 : 0;
        symbols.Add(set == 1 ? StartC : StartB);
        for (var i = 0; i < n;)
        {
            var pair = i + 1 < n && char.IsAsciiDigit(value[i]) && char.IsAsciiDigit(value[i + 1]);
            var stayC = pair ? 1 + cost[i + 2, 1] : int.MaxValue / 2;
            var stayB = 1 + cost[i + 1, 0];
            var useC = set == 1 ? stayC <= stayB + 1 : stayC + 1 < stayB;
            if (useC != (set == 1))
            {
                symbols.Add(useC ? CodeC : CodeB);
                set = useC ? 1 : 0;
            }

            if (useC)
            {
                symbols.Add(((value[i] - '0') * 10) + (value[i + 1] - '0'));
                i += 2;
            }
            else
            {
                symbols.Add(value[i] - ' ');
                i++;
            }
        }

        symbols.Add(Checksum(symbols));
        symbols.Add(Stop);
        return symbols;
    }

    /// <summary>Prüfzeichen: Startwert plus Summe aus Zeichenwert mal Stelle, modulo 103.</summary>
    public static int Checksum(IReadOnlyList<int> symbols)
    {
        var sum = symbols[0];
        for (var i = 1; i < symbols.Count; i++)
        {
            sum += symbols[i] * i;
        }

        return sum % 103;
    }

    /// <summary>Breiten der Striche und Lücken in Modulen (erste Breite ist ein Strich, letzte der Abschlussstrich), ohne Ruhezonen.</summary>
    public static IReadOnlyList<int> Widths(string value) =>
        [.. Symbols(value).SelectMany(s => Patterns[s].Select(c => c - '0'))];

    /// <summary>Gesamtbreite der Zeichen in Modulen, ohne Ruhezonen.</summary>
    public static int Modules(string value) => Widths(value).Sum();
}

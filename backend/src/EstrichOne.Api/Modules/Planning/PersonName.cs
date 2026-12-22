using System.Text.RegularExpressions;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Kurzform von Personennamen für enge Stellen in Plänen: „Florian Scheibel“ wird „F. Scheibel“. Gleiche Regel wie im Web
/// (personName.ts) und in den Apps. Bleiben zwei Personen in der Kurzform gleich, steht bei beiden der volle Name.
/// Protokolle, Unterschriften und Anschreiben zeigen immer den vollen Namen.
/// </summary>
internal static partial class PersonName
{
    /// <summary>Geschütztes Leerzeichen: Initiale und Nachname stehen immer in einer Zeile.</summary>
    private const char Gap = '\u00A0';

    /// <summary>Namenszusätze, die zum Nachnamen gehören („Anna von der Heide“ wird „A. von der Heide“).</summary>
    private static readonly HashSet<string> Particles = new(StringComparer.OrdinalIgnoreCase)
    {
        "von", "vom", "van", "der", "den", "de", "del", "della", "di", "da", "dos", "du", "la", "le", "zu", "zum", "zur", "ten", "ter", "el", "al", "bin",
    };

    /// <summary>Titel vor dem Namen entfallen in der Kurzform.</summary>
    private static readonly HashSet<string> Titles = new(StringComparer.OrdinalIgnoreCase) { "dr.", "prof.", "dipl.-ing.", "ing.", "herr", "frau" };

    /// <summary>„F. Scheibel“; einzelne Wörter und schon gekürzte Namen bleiben unverändert.</summary>
    public static string Short(string name)
    {
        var full = Blank().Replace(name.Trim(), " ");
        // Zusätze in Klammern bleiben stehen: „Max Huber (Leitung)“.
        var open = full.EndsWith(')') ? full.IndexOf('(', StringComparison.Ordinal) : -1;
        var core = open > 0 ? full[..open].Trim() : full;
        var note = open > 0 ? " " + full[open..] : string.Empty;
        var comma = core.Split(',', StringSplitOptions.TrimEntries);
        if (comma.Length == 2 && comma.All(c => c.Length > 0))
        {
            core = $"{comma[1]} {comma[0]}";
        }

        var words = core.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 1 && Titles.Contains(words[0]))
        {
            words.RemoveAt(0);
        }

        if (words.Count < 2)
        {
            return full;
        }

        var start = words.Count - 1;
        while (start > 1 && Particles.Contains(words[start - 1]))
        {
            start--;
        }

        // Der erste Name zählt; Doppelnamen mit Bindestrich behalten beide Anfangsbuchstaben.
        var initial = string.Join('-', words[0].Split('-', StringSplitOptions.RemoveEmptyEntries).Select(p => $"{char.ToUpperInvariant(p[0])}."));
        return initial.Length == 0 ? full : $"{initial}{Gap}{string.Join(Gap, words.Skip(start))}{note}";
    }

    /// <summary>Kurzformen für alle Personen eines Ausdrucks; gleiche Kurzformen verschiedener Personen werden ausgeschrieben.</summary>
    public static Func<string, string> Shortener(IEnumerable<string> everyone)
    {
        var same = everyone.Select(n => Blank().Replace(n.Trim(), " ")).Distinct(StringComparer.OrdinalIgnoreCase)
            .GroupBy(Short, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return name => Short(name) is var brief && same.Contains(brief) ? name.Trim() : brief;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Blank();
}

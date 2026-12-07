using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>Bauakte, für die Belege vorgeschlagen werden.</summary>
/// <param name="Street">Straße mit Hausnummer der Baustelle.</param>
/// <param name="LexwareContactId">Lexware-Kontakt des Kunden der Bauakte, wenn verknüpft.</param>
public sealed record VoucherRankingTarget(string? Number, string? Title, string? Street, string? PostalCode, string? City, string? CustomerName,
    string? LexwareContactId);

/// <summary>Beleg aus Lexware Office für das Ranking.</summary>
/// <param name="Text">Titel, Einleitung, Schlusstext, Positionstexte und Anschrift des Belegs (leer, wenn nicht einzeln gelesen).</param>
public sealed record VoucherRankingInput(string? ContactId, string? ContactName, string? Text);

/// <summary>Ergebnis: Punkte und Gründe (wichtigster zuerst).</summary>
public sealed record VoucherRank(int Score, IReadOnlyList<string> Reasons)
{
    /// <summary>Als Vorschlag oben zeigen.</summary>
    public bool Suggested => Score >= LexwareVoucherRanking.SuggestThreshold;

    /// <summary>Kurzer Grund für die Anzeige, z. B. „Adresse stimmt überein, Kunde stimmt überein“.</summary>
    public string? ReasonText => Suggested && Reasons.Count > 0 ? string.Join(", ", Reasons.Take(2)) : null;
}

/// <summary>
/// Vorschläge für „Beleg zuordnen“ als reine Funktion: Übereinstimmung von Bauaktennummer, Baustellenadresse (Straße mit
/// Hausnummer, PLZ und Ort), Kunde bzw. Lexware-Kontakt und Bauvorhaben mit dem Beleg. Zugeordnet wird nie automatisch.
/// </summary>
public static partial class LexwareVoucherRanking
{
    public const string ReasonNumber = "Nennt diese Bauakte";
    public const string ReasonAddress = "Adresse stimmt überein";
    public const string ReasonStreet = "Straße stimmt überein";
    public const string ReasonPlace = "PLZ und Ort stimmen überein";
    public const string ReasonContact = "Kunde stimmt überein";
    public const string ReasonCustomerName = "Kundenname stimmt überein";
    public const string ReasonTitle = "Bauvorhaben im Text";

    /// <summary>Ab dieser Punktzahl steht ein Beleg als Vorschlag oben (Kunde allein reicht nicht).</summary>
    public const int SuggestThreshold = 35;

    public static VoucherRank Rank(VoucherRankingTarget target, VoucherRankingInput voucher)
    {
        var hits = new List<(int Points, string Reason)>();
        var text = voucher.Text ?? string.Empty;
        var normalized = Normalize(text);

        if (LexwareAutoAssignRules.Mentions(text, target.Number))
        {
            hits.Add((100, ReasonNumber));
        }

        var street = StreetParts(target.Street);
        var streetHit = false;
        if (street is { } parts && parts.Name.Length >= 3 && ContainsWord(normalized, parts.Name))
        {
            streetHit = true;
            hits.Add(parts.HouseNumber is { } house && Regex.IsMatch(normalized, $@"{Regex.Escape(parts.Name)}\s*{HousePattern(house)}",
                    RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))
                ? (50, ReasonAddress) : (25, ReasonStreet));
        }

        var postalCode = target.PostalCode?.Trim();
        var postalHit = !string.IsNullOrEmpty(postalCode) && postalCode.Length >= 4 && ContainsWord(normalized, postalCode);
        var cityHit = Normalize(target.City) is { Length: >= 3 } city && ContainsWord(normalized, city);
        if (postalHit && cityHit)
        {
            hits.Add((streetHit ? 10 : 15, ReasonPlace));
        }

        if (!string.IsNullOrEmpty(target.LexwareContactId) && string.Equals(target.LexwareContactId, voucher.ContactId, StringComparison.Ordinal))
        {
            hits.Add((20, ReasonContact));
        }
        else if (SameName(target.CustomerName, voucher.ContactName))
        {
            hits.Add((20, ReasonCustomerName));
        }

        var titleWords = Words(target.Title);
        if (titleWords.Count > 0 && titleWords.All(w => ContainsWord(normalized, w)))
        {
            hits.Add((titleWords.Count >= 2 ? 20 : 10, ReasonTitle));
        }

        var ordered = hits.OrderByDescending(h => h.Points).ToList();
        return new VoucherRank(ordered.Sum(h => h.Points), ordered.Select(h => h.Reason).ToList());
    }

    /// <summary>Kleinbuchstaben, Umlaute und „Straße“ vereinheitlicht, Satzzeichen als Leerzeichen.</summary>
    internal static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var text = value.ToLower(CultureInfo.GetCultureInfo("de-DE")).Replace("ß", "ss", StringComparison.Ordinal)
            .Replace("ä", "ae", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal).Replace("ü", "ue", StringComparison.Ordinal);
        text = StreetSuffix().Replace(text, "str ");
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }

        return MultiSpace().Replace(builder.ToString(), " ").Trim();
    }

    private static (string Name, string? HouseNumber)? StreetParts(string? street)
    {
        var normalized = Normalize(street);
        if (normalized.Length == 0)
        {
            return null;
        }

        var match = HouseNumberAtEnd().Match(normalized);
        return match.Success ? (normalized[..match.Index].Trim(), match.Groups[1].Value.Replace(" ", string.Empty, StringComparison.Ordinal))
            : (normalized, null);
    }

    /// <summary>Hausnummer mit oder ohne Leerzeichen vor dem Buchstaben („12a“ wie „12 a“), nicht Teil einer längeren Zahl.</summary>
    private static string HousePattern(string house)
    {
        var digits = new string(house.TakeWhile(char.IsDigit).ToArray());
        var letter = house[digits.Length..];
        return letter.Length > 0 ? $@"{digits}\s?{Regex.Escape(letter)}(?![\p{{L}}\p{{N}}])" : $@"{digits}(?![\p{{N}}])";
    }

    private static bool ContainsWord(string normalizedText, string normalizedWord) =>
        normalizedWord.Length > 0 && Regex.IsMatch(normalizedText, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(normalizedWord)}(?![\p{{L}}\p{{N}}])",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    private static readonly HashSet<string> StopWords =
        ["und", "der", "die", "das", "mit", "fuer", "von", "neubau", "umbau", "sanierung", "anbau", "estrich", "estricharbeiten", "bauvorhaben", "efh", "mfh", "dhh"];

    /// <summary>Kennzeichnende Wörter des Bauvorhabens (ohne Füllwörter und allgemeine Begriffe).</summary>
    private static List<string> Words(string? title) =>
        Normalize(title).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4 && !StopWords.Contains(w)).Distinct().ToList();

    private static readonly HashSet<string> LegalForms = ["gmbh", "co", "kg", "ag", "ug", "ohg", "gbr", "eg", "e", "k", "haftungsbeschraenkt", "mbh"];

    /// <summary>Gleicher Name ohne Rechtsform (z. B. „Muster Bau GmbH“ und „MUSTER BAU GMBH &amp; Co. KG“).</summary>
    internal static bool SameName(string? left, string? right)
    {
        static string Core(string? name) => string.Join(' ', Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !LegalForms.Contains(w)));
        var a = Core(left);
        var b = Core(right);
        return a.Length >= 3 && b.Length >= 3 && (a == b || ContainsWord(a, b) || ContainsWord(b, a));
    }

    [GeneratedRegex(@"(strasse|str\.?)(?=\s|\d|$)", RegexOptions.CultureInvariant)]
    private static partial Regex StreetSuffix();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpace();

    [GeneratedRegex(@"\s(\d+\s?[a-z]?)$", RegexOptions.CultureInvariant)]
    private static partial Regex HouseNumberAtEnd();
}

using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Planning.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Mail;

/// <summary>Fertige Signatur: Text, HTML und (falls verwendet) das Logo als eingebettetes Bild.</summary>
public sealed record RenderedSignature(string Text, string Html, OutgoingAttachment? Logo);

/// <summary>
/// Dynamische E-Mail-Signatur: Vorlage (Firma oder eigene des Benutzers) mit Platzhaltern für Absender und Firmendaten.
/// Zeilen, deren Platzhalter alle leer sind, entfallen (z. B. „Mobil:“ ohne Mobilnummer).
/// </summary>
public sealed partial class MailSignatureRenderer(
    EstrichOneDbContext db, ICompanyProfiles companies, ISystemSettings settings, IPdfBranding branding, IStaffContactCards staff)
{
    public const string LogoContentId = "estrichone-logo";

    public static readonly IReadOnlyList<(string Key, string Description)> Placeholders =
    [
        ("benutzer.name", "Name des Absenders"), ("benutzer.funktion", "Funktion (Personalstamm)"), ("benutzer.telefon", "Telefon des Absenders"),
        ("benutzer.mobil", "Mobilnummer (Personalstamm)"), ("benutzer.email", "E-Mail des Absenders"),
        ("firma.name", "Firmenname"), ("firma.strasse", "Straße"), ("firma.plz", "PLZ"), ("firma.ort", "Ort"), ("firma.telefon", "Telefon der Firma"),
        ("firma.fax", "Fax"), ("firma.email", "E-Mail der Firma"), ("firma.web", "Webseite"), ("firma.registergericht", "Registergericht"),
        ("firma.registernummer", "Registernummer"), ("firma.geschaeftsfuehrer", "Geschäftsführung"), ("firma.ustid", "USt-IdNr."),
        ("firma.steuernummer", "Steuernummer"), ("logo", "Firmenlogo (nur HTML)"),
    ];

    public const string DefaultText =
        "{{benutzer.name}}\n{{benutzer.funktion}}\n\n{{firma.name}}\n{{firma.strasse}}\n{{firma.plz}} {{firma.ort}}\n" +
        "Telefon: {{benutzer.telefon}}\nMobil: {{benutzer.mobil}}\nE-Mail: {{benutzer.email}}\nZentrale: {{firma.telefon}}\n{{firma.web}}\n\n" +
        "{{firma.registergericht}} {{firma.registernummer}}\nGeschäftsführung: {{firma.geschaeftsfuehrer}}\nUSt-IdNr.: {{firma.ustid}}";

    public const string DefaultHtml =
        "<table role=\"presentation\" cellspacing=\"0\" cellpadding=\"0\" style=\"margin-top:16px;font-family:Arial,Helvetica,sans-serif;font-size:13px;color:#32363a\">\n" +
        "<tr><td style=\"padding-bottom:8px\">\n" +
        "<strong>{{benutzer.name}}</strong><br>\n" +
        "{{benutzer.funktion}}<br>\n" +
        "</td></tr>\n" +
        "<tr><td style=\"padding-bottom:8px\">{{logo}}</td></tr>\n" +
        "<tr><td style=\"padding-bottom:8px\">\n" +
        "<strong>{{firma.name}}</strong><br>\n" +
        "{{firma.strasse}}<br>\n" +
        "{{firma.plz}} {{firma.ort}}<br>\n" +
        "Telefon: {{benutzer.telefon}}<br>\n" +
        "Mobil: {{benutzer.mobil}}<br>\n" +
        "E-Mail: <a href=\"mailto:{{benutzer.email}}\" style=\"color:#0a6ed1\">{{benutzer.email}}</a><br>\n" +
        "Zentrale: {{firma.telefon}}<br>\n" +
        "<a href=\"{{firma.weblink}}\" style=\"color:#0a6ed1\">{{firma.web}}</a><br>\n" +
        "</td></tr>\n" +
        "<tr><td style=\"font-size:11px;color:#6a6d70\">\n" +
        "{{firma.registergericht}} {{firma.registernummer}}<br>\n" +
        "Geschäftsführung: {{firma.geschaeftsfuehrer}}<br>\n" +
        "USt-IdNr.: {{firma.ustid}}<br>\n" +
        "</td></tr>\n" +
        "</table>";

    /// <summary>Signatur für einen Absender; ohne Benutzer nur mit Firmendaten.</summary>
    /// <param name="inlineLogo">Logo als <c>cid:</c> (Versand) statt als Data-URL (Vorschau).</param>
    /// <param name="textOverride">Vorschau eines noch nicht gespeicherten Entwurfs.</param>
    public async Task<RenderedSignature?> RenderAsync(MailAccount? account, Guid? userId, bool inlineLogo, CancellationToken cancellationToken,
        string? textOverride = null, string? htmlOverride = null, bool? logoOverride = null, bool ignoreUserSignature = false)
    {
        if (account is { SignatureEnabled: false } && textOverride is null && htmlOverride is null)
        {
            return null;
        }

        var text = textOverride ?? account?.SignatureText ?? DefaultText;
        var html = htmlOverride ?? account?.SignatureHtml ?? DefaultHtml;
        if (!ignoreUserSignature && textOverride is null && htmlOverride is null && userId is { } own && account?.AllowUserSignatures != false
            && await db.Set<MailUserSignature>().AsNoTracking().SingleOrDefaultAsync(s => s.UserId == own, cancellationToken) is { } custom)
        {
            text = custom.Text ?? text;
            html = custom.Html ?? html;
        }

        var values = await ValuesAsync(userId, cancellationToken);
        var useLogo = logoOverride ?? account?.SignatureLogo ?? true;
        OutgoingAttachment? logo = null;
        string logoHtml = string.Empty;
        if (useLogo && html.Contains("{{logo}}", StringComparison.Ordinal) && (await branding.GetAsync(cancellationToken)).Logo is { } image)
        {
            var width = Math.Min(220, image.Width);
            var height = image.Width == 0 ? 60 : (int)Math.Round(image.Height * (double)width / image.Width);
            var alt = CustomerMailHtml.Encode(values.GetValueOrDefault("firma.name"));
            logo = new OutgoingAttachment("logo.png", "image/png", image.Content, LogoContentId);
            logoHtml = $"<img src=\"{(inlineLogo ? $"cid:{LogoContentId}" : $"data:image/png;base64,{Convert.ToBase64String(image.Content)}")}\" alt=\"{alt}\" width=\"{width}\" height=\"{height}\" style=\"display:block;border:0\">";
        }

        var renderedHtml = Render(html, values, encode: true, logoHtml);
        return new RenderedSignature(Render(text, values, encode: false, null), renderedHtml, inlineLogo && renderedHtml.Contains($"cid:{LogoContentId}", StringComparison.Ordinal) ? logo : null);
    }

    private async Task<Dictionary<string, string?>> ValuesAsync(Guid? userId, CancellationToken cancellationToken)
    {
        var profile = await companies.GetProfileAsync(cancellationToken);
        var pdf = (await settings.GetAsync(cancellationToken)).Pdf;
        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["firma.name"] = profile?.Name is { Length: > 0 } name ? name
                : await companies.GetDisplayNameAsync(cancellationToken) is var display && !MailSenderResolver.IsProductName(display) ? display : string.Empty,
            ["firma.strasse"] = profile?.Street, ["firma.plz"] = profile?.PostalCode, ["firma.ort"] = profile?.City, ["firma.telefon"] = profile?.Phone,
            ["firma.fax"] = pdf.Fax, ["firma.email"] = profile?.Email, ["firma.web"] = WebText(profile?.Website), ["firma.weblink"] = WebLink(profile?.Website),
            ["firma.registergericht"] = pdf.RegisterCourt, ["firma.registernummer"] = pdf.RegisterNumber, ["firma.geschaeftsfuehrer"] = pdf.ManagingDirectors,
            ["firma.ustid"] = pdf.VatId, ["firma.steuernummer"] = pdf.TaxNumber,
        };
        if (userId is { } id && await db.Set<User>().AsNoTracking().Where(u => u.Id == id).Select(u => new { u.DisplayName, u.Email, u.Phone })
                .SingleOrDefaultAsync(cancellationToken) is { } user)
        {
            var card = await staff.ForUserAsync(id, cancellationToken);
            values["benutzer.name"] = user.DisplayName;
            values["benutzer.funktion"] = card?.JobTitle;
            values["benutzer.telefon"] = user.Phone ?? card?.Phone;
            values["benutzer.mobil"] = card?.Mobile;
            values["benutzer.email"] = user.Email ?? card?.Email;
        }

        return values;
    }

    private static string? WebText(string? website) =>
        string.IsNullOrWhiteSpace(website) ? null : website.Trim().Replace("https://", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("http://", string.Empty, StringComparison.OrdinalIgnoreCase).TrimEnd('/');

    private static string? WebLink(string? website) =>
        WebText(website) is { } text && Uri.TryCreate($"https://{text}", UriKind.Absolute, out var uri) ? uri.AbsoluteUri : null;

    /// <summary>
    /// Ersetzt Platzhalter; Zeilen mit Platzhaltern, die alle leer sind, entfallen. Im HTML werden Werte maskiert, das Logo wird
    /// als fertiges Element eingesetzt. Unbekannte Platzhalter werden leer.
    /// </summary>
    public static string Render(string template, IReadOnlyDictionary<string, string?> values, bool encode, string? logoHtml)
    {
        var lines = new List<string>();
        foreach (var line in template.ReplaceLineEndings("\n").Split('\n'))
        {
            var matches = PlaceholderPattern().Matches(line);
            if (matches.Count > 0 && matches.All(m => Value(m.Groups[1].Value) is not { Length: > 0 }))
            {
                continue;
            }

            lines.Add(PlaceholderPattern().Replace(line, m => Value(m.Groups[1].Value) is { } v
                ? m.Groups[1].Value == "logo" ? v : encode ? CustomerMailHtml.Encode(v) : v
                : string.Empty));
        }

        // Mehrfache Leerzeilen (Text) zusammenfassen.
        var result = string.Join('\n', lines).Trim('\n');
        return encode ? result : MultipleBlankLines().Replace(result, "\n\n");

        string? Value(string key) => key == "logo" ? (encode ? logoHtml : null) : values.GetValueOrDefault(key)?.Trim();
    }

    [GeneratedRegex(@"\{\{\s*([a-zA-Z0-9_.]+)\s*\}\}", RegexOptions.None, 1000)]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex(@"\n{3,}", RegexOptions.None, 1000)]
    private static partial Regex MultipleBlankLines();
}

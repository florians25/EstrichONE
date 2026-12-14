using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Access;

/// <summary>
/// Zugangsbrief für neue Benutzer und nach „Passwort zurücksetzen“ – Geschäftsbrief nach DIN 5008, Form B
/// (Anschriftfeld 45 mm von oben, Falz- und Lochmarken), mit Firmenkopf, Login-Anleitung und Einmalpasswort.
/// </summary>
public sealed class AccessLetterService(IPdfBranding branding, IMailService mail, IOptions<EstrichOneOptions> options, TimeProvider clock)
{
    public string ServerUrl(HttpRequest request) => PublicAddress.Resolve(options.Value, request);

    public async Task<byte[]> RenderAsync(User user, string password, string serverUrl, bool reset, CancellationToken cancellationToken,
        OnboardingDetails? onboarding = null)
    {
        var company = await branding.GetAsync(cancellationToken);
        var subject = onboarding is not null ? $"Willkommen bei {company.Name}" : reset ? "Neues Einmalpasswort für EstrichONE" : "Ihr Zugang zu EstrichONE";
        var (document, section) = PdfLetter.Create(onboarding is not null ? "Onboarding" : reset ? "Neues Einmalpasswort" : "Ihr Zugang zu EstrichONE", company,
            ["Persönlich und vertraulich", user.DisplayName, $"z. Hd. {user.DisplayName}, im Hause", company.Street ?? "", $"{company.PostalCode} {company.City}".Trim()],
            [("Datum", PdfLetter.Today(clock)), ("Ansprechpartner", company.Name), ("Telefon", company.Phone), ("E-Mail", company.Email)],
            subject);
        section.AddParagraph($"Guten Tag {user.DisplayName},").Format.SpaceAfter = Unit.FromMillimeter(4);
        if (onboarding is not null)
        {
            var welcome = section.AddParagraph($"herzlich willkommen bei {company.Name}. Nachstehend erhalten Sie Ihre Zugangsdaten für EstrichONE.");
            welcome.Format.SpaceAfter = Unit.FromMillimeter(3);
            var facts = new List<(string, string)>();
            if (!string.IsNullOrWhiteSpace(onboarding.JobTitle)) facts.Add(("Tätigkeit", onboarding.JobTitle));
            if (onboarding.Crews.Count > 0) facts.Add(("Kolonne", string.Join(", ", onboarding.Crews)));
            if (onboarding.EntryDate is { } entry) facts.Add(("Eintritt", entry.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.GetCultureInfo("de-DE"))));
            if (facts.Count > 0)
            {
                Table(section, facts.Select(f => (f.Item1, f.Item2, false)));
            }

            Heading(section, "Ihre Zugangsdaten");
        }

        section.AddParagraph(onboarding is not null ? "Anmeldung im Browser und in der App:" : reset
            ? "Ihr Passwort für EstrichONE wurde zurückgesetzt. Ihre neuen Zugangsdaten:"
            : "für Sie wurde ein Zugang zu EstrichONE eingerichtet. Ihre Zugangsdaten:");

        Table(section, [("Adresse", serverUrl, false), ("Benutzername", user.UserName, true), ("Einmalpasswort", password, true)]);
        if (onboarding is not null)
        {
            var must = section.AddParagraph("Das Einmalpasswort gilt nur für die erste Anmeldung.");
            must.Style = "Muted";
            must.Format.SpaceBefore = Unit.FromMillimeter(1);
        }

        Heading(section, onboarding is not null ? "Erste Schritte" : "So geht es los");
        foreach (var (n, step) in new[]
        {
            (1, $"Adresse {serverUrl} im Browser öffnen."),
            (2, "Mit Benutzername und Einmalpasswort anmelden."),
            (3, "Eigenes Passwort festlegen. Das Einmalpasswort gilt danach nicht mehr."),
            (4, "App „EstrichONE“ (iPhone, iPad) installieren, Adresse eintragen und anmelden. Firmengeräte richtet die IT per QR-Code ein."),
        })
        {
            var p = section.AddParagraph($"{n}.\t{step}");
            p.Format.LeftIndent = Unit.FromMillimeter(6);
            p.Format.FirstLineIndent = Unit.FromMillimeter(-6);
            p.Format.TabStops.AddTabStop(Unit.FromMillimeter(6));
        }

        if (onboarding?.DeviceCode is { } code)
        {
            Heading(section, "Handy einrichten");
            var device = section.AddTable();
            device.Borders.Visible = false;
            device.AddColumn(Unit.FromMillimeter(40));
            device.AddColumn(Unit.FromMillimeter(120));
            var row = device.AddRow();
            if (onboarding.DeviceQrPng is { Length: > 0 } qr)
            {
                var image = row.Cells[0].AddImage(PdfReport.ImageSource(qr));
                image.Width = Unit.FromMillimeter(34);
                image.LockAspectRatio = true;
            }

            var text = row.Cells[1].AddParagraph("App „EstrichONE“ öffnen, „Gerät einrichten“ wählen, QR-Code scannen oder Code eingeben:");
            text.Format.SpaceAfter = Unit.FromMillimeter(2);
            var codeText = row.Cells[1].AddParagraph().AddFormattedText(code, TextFormat.Bold);
            codeText.Font.Size = 14;
            if (onboarding.DeviceCodeExpiresAt is { } expires)
            {
                var valid = row.Cells[1].AddParagraph($"Gültig bis {PdfReport.DateTime(expires)}.");
                valid.Style = "Muted";
                valid.Format.SpaceBefore = Unit.FromMillimeter(2);
            }
        }

        if (onboarding is not null && (onboarding.ContactName ?? onboarding.ContactPhone ?? onboarding.ContactEmail) is not null)
        {
            Heading(section, "Ihr Ansprechpartner");
            section.AddParagraph(string.Join(", ", new[] { onboarding.ContactName, onboarding.ContactPhone, onboarding.ContactEmail }.Where(v => !string.IsNullOrWhiteSpace(v))));
        }

        if (onboarding is not null)
        {
            Heading(section, "Datenschutz");
            var privacy = section.AddParagraph("EstrichONE verarbeitet Ihre Daten (Name, Kontakt, Einsätze, Arbeitszeiten, Fotos) nur zur Organisation der Arbeit. "
                + "Personalunterlagen und Krankmeldungen sehen nur berechtigte Personen. Auskunft: Personalabteilung.");
            privacy.Style = "Muted";
        }

        var hint = section.AddParagraph("Bitte vertraulich aufbewahren und das Passwort nicht weitergeben.");
        hint.Format.SpaceBefore = Unit.FromMillimeter(5);
        PdfReport.AddClosing(section, company, null);
        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    private static void Heading(Section section, string text) => section.AddParagraph(text, StyleNames.Heading2);

    /// <summary>
    /// Zugangsdaten: Bezeichnung klein, Wert in der gleich breiten Schrift der Hausschrift (IBM Plex Mono), damit Zeichen wie l, I und 1 oder
    /// O und 0 im Passwort eindeutig lesbar sind; Linien oben und unten wie im Beleg.
    /// </summary>
    private static void Table(Section section, IEnumerable<(string Label, string Value, bool Strong)> rows)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.AddColumn(Unit.FromMillimeter(40));
        table.AddColumn(Unit.FromMillimeter(125));
        var list = rows.ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var (label, value, strong) = list[i];
            var row = table.AddRow();
            row.TopPadding = Unit.FromPoint(3);
            row.BottomPadding = Unit.FromPoint(3);
            row.VerticalAlignment = VerticalAlignment.Center;
            if (i == 0)
            {
                row.Borders.Top.Width = 0.75;
                row.Borders.Top.Color = PdfReport.Text;
            }

            row.Borders.Bottom.Width = i == list.Count - 1 ? 0.75 : 0.25;
            row.Borders.Bottom.Color = i == list.Count - 1 ? PdfReport.Text : PdfReport.Line;
            row.Cells[0].AddParagraph(label).Style = "Label";
            var p = row.Cells[1].AddParagraph();
            p.Format.SpaceAfter = 0;
            var text = p.AddFormattedText(value, strong ? TextFormat.Bold : TextFormat.NotBold);
            text.Font.Size = strong ? 11 : 9.5;
            text.Font.Name = PdfReport.Mono;
        }
    }

    /// <summary>Brief per E-Mail (wenn eingeschaltet und ein Konto eingerichtet ist); liefert true bei Versand.</summary>
    public async Task<bool> MailAsync(User user, string password, string serverUrl, bool reset, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            return false;
        }

        var pdf = await RenderAsync(user, password, serverUrl, reset, cancellationToken);
        // Das Einmalpasswort steht nur im angehängten Brief, nicht im Klartext der Mail.
        var values = new Dictionary<string, string?>
        {
            ["name"] = user.DisplayName, ["benutzername"] = user.UserName, ["link"] = serverUrl, ["passwort"] = "siehe angehängten Zugangsbrief",
        };
        try
        {
            var id = await mail.QueueTemplateAsync(reset ? MailTemplateKeys.PasswordReset : MailTemplateKeys.UserWelcome, user.Email, values,
                $"user:{user.Id}", [new MailAttachment($"Zugangsbrief {user.UserName}.pdf", "application/pdf", pdf)], cancellationToken);
            return id is not null;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

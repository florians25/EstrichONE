using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>Kopf der Kundenseiten.</summary>
internal sealed record InquiryPageFrame(string Company, bool HasLogo, string Color, bool Embedded, CompanyInfo? Contact, DateTimeOffset? MaintenanceAt = null);

/// <summary>
/// Kundenseiten (Webformular, Danke, Kundenportal) als schlankes HTML vom Server: laden schnell, funktionieren ohne Skript und in jeder Website.
/// Alle Texte und Eingaben werden maskiert; Stil und Skript laufen nur mit der Einmalkennung der Content-Security-Policy.
/// </summary>
internal static class InquiryPages
{
    public const int MaxFiles = 5;
    public const int MaxFileMegabytes = 10;
    public const int MaxTotalMegabytes = 25;
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public static string Nonce() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));

    /// <param name="framing">Zusätzliche Websites, die einbetten dürfen; null = gar nicht einbettbar.</param>
    public static string Policy(string nonce, IReadOnlyList<string>? framing) =>
        $"default-src 'none'; img-src 'self' data: blob:; font-src 'self'; style-src 'nonce-{nonce}'; script-src 'nonce-{nonce}'; form-action 'self'; base-uri 'none'; "
        + $"frame-ancestors {(framing is null ? "'none'" : string.Join(' ', framing.Prepend("'self'")))}";

    private static string E(string? text) => CustomerMailHtml.Encode(text);

    private static string Paragraphs(string text) =>
        string.Concat(text.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => $"<p>{string.Join("<br>", p.Trim('\n').Split('\n').Select(E))}</p>"));

    private static string When(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Berlin).ToString("dd.MM.yyyy, HH:mm", German) + " Uhr";

    // Formular

    public static string Form(InquiryFormView view, InquiryPageFrame frame, string nonce)
    {
        var form = view.Form;
        var b = new StringBuilder();
        b.Append("<h1>").Append(E(form.Title)).Append("</h1>");
        if (form.Intro is { } intro)
        {
            b.Append("<div class=\"intro\">").Append(Paragraphs(intro)).Append("</div>");
        }

        if (view.Preview)
        {
            b.Append("<p class=\"hint\">Vorschau. Eingaben werden nicht gesendet.</p>");
        }

        MaintenanceHint(b, frame);
        if (view.Message is { } message || view.Errors.Count > 0)
        {
            b.Append("<div class=\"alert\" role=\"alert\" tabindex=\"-1\" id=\"meldung\">")
                .Append(E(view.Message ?? "Bitte prüfen Sie die markierten Felder.")).Append("</div>");
        }

        var sections = Sections(form.Fields);
        var steps = form.Steps && sections.Count > 1;
        b.Append("<form method=\"post\" enctype=\"multipart/form-data\" novalidate").Append(view.Preview ? " data-vorschau" : string.Empty)
            .Append(steps ? " data-schritte" : string.Empty).Append('>');
        b.Append("<input type=\"hidden\" name=\"_kennung\" value=\"").Append(E(view.Ticket)).Append("\">");
        // Für Menschen unsichtbar; automatische Einträge füllen es aus.
        b.Append("<div class=\"weg\" aria-hidden=\"true\"><label for=\"f-webseite\">Dieses Feld bitte leer lassen</label>")
            .Append("<input id=\"f-webseite\" name=\"_webseite\" type=\"text\" tabindex=\"-1\" autocomplete=\"off\"></div>");
        for (var i = 0; i < sections.Count; i++)
        {
            var (title, fields) = sections[i];
            b.Append("<fieldset class=\"abschnitt\">").Append(title is null ? string.Empty : $"<legend tabindex=\"-1\">{E(title)}</legend>").Append("<div class=\"felder\">");
            var narrow = fields.Any(f => f.Key == InquiryFieldKeys.SitePostalCode && f.Half) && fields.Any(f => f.Key == InquiryFieldKeys.SiteCity && f.Half);
            foreach (var field in fields)
            {
                Field(b, field, view.Values.GetValueOrDefault(field.Key), view.Errors.GetValueOrDefault(field.Key), narrow, form.Fields.Any(f => f.Key == InquiryFieldKeys.FirstName));
            }

            if (i == sections.Count - 1)
            {
                Consent(b, view);
            }

            b.Append("</div></fieldset>");
        }

        b.Append("<div class=\"fuss\"><button type=\"submit\">").Append(E(form.SubmitText)).Append("</button><span class=\"klein\">* Pflichtangabe</span></div></form>");
        if (!frame.Embedded)
        {
            ContactLine(b, frame, "Lieber persönlich? Sie erreichen uns");
        }

        return Page(form.Title, b.ToString(), frame with { HasLogo = frame.HasLogo && form.ShowLogo }, nonce, form.Key);
    }

    private static void Consent(StringBuilder b, InquiryFormView view)
    {
        var error = view.Errors.GetValueOrDefault("_einwilligung");
        b.Append("<div class=\"feld einwilligung\"><label class=\"wahl\"><input id=\"f-einwilligung\" type=\"checkbox\" name=\"_einwilligung\" value=\"ja\" required")
            .Append(view.Values.ContainsKey("_einwilligung") ? " checked" : string.Empty)
            .Append(error is null ? string.Empty : " aria-invalid=\"true\" aria-describedby=\"f-einwilligung-e\"").Append("><span>").Append(E(view.Form.ConsentText));
        if (view.Form.PrivacyUrl is { } privacy)
        {
            b.Append(" <a href=\"").Append(E(privacy)).Append("\" target=\"_blank\" rel=\"noopener noreferrer\">Datenschutzerklärung</a>");
        }

        b.Append(" <span class=\"pflicht\" aria-hidden=\"true\">*</span></span></label>");
        Error(b, "f-einwilligung", error);
        b.Append("</div>");
    }

    private const string Project = "Ihr Projekt";
    private const string Contact = "Ihre Kontaktdaten";

    /// <summary>
    /// Längere Formulare in Abschnitte gliedern: zusammenhängende Felder zu Bauvorhaben, Baustelle und Kontakt. Die Reihenfolge des Betriebs bleibt;
    /// kurze oder stark gemischte Formulare bleiben ungeteilt.
    /// </summary>
    internal static IReadOnlyList<(string? Title, IReadOnlyList<InquiryFormField> Fields)> Sections(IReadOnlyList<InquiryFormField> fields)
    {
        // Eigene Fragen und Nachricht gehören zum laufenden Abschnitt; nach den Kontaktdaten beginnt die Nachricht einen eigenen.
        static string Group(string key, string? current) => key switch
        {
            InquiryFieldKeys.Name or InquiryFieldKeys.FirstName or InquiryFieldKeys.Company or InquiryFieldKeys.Email or InquiryFieldKeys.Phone => Contact,
            InquiryFieldKeys.SiteStreet or InquiryFieldKeys.SitePostalCode or InquiryFieldKeys.SiteCity => current == Contact ? Contact : "Baustelle",
            InquiryFieldKeys.Message or InquiryFieldKeys.Files => current is null or Project ? Project : "Nachricht",
            _ when InquiryFieldKeys.Standard.ContainsKey(key) => Project,
            _ => current ?? Project,
        };

        var runs = new List<(string? Title, IReadOnlyList<InquiryFormField> Fields)>();
        foreach (var field in fields)
        {
            var title = Group(field.Key, runs.Count > 0 ? runs[^1].Title : null);
            if (runs.Count > 0 && runs[^1].Title == title)
            {
                ((List<InquiryFormField>)runs[^1].Fields).Add(field);
            }
            else
            {
                runs.Add((title, new List<InquiryFormField> { field }));
            }
        }

        if (fields.Count < 7 || runs.Count is < 2 or > 4)
        {
            return [(null, fields)];
        }

        return runs.Select((r, i) => (runs.Take(i).Any(p => p.Title == r.Title) ? "Weitere Angaben" : r.Title, r.Fields)).ToList();
    }

    private static void Field(StringBuilder b, InquiryFormField f, string? value, string? error, bool narrow, bool split)
    {
        var id = $"f-{f.Key}";
        var described = string.Join(' ', new[] { f.Help is null && f.Kind != InquiryFieldKind.Files ? null : $"{id}-h", error is null ? null : $"{id}-e" }.OfType<string>());
        var example = f.Placeholder is null || f.Kind is InquiryFieldKind.Select or InquiryFieldKind.Checkbox or InquiryFieldKind.Files or InquiryFieldKind.Date
            ? string.Empty : $" placeholder=\"{E(f.Placeholder)}\"";
        var common = $" id=\"{id}\" name=\"{E(f.Key)}\"{(f.Required ? " required" : string.Empty)}{(error is null ? string.Empty : " aria-invalid=\"true\"")}"
            + (described.Length == 0 ? string.Empty : $" aria-describedby=\"{described}\"") + example;
        var width = narrow && f.Key == InquiryFieldKeys.SitePostalCode ? " plz" : narrow && f.Key == InquiryFieldKeys.SiteCity ? " ort" : f.Half ? " halb" : string.Empty;
        b.Append("<div class=\"feld").Append(width).Append(f.Key is InquiryFieldKeys.Email or InquiryFieldKeys.Phone ? " kontaktweg" : string.Empty).Append("\">");
        var star = f.Required ? " <span class=\"pflicht\" aria-hidden=\"true\">*</span>" : string.Empty;
        if (f.Kind == InquiryFieldKind.Checkbox)
        {
            b.Append("<label class=\"wahl\"><input type=\"checkbox\" value=\"ja\"").Append(common).Append(value is null ? string.Empty : " checked").Append("><span>")
                .Append(E(f.Label)).Append(star).Append("</span></label>");
        }
        else if (f.Kind == InquiryFieldKind.Select && f.Options is { Count: <= 5 } options)
        {
            // Wenige Möglichkeiten offen zeigen: ein Fingertipp statt Liste öffnen, lesen, wählen.
            b.Append("<div class=\"titel\" id=\"").Append(id).Append("-t\">").Append(E(f.Label)).Append(star).Append("</div><div class=\"kacheln").Append(options.All(o => o.Split(' ', '-').All(w => w.Length <= 11)) ? " eng" : string.Empty).Append("\" role=\"radiogroup\" id=\"")
                .Append(id).Append("\" aria-labelledby=\"").Append(id).Append("-t\"").Append(f.Required ? " aria-required=\"true\"" : string.Empty)
                .Append(error is null ? string.Empty : " aria-invalid=\"true\"").Append(described.Length == 0 ? string.Empty : $" aria-describedby=\"{described}\"").Append('>');
            foreach (var option in options)
            {
                b.Append("<label><input type=\"radio\" name=\"").Append(E(f.Key)).Append("\" value=\"").Append(E(option)).Append('"')
                    .Append(f.Required ? " required" : string.Empty).Append(option == value ? " checked" : string.Empty).Append("><span>").Append(E(option)).Append("</span></label>");
            }

            b.Append("</div>");
        }
        else
        {
            b.Append("<label for=\"").Append(id).Append("\">").Append(E(f.Label)).Append(star).Append("</label>");
            switch (f.Kind)
            {
                case InquiryFieldKind.Textarea:
                    b.Append("<textarea rows=\"5\"").Append(common).Append('>').Append(E(value)).Append("</textarea>");
                    break;
                case InquiryFieldKind.Select:
                    b.Append("<select").Append(common).Append("><option value=\"\">Bitte auswählen</option>");
                    foreach (var option in f.Options ?? [])
                    {
                        b.Append("<option").Append(option == value ? " selected" : string.Empty).Append('>').Append(E(option)).Append("</option>");
                    }

                    b.Append("</select>");
                    break;
                case InquiryFieldKind.Files:
                    Files(b, common);
                    break;
                default:
                    var type = f.Kind switch
                    {
                        InquiryFieldKind.Email => "type=\"email\" autocomplete=\"email\"",
                        InquiryFieldKind.Phone => "type=\"tel\" autocomplete=\"tel\"",
                        InquiryFieldKind.Date => $"type=\"date\"{(f.Key == InquiryFieldKeys.DesiredStart ? " data-ab-heute" : string.Empty)}",
                        InquiryFieldKind.Number => "type=\"text\" inputmode=\"decimal\" data-zahl",
                        _ => f.Key switch
                        {
                            InquiryFieldKeys.Name => $"type=\"text\" autocomplete=\"{(split ? "family-name" : "name")}\"",
                            InquiryFieldKeys.FirstName => "type=\"text\" autocomplete=\"given-name\"",
                            InquiryFieldKeys.Company => "type=\"text\" autocomplete=\"organization\"",
                            InquiryFieldKeys.SiteStreet => "type=\"text\" autocomplete=\"address-line1\"",
                            InquiryFieldKeys.SitePostalCode => "type=\"text\" inputmode=\"numeric\" autocomplete=\"postal-code\"",
                            InquiryFieldKeys.SiteCity => "type=\"text\" autocomplete=\"address-level2\"",
                            _ => "type=\"text\"",
                        },
                    };
                    b.Append("<input ").Append(type).Append(common).Append(" value=\"").Append(E(value)).Append("\">");
                    break;
            }
        }

        var help = f.Help ?? (f.Kind == InquiryFieldKind.Files ? $"Bis zu {MaxFiles} Fotos oder PDF-Dateien, je höchstens {MaxFileMegabytes} MB." : null);
        if (help is not null)
        {
            b.Append("<div class=\"klein hinweis\" id=\"").Append(id).Append("-h\">").Append(E(help)).Append("</div>");
        }

        b.Append(f.Kind == InquiryFieldKind.Files ? FileList : string.Empty);
        Error(b, id, error);
        b.Append("</div>");
    }

    /// <summary>Dateiauswahl: ohne Skript das Feld des Browsers, mit Skript eine Fläche zum Antippen oder Hineinziehen.</summary>
    private static void Files(StringBuilder b, string attributes) =>
        b.Append("<div class=\"ablage\"><div class=\"ablagetext\" aria-hidden=\"true\"><strong>Dateien auswählen</strong><span class=\"ziehen\"> oder hierher ziehen</span></div>")
            .Append("<input type=\"file\" multiple accept=\"image/jpeg,image/png,image/webp,image/heic,application/pdf\"").Append(attributes).Append("></div>");

    private const string FileList = "<ul class=\"dateien\" aria-live=\"polite\"></ul>";

    /// <summary>Warnung kurz vor Wartung oder Update: Danach nimmt die Seite nichts an.</summary>
    private static void MaintenanceHint(StringBuilder b, InquiryPageFrame frame)
    {
        if (frame.MaintenanceAt is not { } at)
        {
            return;
        }

        b.Append("<div class=\"hint warnung\" role=\"status\"><strong>Wartungsarbeiten ab ").Append(TimeZoneInfo.ConvertTime(at, Berlin).ToString("HH:mm", German))
            .Append(" Uhr.</strong> Danach ist diese Seite vorübergehend nicht verfügbar. ");
        if (frame.Contact?.Email is { } email)
        {
            b.Append("Sie erreichen uns dann direkt per E-Mail an <a href=\"mailto:").Append(E(email)).Append("?subject=Anfrage\">").Append(E(email)).Append("</a>.");
        }
        else
        {
            b.Append("Bitte senden Sie Ihre Eingaben vorher ab.");
        }

        b.Append("</div>");
    }

    private static void ContactLine(StringBuilder b, InquiryPageFrame frame, string lead)
    {
        if (frame.Contact is not { } c || (c.Phone ?? c.Email) is null)
        {
            return;
        }

        b.Append("<p class=\"klein kontakt\">").Append(E(lead));
        if (c.Phone is { } phone)
        {
            b.Append(" unter ").Append(PhoneLink(phone));
        }

        if (c.Email is { } email)
        {
            b.Append(c.Phone is null ? " unter " : " oder ").Append("<a href=\"mailto:").Append(E(email)).Append("\">").Append(E(email)).Append("</a>");
        }

        b.Append(".</p>");
    }

    private static void Error(StringBuilder b, string id, string? error)
    {
        if (error is not null)
        {
            b.Append("<div class=\"fehler\" id=\"").Append(id).Append("-e\">").Append(E(error)).Append("</div>");
        }
    }

    public static string Thanks(InquiryForm form, InquiryReceipt? receipt, string? statusUrl, InquiryPageFrame frame, string nonce)
    {
        var b = new StringBuilder("<div class=\"fertig\" id=\"meldung\" tabindex=\"-1\"><div class=\"haken\" aria-hidden=\"true\"></div><h1>Vielen Dank</h1>");
        b.Append(Paragraphs(form.ThanksText ?? "Ihre Anfrage ist bei uns eingegangen. Wir melden uns in Kürze bei Ihnen."));
        if (receipt is { Number.Length: > 0 })
        {
            b.Append("<p>Ihre Anfragenummer: <strong>").Append(E(receipt.Number)).Append("</strong></p>");
        }

        if (receipt?.MailQueued == true)
        {
            b.Append("<p>Sie erhalten gleich eine Bestätigung per E-Mail.</p>");
        }

        if (statusUrl is not null)
        {
            b.Append("<p><a class=\"knopf\" href=\"").Append(E(statusUrl)).Append("\" target=\"_blank\" rel=\"noopener noreferrer\">Zum Kundenportal</a></p>")
                .Append("<p class=\"klein\">Tipp: Speichern Sie die Seite als Lesezeichen.</p>");
        }

        return Page("Vielen Dank", b.Append("</div>").ToString(), frame with { HasLogo = frame.HasLogo && form.ShowLogo }, nonce, form.Key);
    }

    /// <summary>Einfache Meldung (Formular nicht verfügbar, Link ungültig).</summary>
    public static string Notice(string title, string text, InquiryPageFrame frame, string nonce) =>
        Page(title, $"<h1>{E(title)}</h1>{Paragraphs(text)}", frame, nonce, null);

    // Kundenportal

    /// <summary>Stand für den Kunden, gleich im Kundenportal und in der E-Mail: Schritt, Überschrift, Erklärung.</summary>
    public static (int Step, string Headline, string Text) StatusText(InquiryStatus status) => status switch
    {
        InquiryStatus.InProgress => (1, "Ihre Anfrage ist in Bearbeitung", "Wir prüfen Ihre Angaben und melden uns bei Ihnen."),
        InquiryStatus.Converted => (2, "Ihre Anfrage ist übernommen", "Wir haben einen Vorgang für Ihr Bauvorhaben angelegt und stimmen die nächsten Schritte mit Ihnen ab."),
        InquiryStatus.Cancelled => (2, "Ihre Anfrage ist abgeschlossen", "Wenn Sie noch Fragen haben, schreiben Sie uns gern."),
        _ => (0, "Ihre Anfrage ist eingegangen", "Wir sehen sie uns an und melden uns bei Ihnen."),
    };

    public static string StatusName(InquiryStatus status) => status switch
    {
        InquiryStatus.InProgress => "In Bearbeitung",
        InquiryStatus.Converted => "Übernommen",
        InquiryStatus.Cancelled => "Abgeschlossen",
        _ => "Eingegangen",
    };

    public static string Status(CallRecord call, IReadOnlyList<InquiryEntry> entries, IReadOnlyList<string> files, string? error, string? draft, bool sent, InquiryPageFrame frame, string nonce)
    {
        var (step, headline, text) = StatusText(call.InquiryStatus);
        var b = new StringBuilder("<div class=\"kopf\"><div class=\"kopfzeile\"><div>");
        b.Append("<span class=\"stand s").Append(step).Append(call.InquiryStatus == InquiryStatus.Converted ? " gut" : string.Empty).Append("\">").Append(StatusName(call.InquiryStatus)).Append("</span>");
        b.Append("<p class=\"klein\">Anfrage ").Append(E(call.Number)).Append(" vom ").Append(TimeZoneInfo.ConvertTime(call.CalledAt, Berlin).ToString("dd.MM.yyyy", German)).Append("</p>");
        b.Append("<h1>").Append(headline).Append("</h1>").Append(Paragraphs(text)).Append("</div>").Append(frame.HasLogo ? Logo(frame) : string.Empty).Append("</div>");
        MaintenanceHint(b, frame);
        b.Append("<ol class=\"schritte\">");
        var names = new[] { "Eingegangen", "In Bearbeitung", call.InquiryStatus == InquiryStatus.Converted ? "Übernommen" : "Abgeschlossen" };
        for (var i = 0; i < names.Length; i++)
        {
            b.Append("<li class=\"").Append(i <= step ? "an" : "aus").Append('"').Append(i == step ? " aria-current=\"step\"" : string.Empty).Append("><span></span>").Append(names[i]).Append("</li>");
        }

        b.Append("</ol></div><div class=\"raster\"><section class=\"kachel\"><h2>Nachrichten</h2>");
        if (entries.Count == 0)
        {
            b.Append("<p class=\"klein\">Noch keine Nachrichten. Fragen oder Ergänzungen können Sie uns hier direkt schreiben.</p>");
        }

        foreach (var entry in entries)
        {
            var own = entry.Kind == InquiryEntryKind.CustomerMessage;
            b.Append("<div class=\"nachricht").Append(own ? " eigene" : string.Empty).Append("\"><div class=\"klein\">").Append(own ? "Sie" : E(frame.Company)).Append(", ")
                .Append(When(entry.At)).Append("</div>").Append(Paragraphs(entry.Text ?? string.Empty)).Append("</div>");
        }

        if (sent)
        {
            b.Append("<div class=\"ok\" role=\"status\" id=\"meldung\" tabindex=\"-1\">Ihre Nachricht ist angekommen.</div>");
        }

        if (error is not null)
        {
            b.Append("<div class=\"alert\" role=\"alert\" id=\"meldung\" tabindex=\"-1\">").Append(E(error)).Append("</div>");
        }

        b.Append("<form method=\"post\" enctype=\"multipart/form-data\" novalidate><div class=\"felder\"><div class=\"feld\"><label for=\"f-text\">Nachricht an uns</label>")
            .Append("<textarea id=\"f-text\" name=\"text\" rows=\"4\" maxlength=\"3000\" required>").Append(E(draft)).Append("</textarea></div>")
            .Append("<div class=\"feld\"><label for=\"f-files\">Fotos oder Pläne (freiwillig)</label>");
        Files(b, " id=\"f-files\" name=\"files\"");
        b.Append(FileList).Append("</div></div><div class=\"fuss\"><button type=\"submit\">Nachricht senden</button></div></form></section><aside class=\"seite\">");
        Details(b, call, files);
        ContactCard(b, frame);
        b.Append("</aside></div>");
        return Page($"Anfrage {call.Number}", b.ToString(), frame, nonce, null, true);
    }

    /// <summary>Eckdaten der Anfrage. Notizen und Zusatzangaben bleiben draußen: Das Büro kann sie ergänzt haben.</summary>
    private static void Details(StringBuilder b, CallRecord call, IReadOnlyList<string> files)
    {
        var site = string.Join(", ", new[] { call.SiteStreet, $"{call.SitePostalCode} {call.SiteCity}".Trim() }.Where(s => !string.IsNullOrWhiteSpace(s)));
        b.Append("<section class=\"kachel\"><h2>Ihre Anfrage</h2><dl>");
        foreach (var (label, value) in new (string, string?)[]
        {
            ("Anliegen", call.Subject), ("Baustelle", site), ("Fläche", call.AreaSquareMeters is { } area ? $"{area.ToString("0.##", German)} m²" : null),
            ("Estrich", call.ScreedType), ("Wunschtermin", call.DesiredStart?.ToString("dd.MM.yyyy", German)),
        })
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                b.Append("<div><dt>").Append(label).Append("</dt><dd>").Append(E(value)).Append("</dd></div>");
            }
        }

        b.Append("</dl></section>");
        if (files.Count > 0)
        {
            b.Append("<section class=\"kachel\"><h2>Ihre Dateien</h2><ul class=\"liste\">").AppendJoin(string.Empty, files.Select(f => $"<li><span class=\"art\" aria-hidden=\"true\">{(f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "PDF" : "Foto")}</span><span>{E(f)}</span></li>")).Append("</ul></section>");
        }
    }

    private static void ContactCard(StringBuilder b, InquiryPageFrame frame)
    {
        b.Append("<section class=\"kachel\"><h2>Ihr Kontakt</h2><dl><div><dt>Betrieb</dt><dd>").Append(E(frame.Company));
        if (frame.Contact is { } c)
        {
            foreach (var line in new[] { c.Street, $"{c.PostalCode} {c.City}".Trim() }.Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                b.Append("<br>").Append(E(line));
            }

            b.Append("</dd></div>");
            if (c.Phone is { } phone)
            {
                b.Append("<div><dt>Telefon</dt><dd>").Append(PhoneLink(phone)).Append("</dd></div>");
            }

            if (c.Email is { } email)
            {
                b.Append("<div><dt>E-Mail</dt><dd><a href=\"mailto:").Append(E(email)).Append("\">").Append(E(email)).Append("</a></dd></div>");
            }
        }
        else
        {
            b.Append("</dd></div>");
        }

        b.Append("</dl></section>");
    }

    private static string PhoneLink(string phone) =>
        $"<a href=\"tel:{E(new string(phone.Where(ch => char.IsAsciiDigit(ch) || ch == '+').ToArray()))}\">{E(phone)}</a>";

    private static string Logo(InquiryPageFrame frame) => $"<img class=\"logo\" src=\"/api/v1/company/logo\" alt=\"{E(frame.Company)}\">";

    // Rahmen

    private static string Page(string title, string body, InquiryPageFrame frame, string nonce, string? key, bool portal = false)
    {
        var ink = Luminance(frame.Color) > 0.45 ? "#1a1a1a" : "#ffffff";
        var head = frame.Embedded ? string.Empty
            : $"<header class=\"leiste\"><strong>{E(frame.Company)}</strong>{(portal ? "<span>Kundenportal</span>" : string.Empty)}</header>";
        var logo = !portal && !frame.Embedded && frame.HasLogo ? Logo(frame) : string.Empty;
        var foot = frame.Embedded ? string.Empty : "<footer class=\"ende klein\">" + (portal ? "Dieser Link ist persönlich. Bitte geben Sie ihn nicht weiter. " : string.Empty) + "Bereitgestellt mit EstrichONE.</footer>";
        var script = InquiryPageAssets.Script.Replace("__FORMULAR__", key is null ? "null" : $"'{key}'", StringComparison.Ordinal);
        return $"""
            <!doctype html>
            <html lang="de"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex">
            <title>{E(title)}</title><style nonce="{nonce}">:root{"{"}--haupt:{frame.Color};--schrift:{ink}{"}"}{InquiryPageAssets.Css}</style></head>
            <body class="{(frame.Embedded ? "eingebettet" : "frei")}">{head}<main{(portal ? " class=\"portal\"" : string.Empty)}>{logo}{body}</main>{foot}<script nonce="{nonce}">{script}</script></body></html>
            """;
    }

    /// <summary>Relative Helligkeit nach WCAG, damit die Schrift auf der Hauptfarbe lesbar bleibt.</summary>
    private static double Luminance(string color)
    {
        double Channel(int start)
        {
            var c = int.Parse(color.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }
}

/// <param name="Values">Eingaben, die nach einem Fehler stehen bleiben.</param>
/// <param name="Ticket">Signierte Kennung (Vorgang und Zeitpunkt des Aufrufs).</param>
internal sealed record InquiryFormView(InquiryForm Form, string Ticket, IReadOnlyDictionary<string, string> Values, IReadOnlyDictionary<string, string> Errors, string? Message,
    bool Preview);

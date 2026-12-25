using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>Kopf der Kundenseiten.</summary>
internal sealed record InquiryPageFrame(string Company, bool HasLogo, string Color, bool Embedded, CompanyInfo? Contact);

/// <summary>
/// Kundenseiten (Webformular, Danke, Statusseite) als schlankes HTML vom Server: laden schnell, funktionieren ohne Skript und in jeder Website.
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
        $"default-src 'none'; img-src 'self' data:; style-src 'nonce-{nonce}'; script-src 'nonce-{nonce}'; form-action 'self'; base-uri 'none'; "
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

        if (view.Message is { } message || view.Errors.Count > 0)
        {
            b.Append("<div class=\"alert\" role=\"alert\" tabindex=\"-1\" id=\"meldung\">")
                .Append(E(view.Message ?? "Bitte prüfen Sie die markierten Felder.")).Append("</div>");
        }

        b.Append("<form method=\"post\" enctype=\"multipart/form-data\" novalidate").Append(view.Preview ? " data-vorschau" : string.Empty).Append('>');
        b.Append("<input type=\"hidden\" name=\"_kennung\" value=\"").Append(E(view.Ticket)).Append("\">");
        // Für Menschen unsichtbar; automatische Einträge füllen es aus.
        b.Append("<div class=\"feld weg\" aria-hidden=\"true\"><label for=\"f-webseite\">Dieses Feld bitte leer lassen</label>")
            .Append("<input id=\"f-webseite\" name=\"_webseite\" type=\"text\" tabindex=\"-1\" autocomplete=\"off\"></div>");
        b.Append("<div class=\"felder\">");
        foreach (var field in form.Fields)
        {
            Field(b, field, view.Values.GetValueOrDefault(field.Key), view.Errors.GetValueOrDefault(field.Key));
        }

        var consentError = view.Errors.GetValueOrDefault("_einwilligung");
        b.Append("<div class=\"feld\"><label class=\"wahl\"><input type=\"checkbox\" name=\"_einwilligung\" value=\"ja\" required")
            .Append(view.Values.ContainsKey("_einwilligung") ? " checked" : string.Empty).Append(consentError is null ? string.Empty : " aria-invalid=\"true\"")
            .Append("><span>").Append(E(form.ConsentText));
        if (form.PrivacyUrl is { } privacy)
        {
            b.Append(" <a href=\"").Append(E(privacy)).Append("\" target=\"_blank\" rel=\"noopener noreferrer\">Datenschutzerklärung</a>");
        }

        b.Append(" <span class=\"pflicht\" aria-hidden=\"true\">*</span></span></label>");
        Error(b, "f-einwilligung", consentError);
        b.Append("</div></div><div class=\"fuss\"><button type=\"submit\">").Append(E(form.SubmitText)).Append("</button><span class=\"klein\">* Pflichtangabe</span></div></form>");
        return Page(form.Title, b.ToString(), frame with { HasLogo = frame.HasLogo && form.ShowLogo }, nonce, form.Key);
    }

    private static void Field(StringBuilder b, InquiryFormField f, string? value, string? error)
    {
        var id = $"f-{f.Key}";
        var described = string.Join(' ', new[] { f.Help is null && f.Kind != InquiryFieldKind.Files ? null : $"{id}-h", error is null ? null : $"{id}-e" }.OfType<string>());
        var common = $" id=\"{id}\" name=\"{E(f.Key)}\"{(f.Required ? " required" : string.Empty)}{(error is null ? string.Empty : " aria-invalid=\"true\"")}"
            + (described.Length == 0 ? string.Empty : $" aria-describedby=\"{described}\"");
        b.Append("<div class=\"feld").Append(f.Half ? " halb" : string.Empty).Append("\">");
        var star = f.Required ? " <span class=\"pflicht\" aria-hidden=\"true\">*</span>" : string.Empty;
        if (f.Kind == InquiryFieldKind.Checkbox)
        {
            b.Append("<label class=\"wahl\"><input type=\"checkbox\" value=\"ja\"").Append(common).Append(value is null ? string.Empty : " checked").Append("><span>")
                .Append(E(f.Label)).Append(star).Append("</span></label>");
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
                    b.Append("<input type=\"file\" multiple accept=\"image/jpeg,image/png,image/webp,image/heic,application/pdf\"").Append(common).Append('>');
                    break;
                default:
                    var type = f.Kind switch
                    {
                        InquiryFieldKind.Email => "type=\"email\" autocomplete=\"email\"",
                        InquiryFieldKind.Phone => "type=\"tel\" autocomplete=\"tel\"",
                        InquiryFieldKind.Date => "type=\"date\"",
                        InquiryFieldKind.Number => "type=\"text\" inputmode=\"decimal\"",
                        _ => f.Key switch
                        {
                            InquiryFieldKeys.Name => "type=\"text\" autocomplete=\"name\"",
                            InquiryFieldKeys.Company => "type=\"text\" autocomplete=\"organization\"",
                            InquiryFieldKeys.SitePostalCode => "type=\"text\" inputmode=\"numeric\"",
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
            b.Append("<div class=\"klein\" id=\"").Append(id).Append("-h\">").Append(E(help)).Append("</div>");
        }

        Error(b, id, error);
        b.Append("</div>");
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
        var b = new StringBuilder("<div class=\"fertig\"><div class=\"haken\" aria-hidden=\"true\"></div><h1>Vielen Dank</h1>");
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
            b.Append("<p><a class=\"knopf\" href=\"").Append(E(statusUrl)).Append("\" target=\"_blank\" rel=\"noopener noreferrer\">Stand der Anfrage ansehen</a></p>")
                .Append("<p class=\"klein\">Tipp: Speichern Sie die Seite als Lesezeichen.</p>");
        }

        return Page("Vielen Dank", b.Append("</div>").ToString(), frame with { HasLogo = frame.HasLogo && form.ShowLogo }, nonce, form.Key);
    }

    /// <summary>Einfache Meldung (Formular nicht verfügbar, Link ungültig).</summary>
    public static string Notice(string title, string text, InquiryPageFrame frame, string nonce) =>
        Page(title, $"<h1>{E(title)}</h1>{Paragraphs(text)}", frame, nonce, null);

    // Statusseite

    public static string Status(CallRecord call, IReadOnlyList<InquiryEntry> entries, string? error, string? draft, bool sent, InquiryPageFrame frame, string nonce)
    {
        var (step, headline, text) = call.InquiryStatus switch
        {
            InquiryStatus.InProgress => (1, "Ihre Anfrage ist in Bearbeitung", "Wir prüfen Ihre Angaben und melden uns bei Ihnen."),
            InquiryStatus.Converted => (2, "Ihre Anfrage ist übernommen", "Wir haben einen Vorgang für Ihr Bauvorhaben angelegt und stimmen die nächsten Schritte mit Ihnen ab."),
            InquiryStatus.Cancelled => (2, "Ihre Anfrage ist abgeschlossen", "Wenn Sie noch Fragen haben, schreiben Sie uns gern."),
            _ => (0, "Ihre Anfrage ist eingegangen", "Wir sehen sie uns an und melden uns bei Ihnen."),
        };
        var b = new StringBuilder();
        b.Append("<p class=\"klein\">Anfrage ").Append(E(call.Number)).Append(" vom ").Append(TimeZoneInfo.ConvertTime(call.CalledAt, Berlin).ToString("dd.MM.yyyy", German)).Append("</p>");
        b.Append("<h1>").Append(headline).Append("</h1>").Append(Paragraphs(text));
        b.Append("<ol class=\"schritte\">");
        var names = new[] { "Eingegangen", "In Bearbeitung", call.InquiryStatus == InquiryStatus.Converted ? "Übernommen" : "Abgeschlossen" };
        for (var i = 0; i < names.Length; i++)
        {
            b.Append("<li class=\"").Append(i <= step ? "an" : "aus").Append('"').Append(i == step ? " aria-current=\"step\"" : string.Empty).Append("><span></span>").Append(names[i]).Append("</li>");
        }

        b.Append("</ol>");
        if (call.Subject is { } subject)
        {
            b.Append("<h2>Ihr Anliegen</h2><p>").Append(E(subject)).Append("</p>");
        }

        b.Append("<h2>Nachrichten</h2>");
        if (entries.Count == 0)
        {
            b.Append("<p class=\"klein\">Noch keine Nachrichten.</p>");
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

        b.Append("<form method=\"post\" enctype=\"multipart/form-data\"><div class=\"felder\"><div class=\"feld\"><label for=\"f-text\">Nachricht an uns</label>")
            .Append("<textarea id=\"f-text\" name=\"text\" rows=\"4\" maxlength=\"3000\" required>").Append(E(draft)).Append("</textarea></div>")
            .Append("<div class=\"feld\"><label for=\"f-files\">Fotos oder Pläne (freiwillig)</label><input id=\"f-files\" name=\"files\" type=\"file\" multiple ")
            .Append("accept=\"image/jpeg,image/png,image/webp,image/heic,application/pdf\"></div></div>")
            .Append("<div class=\"fuss\"><button type=\"submit\">Nachricht senden</button></div></form>");
        if (frame.Contact is { } c && (c.Phone ?? c.Email) is not null)
        {
            b.Append("<p class=\"klein kontakt\">Sie erreichen uns auch direkt");
            if (c.Phone is { } phone)
            {
                b.Append(" unter <a href=\"tel:").Append(E(new string(phone.Where(ch => char.IsAsciiDigit(ch) || ch == '+').ToArray()))).Append("\">").Append(E(phone)).Append("</a>");
            }

            if (c.Email is { } email)
            {
                b.Append(c.Phone is null ? " unter " : " oder ").Append("<a href=\"mailto:").Append(E(email)).Append("\">").Append(E(email)).Append("</a>");
            }

            b.Append(".</p>");
        }

        return Page($"Anfrage {call.Number}", b.ToString(), frame, nonce, null);
    }

    // Rahmen

    private static string Page(string title, string body, InquiryPageFrame frame, string nonce, string? key)
    {
        var ink = Luminance(frame.Color) > 0.45 ? "#1a1a1a" : "#ffffff";
        var head = frame.Embedded ? string.Empty
            : $"<header>{(frame.HasLogo ? $"<img src=\"/api/v1/company/logo\" alt=\"{E(frame.Company)}\">" : $"<strong>{E(frame.Company)}</strong>")}</header>";
        // Höhe an die einbettende Website melden (Skript im Einbettungscode); Absenden nur einmal; Sprung zur Meldung.
        var script = $$"""
            (function(){
            var k={{(key is null ? "null" : $"'{key}'")}};
            function h(){if(k&&parent!==window)parent.postMessage({estrichoneFormular:k,hoehe:Math.ceil(document.documentElement.getBoundingClientRect().height)},'*')}
            h();addEventListener('load',h);if(window.ResizeObserver)new ResizeObserver(h).observe(document.body);
            var m=document.getElementById('meldung');if(m){m.focus();m.scrollIntoView({block:'center'})}
            var f=document.querySelector('form');if(!f)return;
            f.addEventListener('submit',function(e){
            if(f.hasAttribute('data-vorschau')){e.preventDefault();return}
            var i=f.querySelector('input[type=file]'),s=0,n=i?i.files.length:0;for(var x=0;x<n;x++)s+=i.files[x].size;
            if(n>{{MaxFiles}}||s>{{MaxTotalMegabytes}}*1048576){e.preventDefault();alert('Bitte höchstens {{MaxFiles}} Dateien mit zusammen {{MaxTotalMegabytes}} MB auswählen.');return}
            var b=f.querySelector('button');setTimeout(function(){b.disabled=true;b.textContent='Wird gesendet'},0)});
            addEventListener('pageshow',function(e){if(e.persisted)location.reload()});
            })();
            """;
        return $"""
            <!doctype html>
            <html lang="de"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex">
            <title>{E(title)}</title><style nonce="{nonce}">:root{"{"}--haupt:{frame.Color};--schrift:{ink}{"}"}{Css}</style></head>
            <body class="{(frame.Embedded ? "eingebettet" : "frei")}">{head}<main>{body}</main><script nonce="{nonce}">{script}</script></body></html>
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

    private const string Css = """
        *{box-sizing:border-box}
        html{-webkit-text-size-adjust:100%}
        body{margin:0;font:16px/1.5 system-ui,-apple-system,"Segoe UI",Roboto,Arial,sans-serif;color:#1d2d3e;background:#fff}
        .frei{background:#f4f5f6;padding:24px 16px 48px}
        header{max-width:720px;margin:0 auto 16px;font-size:18px}
        header img{display:block;max-height:64px;max-width:260px}
        main{max-width:720px;margin:0 auto}
        .frei main{background:#fff;border:1px solid #d9dde1;border-radius:12px;padding:32px}
        .eingebettet main{padding:4px;max-width:none}
        h1{font-size:26px;line-height:1.25;margin:0 0 12px}
        h2{font-size:18px;margin:28px 0 8px}
        p{margin:0 0 12px;overflow-wrap:anywhere}
        a{color:#0a58b0}
        .felder{display:grid;grid-template-columns:1fr 1fr;gap:18px 16px;margin-top:20px}
        .feld{grid-column:1/-1;min-width:0}
        .halb{grid-column:auto}
        .weg{position:absolute;left:-9999px;width:1px;height:1px;overflow:hidden}
        label{display:block;font-weight:600;margin-bottom:6px}
        .wahl{display:flex;gap:10px;align-items:flex-start;font-weight:400;margin:0}
        .wahl input{width:20px;height:20px;margin:2px 0 0;flex:none;accent-color:var(--haupt)}
        input:not([type=checkbox]),select,textarea{width:100%;min-height:46px;padding:10px 12px;font:inherit;color:inherit;background:#fff;border:1px solid #8396a8;border-radius:8px}
        input[type=file]{padding:9px 12px}
        textarea{resize:vertical}
        input:focus-visible,select:focus-visible,textarea:focus-visible,button:focus-visible,a:focus-visible{outline:3px solid #7cb7f5;outline-offset:1px}
        [aria-invalid=true]{border-color:#aa0808!important;border-width:2px!important}
        .fehler{color:#aa0808;font-size:14px;margin-top:4px}
        .pflicht{color:#aa0808}
        .klein{color:#556b82;font-size:14px}
        #meldung:focus{outline:none}
        .hint,.alert,.ok{border-radius:8px;padding:12px 14px;margin:12px 0}
        .hint{background:#eef4fb}
        .alert{background:#fdecec;border:1px solid #e9a3a3}
        .ok{background:#ebf6ee;border:1px solid #9cd0a9}
        .fuss{display:flex;flex-wrap:wrap;align-items:center;gap:16px;margin-top:24px}
        button,.knopf{display:inline-block;min-height:48px;padding:12px 26px;border:0;border-radius:8px;background:var(--haupt);color:var(--schrift);font:inherit;font-weight:600;text-decoration:none;cursor:pointer}
        button:disabled{opacity:.6;cursor:default}
        .fertig{text-align:center;padding:16px 0}
        .haken{width:56px;height:56px;margin:0 auto 16px;border-radius:50%;background:#256f3a;position:relative}
        .haken:after{content:"";position:absolute;left:21px;top:13px;width:10px;height:20px;border:solid #fff;border-width:0 4px 4px 0;transform:rotate(45deg)}
        .schritte{list-style:none;display:flex;margin:24px 0;padding:0}
        .schritte li{flex:1;text-align:center;font-size:14px;color:#556b82;position:relative}
        .schritte span{display:block;width:22px;height:22px;margin:0 auto 6px;border-radius:50%;background:#fff;border:3px solid #b9c4ce;position:relative;z-index:1}
        .schritte li+li:before{content:"";position:absolute;top:10px;right:50%;width:100%;height:3px;background:#b9c4ce}
        .schritte .an{color:#1d2d3e;font-weight:600}
        .schritte .an span{background:var(--haupt);border-color:var(--haupt)}
        .schritte li.an+li.an:before{background:var(--haupt)}
        .nachricht{border:1px solid #d9dde1;border-radius:10px;padding:10px 14px;margin:10px 48px 10px 0}
        .nachricht p{margin:4px 0 0}
        .eigene{margin:10px 0 10px 48px;background:#f1f6fb}
        .kontakt{margin-top:24px}
        @media(max-width:560px){.frei{padding:12px 8px 32px}.frei main{padding:20px 16px}.halb{grid-column:1/-1}button{width:100%}h1{font-size:22px}}
        """;
}

/// <param name="Values">Eingaben, die nach einem Fehler stehen bleiben.</param>
/// <param name="Ticket">Signierte Kennung (Vorgang und Zeitpunkt des Aufrufs).</param>
internal sealed record InquiryFormView(InquiryForm Form, string Ticket, IReadOnlyDictionary<string, string> Values, IReadOnlyDictionary<string, string> Errors, string? Message,
    bool Preview);

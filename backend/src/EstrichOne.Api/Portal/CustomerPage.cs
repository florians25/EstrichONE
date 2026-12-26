using System.Globalization;
using System.Text;
using System.Text.Json;
using EstrichOne.Api.Modules.Calls;

namespace EstrichOne.Api.Portal;

internal sealed record CustomerLoginView(string? Email, string? Error, string? Info);

/// <param name="Sent">Die Bitte ist angenommen; ob es den Zugang gibt, steht nirgends.</param>
internal sealed record CustomerForgotView(string? Email, string? Error, bool Sent);

/// <param name="Link">Kennung aus der E-Mail; null ändert das Passwort des angemeldeten Kunden.</param>
/// <param name="First">Erstes Passwort nach der Einladung.</param>
internal sealed record CustomerPasswordView(string? Link, string Email, bool First, string? Error);

internal sealed record CustomerNoticeView(string Title, string Text, bool ToLogin);

internal sealed record CustomerSiteCard(Guid Id, string? Number, string Title, string? Address, string Status, bool Done, string? Next, int Unread,
    int? Step = null, Guid? Cover = null);

internal sealed record CustomerItemView(string Title, string? Detail, DateTimeOffset At, string State, string? Url, string? Hint);

/// <param name="Site">Bezeichnung der Baustelle, nur in der Übersicht.</param>
internal sealed record CustomerNewsView(Guid SiteId, string? Site, string Title, string? Detail, DateTimeOffset At);

internal sealed record CustomerOverviewView(string Name, IReadOnlyList<CustomerItemView> Open, IReadOnlyList<CustomerSiteCard> Sites, IReadOnlyList<CustomerItemView> Inquiries,
    IReadOnlyList<CustomerNewsView> News);

internal sealed record CustomerFileView(Guid Id, string Name, bool Photo, bool Preview, DateTimeOffset At);

internal sealed record CustomerMessageView(bool Own, string Author, string Text, DateTimeOffset At, IReadOnlyList<CustomerFileView> Files);

internal sealed record CustomerAppointmentView(string When, string Title, string? Note, bool Past, DateOnly Date = default);

/// <param name="Step">Position in <see cref="CustomerPage.Steps"/>; null bei pausierten und beendeten Baustellen.</param>
internal sealed record CustomerSiteView(CustomerSiteCard Card, int? Step, string? Info, IReadOnlyList<CustomerAppointmentView> Appointments,
    IReadOnlyList<CustomerFileView> Documents, IReadOnlyList<CustomerFileView> Photos, IReadOnlyList<CustomerItemView> Open, bool AllowMessages,
    IReadOnlyList<CustomerMessageView> Messages, string? Error, string? Draft, bool Sent, IReadOnlyList<CustomerNewsView> News);

internal sealed record CustomerAccountView(string Name, string Email, string? Error, bool Changed, bool MailUpdates, bool Saved = false);

/// <summary>Seite des Kundenportals mit Anmeldung als Daten; der Container „portal“ stellt sie dar (wie <see cref="InquiryPage"/>).</summary>
internal sealed record CustomerPage(PortalFrame Frame, CustomerLoginView? Login = null, CustomerForgotView? Forgot = null, CustomerPasswordView? Password = null,
    CustomerNoticeView? Notice = null, CustomerOverviewView? Overview = null, CustomerSiteView? Site = null, CustomerAccountView? Account = null)
{
    public const string MediaType = "application/vnd.estrichone.kundenkonto+json";
    public static readonly string[] Steps = ["Beauftragt", "Termin geplant", "In Ausführung", "Trocknung", "Fertig"];
    private const int MinPassword = 12;
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static JsonSerializerOptions Json => InquiryPage.Json;

    private static string E(string? text) => InquiryPages.E(text);

    private static string Day(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Berlin).ToString("dd.MM.yyyy", German);

    public string Render(string nonce)
    {
        var b = new StringBuilder();
        var title = this switch
        {
            { Login: { } v } => Small(b, "Im Kundenportal anmelden", () => LoginForm(b, v)),
            { Forgot: { } v } => Small(b, "Passwort vergessen", () => ForgotForm(b, v)),
            { Password: { } v } => Small(b, v.First ? "Zugang einrichten" : "Neues Passwort", () => PasswordForm(b, v)),
            { Overview: { } v } => OverviewPage(b, v),
            { Site: { } v } => SitePage(b, v),
            { Account: { } v } => AccountPage(b, v),
            _ => NoticePage(b),
        };
        var signedIn = Overview is not null || Site is not null || Account is not null;
        var door = Login is not null || Forgot is not null || Password is not null;
        var body = door ? Door(b.ToString()) : b.ToString();
        return InquiryPages.Page(title, body, Frame, nonce, null, signedIn || door, signedIn ? Nav() : null, personalLink: false);
    }

    /// <summary>Anmeldung mit kurzer Vorstellung des Portals daneben; auf dem Handy steht das Formular zuerst.</summary>
    private string Door(string form)
    {
        static string Point(string icon, string title, string text) => $"<li>{InquiryPages.Icon(icon)}<div><strong>{title}</strong><br>{text}</div></li>";
        return $"<div class=\"tor\"><div class=\"torform\">{(Frame.HasLogo ? InquiryPages.Logo(Frame) : string.Empty)}{form}</div><div class=\"torbild\"><h2>Ihre Baustelle auf einen Blick</h2><ul>"
            + Point("termin", "Termine", "Wann wir kommen und was als Nächstes ansteht") + Point("datei", "Unterlagen und Fotos", "Jederzeit ansehen und herunterladen")
            + Point("chat", "Nachrichten", "Fragen direkt an uns senden, auch mit Fotos") + "</ul></div></div>";
    }

    private string Nav()
    {
        string Item(string url, string text, bool here) => $"<a href=\"{url}\"{(here ? " aria-current=\"page\"" : string.Empty)}>{text}</a>";
        return $"<nav aria-label=\"Kundenportal\">{Item("/kunde", "Übersicht", Overview is not null)}{Item("/kunde/konto", "Konto", Account is not null)}"
            + "<form method=\"post\" action=\"/kunde/abmelden\"><button type=\"submit\">Abmelden</button></form></nav>";
    }

    private static string Small(StringBuilder b, string title, Action body)
    {
        b.Append("<h1>").Append(title).Append("</h1>");
        body();
        return title;
    }

    private static void Alert(StringBuilder b, string? error)
    {
        if (error is not null)
        {
            b.Append("<div class=\"alert\" role=\"alert\" tabindex=\"-1\" id=\"meldung\">").Append(E(error)).Append("</div>");
        }
    }

    private static void Ok(StringBuilder b, string text) =>
        b.Append("<div class=\"ok\" role=\"status\" tabindex=\"-1\" id=\"meldung\">").Append(E(text)).Append("</div>");

    private static void Input(StringBuilder b, string id, string label, string type, string complete, string? value = null, string? hint = null)
    {
        b.Append("<div class=\"feld\"><label for=\"f-").Append(id).Append("\">").Append(label).Append("</label><input id=\"f-").Append(id).Append("\" name=\"").Append(id)
            .Append("\" type=\"").Append(type).Append("\" autocomplete=\"").Append(complete).Append("\" maxlength=\"").Append(type == "email" ? 254 : 128)
            .Append("\" required value=\"").Append(E(value)).Append('"').Append(hint is null ? string.Empty : $" aria-describedby=\"f-{id}-h\"").Append('>');
        if (hint is not null)
        {
            b.Append("<div class=\"klein hinweis\" id=\"f-").Append(id).Append("-h\">").Append(hint).Append("</div>");
        }

        b.Append("</div>");
    }

    private void LoginForm(StringBuilder b, CustomerLoginView v)
    {
        b.Append("<p>Hier sehen Sie den Stand Ihrer Baustellen, Termine und Unterlagen und können uns schreiben. Für einen persönlichen Link aus unserer E-Mail brauchen Sie keine Anmeldung.</p>");
        InquiryPages.MaintenanceHint(b, Frame);
        if (v.Info is { } info)
        {
            Ok(b, info);
        }

        Alert(b, v.Error);
        b.Append("<form method=\"post\" action=\"/kunde/anmelden\" novalidate><div class=\"felder\">");
        Input(b, "email", "E-Mail-Adresse", "email", "username", v.Email);
        Input(b, "passwort", "Passwort", "password", "current-password");
        b.Append("<div class=\"feld\"><label class=\"wahl\"><input id=\"f-merken\" type=\"checkbox\" name=\"merken\" value=\"ja\"><span>Auf diesem Gerät 30 Tage angemeldet bleiben</span></label></div>")
            .Append("</div><div class=\"fuss\"><button type=\"submit\">Anmelden</button><a href=\"/kunde/vergessen\">Passwort vergessen</a></div></form>");
        InquiryPages.ContactLine(b, Frame, "Noch keinen Zugang? Sie erreichen uns");
    }

    private static void ForgotForm(StringBuilder b, CustomerForgotView v)
    {
        if (v.Sent)
        {
            Ok(b, "Gibt es zu dieser Adresse einen Zugang, erhalten Sie in wenigen Minuten eine E-Mail mit einem Link für ein neues Passwort. Der Link gilt eine Stunde.");
            b.Append("<p><a href=\"/kunde/anmelden\">Zur Anmeldung</a></p>");
            return;
        }

        b.Append("<p>Geben Sie die E-Mail-Adresse Ihres Zugangs an. Wir senden Ihnen einen Link, mit dem Sie ein neues Passwort wählen.</p>");
        Alert(b, v.Error);
        b.Append("<form method=\"post\" action=\"/kunde/vergessen\" novalidate><div class=\"felder\">");
        Input(b, "email", "E-Mail-Adresse", "email", "username", v.Email);
        b.Append("</div><div class=\"fuss\"><button type=\"submit\">Link anfordern</button><a href=\"/kunde/anmelden\">Zur Anmeldung</a></div></form>");
    }

    private static void PasswordForm(StringBuilder b, CustomerPasswordView v)
    {
        b.Append("<p>").Append(v.First ? "Willkommen im Kundenportal. Bitte wählen Sie ein Passwort für Ihren Zugang " : "Bitte wählen Sie ein neues Passwort für Ihren Zugang ")
            .Append("<strong>").Append(E(v.Email)).Append("</strong>.</p>");
        Alert(b, v.Error);
        b.Append("<form method=\"post\" action=\"/kunde/passwort\" novalidate><input type=\"hidden\" name=\"link\" value=\"").Append(E(v.Link)).Append("\">")
            // Damit Passwortverwaltungen den Zugang richtig zuordnen.
            .Append("<div class=\"weg\" aria-hidden=\"true\"><input type=\"email\" name=\"email\" autocomplete=\"username\" tabindex=\"-1\" readonly value=\"").Append(E(v.Email)).Append("\"></div>")
            .Append("<div class=\"felder\">");
        NewPassword(b);
        b.Append("</div><div class=\"fuss\"><button type=\"submit\">Passwort speichern</button></div></form>");
    }

    private static void NewPassword(StringBuilder b)
    {
        Input(b, "neu", "Neues Passwort", "password", "new-password", null, $"Mindestens {MinPassword} Zeichen. Mehrere zufällige Wörter lassen sich gut merken.");
        Input(b, "wiederholung", "Neues Passwort wiederholen", "password", "new-password");
    }

    private string NoticePage(StringBuilder b)
    {
        var title = Notice?.Title ?? "Seite nicht verfügbar";
        b.Append("<h1>").Append(E(title)).Append("</h1>").Append(InquiryPages.Paragraphs(Notice?.Text ?? "Bitte nehmen Sie direkt Kontakt mit uns auf."));
        if (Notice?.ToLogin == true)
        {
            b.Append("<p><a href=\"/kunde\">Zum Kundenportal</a></p>");
        }

        InquiryPages.ContactLine(b, Frame, "Sie erreichen uns");
        return title;
    }

    private void Head(StringBuilder b, string? above, string title, string? below, string? status = null, bool done = false)
    {
        b.Append("<div class=\"kopf\"><div class=\"kopfzeile\"><div>");
        if (status is not null)
        {
            b.Append("<span class=\"stand").Append(done ? " gut" : string.Empty).Append("\">").Append(E(status)).Append("</span>");
        }

        if (above is not null)
        {
            b.Append("<p class=\"klein\">").Append(E(above)).Append("</p>");
        }

        b.Append("<h1>").Append(E(title)).Append("</h1>");
        if (below is not null)
        {
            b.Append("<p>").Append(E(below)).Append("</p>");
        }

        b.Append("</div>").Append(Frame.HasLogo ? InquiryPages.Logo(Frame) : string.Empty).Append("</div>");
        InquiryPages.MaintenanceHint(b, Frame);
    }

    private static void Items(StringBuilder b, string title, IReadOnlyList<CustomerItemView> items, bool open)
    {
        if (items.Count == 0)
        {
            return;
        }

        b.Append("<section class=\"kachel").Append(open ? " offen" : string.Empty).Append("\"><h2>").Append(title).Append("</h2><ul class=\"liste\">");
        foreach (var item in items)
        {
            var name = E(item.Title);
            b.Append("<li><div class=\"zeile\"><div><div>").Append(item.Url is { } url ? $"<a href=\"{E(url)}\">{name}</a>" : $"<strong>{name}</strong>").Append("</div><div class=\"klein\">")
                .Append(E(string.Join(", ", new[] { item.Detail, Day(item.At) }.Where(x => !string.IsNullOrWhiteSpace(x))))).Append("</div>");
            if (item.Hint is { } hint)
            {
                b.Append("<div class=\"klein\">").Append(E(hint)).Append("</div>");
            }

            b.Append("</div><span class=\"klein\">").Append(E(item.State)).Append("</span></div></li>");
        }

        b.Append("</ul></section>");
    }

    private static void News(StringBuilder b, IReadOnlyList<CustomerNewsView> news)
    {
        if (news.Count == 0)
        {
            return;
        }

        b.Append("<section class=\"kachel\" id=\"neuigkeiten\"><h2>").Append(InquiryPages.Icon("neu")).Append("Neuigkeiten</h2><ol class=\"neues\">");
        // Was zusammen gespeichert wurde, steht unter einem Zeitpunkt.
        var groups = news.GroupBy(n => (n.SiteId, When: InquiryPages.When(n.At))).ToList();
        foreach (var (i, group) in groups.Index())
        {
            if (i == 3)
            {
                b.Append("</ol><details class=\"mehr\"><summary>Frühere Neuigkeiten</summary><ol class=\"neues\">");
            }

            var first = group.First();
            b.Append("<li><div class=\"klein\">").Append(E(first.Site is null ? group.Key.When : $"{group.Key.When}, {first.Site}")).Append("</div>");
            foreach (var n in group)
            {
                var title = E(n.Title);
                b.Append("<div class=\"neu\">").Append(n.Site is null ? $"<strong>{title}</strong>" : $"<a href=\"/kunde/baustelle/{n.SiteId}\">{title}</a>");
                if (n.Detail is { } detail)
                {
                    b.Append("<div class=\"klein\">").Append(E(detail).ReplaceLineEndings("<br>").Replace(" Uhr", "&nbsp;Uhr", StringComparison.Ordinal)).Append("</div>");
                }

                b.Append("</div>");
            }

            b.Append("</li>");
        }

        b.Append(groups.Count > 3 ? "</ol></details></section>" : "</ol></section>");
    }

    private string OverviewPage(StringBuilder b, CustomerOverviewView v)
    {
        Head(b, "Übersicht", $"Guten Tag, {v.Name}", "Hier finden Sie alles zu Ihren Aufträgen bei uns.");
        b.Append("</div><div class=\"raster\"><div>");
        Items(b, "Wartet auf Ihre Antwort", v.Open, true);
        if (v.Sites.Count > 0)
        {
            b.Append("<div class=\"baustellen\">");
            foreach (var s in v.Sites)
            {
                b.Append("<a class=\"baustelle\" href=\"/kunde/baustelle/").Append(s.Id).Append("\">");
                b.Append(s.Cover is { } cover ? $"<img class=\"titelbild\" loading=\"lazy\" src=\"/kunde/datei/{s.Id}/{cover}?variante=display\" alt=\"\">"
                    : $"<div class=\"titelbild\">{InquiryPages.Icon("haus")}</div>").Append("<div class=\"inhalt\"><span class=\"stand").Append(s.Done ? " gut" : string.Empty).Append("\">").Append(E(s.Status))
                    .Append("</span><h3>").Append(E(s.Title)).Append("</h3>");
                foreach (var line in new[] { s.Address, s.Number is null ? null : $"Auftrag {s.Number}" })
                {
                    if (line is not null)
                    {
                        b.Append("<p class=\"klein\">").Append(E(line)).Append("</p>");
                    }
                }

                if (s.Step is { } step)
                {
                    b.Append("<div class=\"balken\" role=\"img\" aria-label=\"Schritt ").Append(step + 1).Append(" von ").Append(Steps.Length).Append("\">")
                        .Insert(b.Length, string.Concat(Steps.Select((_, i) => i <= step ? "<i class=\"an\"></i>" : "<i></i>"))).Append("</div>");
                }

                b.Append("<div class=\"unten\">").Append(s.Next is null ? "Kein Termin eingetragen" : $"Nächster Termin: {E(s.Next)}");
                if (s.Unread > 0)
                {
                    b.Append("<br><strong class=\"ungelesen\">").Append(s.Unread == 1 ? "1 neue Nachricht" : $"{s.Unread} neue Nachrichten").Append("</strong>");
                }

                b.Append("</div></div></a>");
            }

            b.Append("</div>");
        }
        else
        {
            b.Append("<section class=\"kachel\"><h2>Ihre Baustellen</h2><p class=\"klein\">Zurzeit ist keine Baustelle für Sie freigegeben. Sobald es etwas zu sehen gibt, finden Sie es hier.</p></section>");
        }

        News(b, v.News);
        Items(b, "Ihre Anfragen", v.Inquiries, false);
        b.Append("</div><aside class=\"seite\">");
        InquiryPages.ContactCard(b, Frame);
        b.Append("</aside></div>");
        return "Übersicht";
    }

    private static string FileUrl(CustomerSiteView v, CustomerFileView f, string? variant = null) =>
        $"/kunde/datei/{v.Card.Id}/{f.Id}{(variant is null ? string.Empty : $"?variante={variant}")}";

    private static string FileItem(CustomerSiteView v, CustomerFileView f) =>
        $"<li class=\"datei\"><span class=\"art\" aria-hidden=\"true\">{(f.Photo ? "Foto" : f.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "PDF" : "Datei")}</span><div><a href=\"{FileUrl(v, f)}\" target=\"_blank\" rel=\"noopener\">{E(f.Name)}</a><div class=\"klein\">{Day(f.At)}</div></div>{InquiryPages.Icon("laden")}</li>";

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    /// <summary>Kalenderblatt; ohne Datum (Portal und Server verschieden alt) leer.</summary>
    private static string Sheet(DateOnly date) => date == default ? string.Empty
        : $"<span class=\"blatt\" aria-hidden=\"true\"><small>{date.ToString("MMM", German).TrimEnd('.')}</small>{date.Day}</span>";

    /// <summary>Das Wichtigste zuerst: nächster Termin, Unterlagen, Fotos, Nachrichten; jede Fläche springt zum Abschnitt.</summary>
    private static void Facts(StringBuilder b, CustomerSiteView v)
    {
        void Tile(string? target, string icon, string label, string value, string? detail) =>
            b.Append(target is null ? "<div>" : $"<a href=\"#{target}\">").Append(icon).Append("<span><span class=\"klein\">").Append(label).Append("</span><strong>").Append(E(value)).Append("</strong>")
                .Append(detail is null ? string.Empty : $"<span class=\"klein\">{E(detail)}</span>").Append("</span>").Append(target is null ? "</div>" : "</a>");

        var next = v.Appointments.FirstOrDefault(a => !a.Past);
        b.Append("<nav class=\"fakten\" aria-label=\"Auf dieser Seite\">");
        Tile("termine", next is null ? InquiryPages.Icon("termin") : Sheet(next.Date), "Nächster Termin", next?.Title ?? "Noch offen", next?.When);
        Tile("unterlagen", InquiryPages.Icon("datei"), "Unterlagen", Count(v.Documents.Count, "Dokument", "Dokumente"), v.Documents.Count > 0 ? $"zuletzt {Day(v.Documents.Max(d => d.At))}" : null);
        Tile(v.Photos.Count > 0 ? "fotos" : null, InquiryPages.Icon("foto"), "Fotos", Count(v.Photos.Count, "Foto", "Fotos"), v.Photos.Count > 0 ? $"zuletzt {Day(v.Photos.Max(d => d.At))}" : null);
        if (v.AllowMessages || v.Messages.Count > 0)
        {
            Tile("nachrichten", InquiryPages.Icon("chat"), "Nachrichten", v.Messages.Count == 0 ? "Schreiben Sie uns" : Count(v.Messages.Count, "Nachricht", "Nachrichten"),
                v.Messages.Count > 0 ? $"zuletzt {Day(v.Messages[^1].At)}" : null);
        }

        b.Append("</nav>");
    }

    private string SitePage(StringBuilder b, CustomerSiteView v)
    {
        Head(b, v.Card.Number is null ? null : $"Auftrag {v.Card.Number}", v.Card.Title, v.Card.Address, v.Card.Status, v.Card.Done);
        if (v.Step is { } step)
        {
            InquiryPages.StepBar(b, Steps, step);
        }

        b.Append("</div>");
        Facts(b, v);
        b.Append("<div class=\"raster\"><div>");
        Items(b, "Wartet auf Ihre Antwort", v.Open, true);
        News(b, v.News);
        if (v.Info is { } info)
        {
            b.Append("<section class=\"kachel offen\"><h2>Hinweise für Sie</h2>").Append(InquiryPages.Paragraphs(info)).Append("</section>");
        }

        b.Append("<div class=\"paar\"><section class=\"kachel\" id=\"termine\"><h2>").Append(InquiryPages.Icon("termin")).Append("Termine</h2>");
        if (v.Appointments.Count == 0)
        {
            b.Append("<p class=\"klein\">Noch kein Termin eingetragen.</p>");
        }
        else
        {
            b.Append("<ul class=\"liste termine\">");
            foreach (var a in v.Appointments)
            {
                b.Append("<li").Append(a.Past ? " class=\"vorbei\"" : string.Empty).Append('>').Append(Sheet(a.Date)).Append("<div><strong>").Append(E(a.Title)).Append("</strong><div class=\"klein\">")
                    .Append(E(a.When)).Append(a.Past ? " (vorbei)" : string.Empty).Append("</div>");
                if (a.Note is { } note)
                {
                    b.Append("<div class=\"klein\">").Append(E(note)).Append("</div>");
                }

                b.Append("</div></li>");
            }

            b.Append("</ul>");
            if (v.Appointments.Any(a => !a.Past))
            {
                b.Append("<p class=\"klein\"><a href=\"/kunde/baustelle/").Append(v.Card.Id).Append("/termine.ics\">In den Kalender übernehmen</a></p>");
            }
        }

        b.Append("</section><section class=\"kachel\" id=\"unterlagen\"><h2>").Append(InquiryPages.Icon("datei")).Append("Unterlagen</h2>");
        b.Append(v.Documents.Count == 0 ? "<p class=\"klein\">Noch keine Unterlagen.</p>"
            : $"<ul class=\"liste\">{string.Concat(v.Documents.Select(f => FileItem(v, f)))}</ul>").Append("</section></div>");

        if (v.Photos.Count > 0)
        {
            b.Append("<section class=\"kachel\" id=\"fotos\"><h2>").Append(InquiryPages.Icon("foto")).Append("Fotos</h2><div class=\"bilder\" data-galerie>");
            foreach (var f in v.Photos)
            {
                b.Append("<a href=\"").Append(FileUrl(v, f, f.Preview ? "display" : null)).Append("\" target=\"_blank\" rel=\"noopener\"><img loading=\"lazy\" src=\"")
                    .Append(FileUrl(v, f, f.Preview ? "thumb" : null)).Append("\" alt=\"Foto vom ").Append(Day(f.At)).Append("\"></a>");
            }

            b.Append("</div></section>");
        }

        b.Append("</div><aside class=\"seite gespraech\">");
        if (v.AllowMessages || v.Messages.Count > 0)
        {
            Messages(b, v);
        }

        InquiryPages.ContactCard(b, Frame);
        b.Append("</aside></div>");
        return v.Card.Title;
    }

    private void Messages(StringBuilder b, CustomerSiteView v)
    {
        b.Append("<section class=\"kachel\" id=\"nachrichten\"><h2>").Append(InquiryPages.Icon("chat")).Append("Nachrichten</h2>");
        if (v.Messages.Count == 0)
        {
            b.Append("<p class=\"klein\">Noch keine Nachrichten. Fragen oder Hinweise können Sie uns hier direkt schreiben.</p>");
        }

        var earlier = v.Messages.Count > 4 ? v.Messages.Count - 3 : 0;
        if (earlier > 0)
        {
            b.Append("<details class=\"mehr\"><summary>").Append(earlier).Append(" ältere Nachrichten</summary>");
        }

        foreach (var (i, m) in v.Messages.Index())
        {
            if (earlier > 0 && i == earlier)
            {
                b.Append("</details>");
            }

            b.Append("<div class=\"nachricht").Append(m.Own ? " eigene" : string.Empty).Append("\"><div class=\"klein\">").Append(E(m.Own ? m.Author : $"{m.Author}, {Frame.Company}")).Append(", ")
                .Append(InquiryPages.When(m.At)).Append("</div>").Append(InquiryPages.Paragraphs(m.Text));
            if (m.Files.Count > 0)
            {
                b.Append("<ul class=\"liste\">").AppendJoin(string.Empty, m.Files.Select(f => FileItem(v, f))).Append("</ul>");
            }

            b.Append("</div>");
        }

        if (v.Sent)
        {
            Ok(b, "Ihre Nachricht ist angekommen.");
        }

        Alert(b, v.Error);
        if (v.AllowMessages)
        {
            InquiryPages.MessageForm(b, $"/kunde/baustelle/{v.Card.Id}", v.Draft, "Fotos oder PDF (freiwillig)");
        }

        b.Append("</section>");
    }

    private string AccountPage(StringBuilder b, CustomerAccountView v)
    {
        Head(b, null, "Konto", null);
        b.Append("</div><div class=\"raster\"><div><section class=\"kachel\"><h2>Benachrichtigungen</h2>");
        if (v.Saved)
        {
            Ok(b, "Ihre Einstellung ist gespeichert.");
        }

        b.Append("<form class=\"schlicht\" method=\"post\" action=\"/kunde/konto/benachrichtigungen\" novalidate><div class=\"felder\"><div class=\"feld\"><label class=\"wahl\"><input type=\"checkbox\" name=\"neuigkeiten\" value=\"ja\"")
            .Append(v.MailUpdates ? " checked" : string.Empty).Append("><span>Informieren Sie mich per E-Mail, wenn es Neues zu meiner Baustelle gibt</span></label>")
            .Append("<div class=\"klein hinweis\">Neue Termine, Unterlagen, Fotos, Nachrichten und Änderungen am Stand.</div></div></div><div class=\"fuss\"><button type=\"submit\">Speichern</button></div></form></section>")
            .Append("<section class=\"kachel\"><h2>Passwort ändern</h2>");
        if (v.Changed)
        {
            Ok(b, "Ihr Passwort ist geändert. Andere Geräte sind abgemeldet.");
        }

        Alert(b, v.Error);
        b.Append("<form class=\"schlicht\" method=\"post\" action=\"/kunde/konto\" novalidate><div class=\"weg\" aria-hidden=\"true\"><input type=\"email\" name=\"email\" autocomplete=\"username\" tabindex=\"-1\" readonly value=\"")
            .Append(E(v.Email)).Append("\"></div><div class=\"felder\">");
        Input(b, "alt", "Bisheriges Passwort", "password", "current-password");
        NewPassword(b);
        b.Append("</div><div class=\"fuss\"><button type=\"submit\">Passwort ändern</button></div></form></section></div><aside class=\"seite\"><section class=\"kachel\"><h2>Ihr Zugang</h2><dl><div><dt>Name</dt><dd>")
            .Append(E(v.Name)).Append("</dd></div><div><dt>E-Mail-Adresse</dt><dd>").Append(E(v.Email))
            .Append("</dd></div></dl><p class=\"klein\">Stimmt etwas nicht? Bitte melden Sie sich bei uns.</p></section>");
        InquiryPages.ContactCard(b, Frame);
        b.Append("</aside></div>");
        return "Konto";
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using EstrichOne.Api.Portal;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>Texte und Felder eines Webformulars, soweit Kunden sie sehen.</summary>
internal sealed record InquiryFormText(string Key, string Title, string? Intro, string SubmitText, string? ThanksText, string ConsentText, string? PrivacyUrl,
    bool ShowLogo, bool Steps, IReadOnlyList<InquiryFormField> Fields)
{
    public static InquiryFormText Of(InquiryForm f) =>
        new(f.Key, f.Title, f.Intro, f.SubmitText, f.ThanksText, f.ConsentText, f.PrivacyUrl, f.ShowLogo, f.Steps, f.Fields);
}

/// <param name="Values">Eingaben, die nach einem Fehler stehen bleiben.</param>
/// <param name="Ticket">Signierte Kennung (Vorgang und Zeitpunkt des Aufrufs).</param>
internal sealed record InquiryFormView(InquiryFormText Form, string Ticket, IReadOnlyDictionary<string, string> Values, IReadOnlyDictionary<string, string> Errors,
    string? Message, bool Preview);

/// <param name="Number">Anfragenummer; null bei automatischen Einträgen, die nicht gespeichert wurden.</param>
internal sealed record InquiryThanksView(InquiryFormText Form, string? Number, bool MailQueued, string? StatusUrl);

internal sealed record InquiryNoticeView(string Title, string Text);

/// <param name="Own">Vom Kunden geschrieben.</param>
internal sealed record InquiryMessageView(bool Own, string Text, DateTimeOffset At);

/// <summary>Eckdaten der Anfrage. Notizen und Zusatzangaben bleiben draußen: Das Büro kann sie ergänzt haben.</summary>
internal sealed record InquiryStatusView(string Number, DateTimeOffset ReceivedAt, InquiryStatus Status, string? Subject, string? SiteStreet, string? SitePostalCode,
    string? SiteCity, decimal? AreaSquareMeters, string? ScreedType, DateOnly? DesiredStart, IReadOnlyList<InquiryMessageView> Messages, IReadOnlyList<string> Files,
    string? Error, string? Draft, bool Sent);

/// <summary>
/// Inhalt einer Kundenseite als Daten. Der Container „portal“ holt ihn über die API (<see cref="MediaType"/>) und stellt die Seite selbst dar, so wie die
/// Apps ihre Ansichten; ohne ihn liefert die API dieselbe Seite fertig aus. Genau eine der vier Ansichten ist gesetzt.
/// </summary>
/// <param name="Framing">Websites, die einbetten dürfen; null = gar nicht einbettbar.</param>
internal sealed record InquiryPage(PortalFrame Frame, IReadOnlyList<string>? Framing, InquiryFormView? Form = null, InquiryThanksView? Thanks = null,
    InquiryNoticeView? Notice = null, InquiryStatusView? Inquiry = null)
{
    public const string MediaType = "application/vnd.estrichone.kundenseite+json";

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string Render(string nonce) =>
        Form is not null ? InquiryPages.Form(Form, Frame, nonce)
        : Thanks is not null ? InquiryPages.Thanks(Thanks, Frame, nonce)
        : Inquiry is not null ? InquiryPages.Status(Inquiry, Frame, nonce)
        : InquiryPages.Notice(Notice?.Title ?? "Seite nicht verfügbar", Notice?.Text ?? "Bitte nehmen Sie direkt Kontakt mit uns auf.", Frame, nonce);
}

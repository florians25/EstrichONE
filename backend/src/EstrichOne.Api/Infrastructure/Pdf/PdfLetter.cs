using MigraDoc.DocumentObjectModel;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Geschäftsbrief nach DIN 5008, Form B (Schreiben an Kunden, Zugangsbriefe): gleiche Gestaltung wie die Bestellung
/// (<see cref="PdfFormLetter"/>) mit Logo links oben, Anschriftfeld, Informationsblock und Fußzeile, nur ohne Belegtitel.
/// </summary>
public static class PdfLetter
{
    public static (Document Document, Section Section) Create(string title, PdfCompany company, IReadOnlyList<string> recipient,
        IReadOnlyList<(string Label, string? Value)> info, string subject, string? project = null, string? barcode = null) =>
        PdfFormLetter.Create(title, null, company, recipient, null, info, subject, project, barcode);

    public static string Today(TimeProvider clock)
    {
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        return TimeZoneInfo.ConvertTime(clock.GetUtcNow(), berlin).ToString("dd.MM.yyyy", PdfReport.German);
    }
}

using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Position der Materialliste. Leere Angaben bleiben zum Ausfüllen frei.</summary>
/// <param name="Description">Bezeichnung des Materials.</param>
/// <param name="Detail">Zweite, kleinere Zeile unter der Bezeichnung (Bemerkung, Termin, Stand).</param>
/// <param name="Ordered">Kreuz in der Spalte „Bestellt“.</param>
/// <param name="Delivered">Kreuz in der Spalte „Geliefert“.</param>
internal sealed record MaterialListItem(string Description, string? Detail, string? ArticleNumber, string? Quantity, string? Unit, string? Supplier,
    bool Ordered, bool Delivered);

/// <summary>Inhalt der Materialliste. Felder ohne Wert bleiben leer zum handschriftlichen Ausfüllen.</summary>
/// <param name="Company">Firmendaten (Logo oben rechts, sonst der Firmenname; Betrieb).</param>
/// <param name="Project">Bauvorhaben (Nummer und Bezeichnung, Anschrift in der zweiten Zeile).</param>
/// <param name="Section">Gewerk oder Abschnitt.</param>
/// <param name="Notes">Hinweise (Zufahrt, Kran, Lagerplatz), mehrzeilig.</param>
/// <param name="Conditions">Baustellenbedingungen für die Anlieferung (Sattelzug, Zugang, Mischplatz, Restsand), eine Zeile je Angabe.</param>
/// <param name="ProjectNumber">Bauvorhaben-Nr. für den Strichcode im Belegkopf (ohne Nummer kein Strichcode).</param>
internal sealed record MaterialListSheet(
    PdfCompany Company, string? Project, string? ListNumber, string? Section, string? Date, string? CreatedBy, IReadOnlyList<MaterialListItem> Items,
    string? DeliveryDate, string? DeliveryAddress, string? SiteContact, string? Notes, string? Conditions = null, string? ProjectNumber = null);

/// <summary>
/// Materialliste als Formular (A4 hoch, ERP-Formularstil, Liberation Sans): Kopf mit Titel und Firmenlogo, Kopffelder mit Schreiblinien, darunter
/// „Anlieferung und Baustelle“ (Sattelzug, Zugang, Mischplatz, Restsand; nur wenn erfasst), Materialtabelle
/// mit Ankreuzspalten „Bestellt“ und „Geliefert“, aufgefüllt mit leeren Zeilen bis die Seite voll ist, darunter Liefertermin, Lieferadresse,
/// Ansprechpartner, Hinweise und zwei Unterschriftslinien. Bei vielen Positionen folgen Seiten mit wiederholtem Tabellenkopf; Hinweise und
/// Unterschriften stehen nur auf der letzten Seite. Fußlinie mit „Blatt x von y“.
/// </summary>
internal static class MaterialListForm
{
    public const string Title = "MATERIALLISTE";
    public const string Subtitle = "Materialbedarf und Bestellung je Bauvorhaben";

    /// <summary>Zeichen für „bestellt“ bzw. „geliefert“ (angekreuzt wie auf Papier).</summary>
    public const string Mark = MaterialForm.Mark;

    /// <summary>Spalten der Materialtabelle (Breite in cm, Ausrichtung).</summary>
    private static readonly FormColumn[] Columns =
    [
        new("NR.", 0.8, ParagraphAlignment.Center), new("BEZEICHNUNG", 5.8), new("ART.-NR.", 2.2), new("MENGE", 1.7, ParagraphAlignment.Right),
        new("EINHEIT", 1.4), new("LIEFERANT", 2.5), new("BESTELLT", 1.5, ParagraphAlignment.Center), new("GELIEFERT", 1.5, ParagraphAlignment.Center),
    ];

    public static byte[] Render(MaterialListSheet sheet)
    {
        // So viele leere Zeilen, wie auf die Seiten passen, ohne dass Hinweise und Unterschriften eine weitere Seite brauchen.
        var pages = MaterialForm.Pages(Build(sheet, 0));
        int low = 0, high = 120;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            if (MaterialForm.Pages(Build(sheet, mid)) == pages)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return PdfReport.Render(Build(sheet, low));
    }

    private static Document Build(MaterialListSheet sheet, int blankRows)
    {
        var (document, section) = MaterialForm.Create("Materialliste", Subtitle, sheet.Company, sheet.Project);
        MaterialForm.Head(section, sheet.Company, Title, Subtitle, [new("Datum", sheet.Date, Highlight: true)], sheet.ProjectNumber);
        MaterialForm.Fields(section,
        [
            ("BETRIEB", sheet.Company.Name), (MaterialForm.ProjectLabel, sheet.Project), ("LISTEN-NR.", sheet.ListNumber),
            ("GEWERK / ABSCHNITT", sheet.Section), ("DATUM", sheet.Date), ("ERSTELLT VON", sheet.CreatedBy),
        ]);
        MaterialForm.WideField(section, "ANLIEFERUNG UND BAUSTELLE", sheet.Conditions);
        MaterialForm.Space(section, 10);
        Positions(section, sheet.Items, blankRows);
        MaterialForm.Space(section, 8);
        MaterialForm.Closing(section,
            [("LIEFERTERMIN", sheet.DeliveryDate), ("LIEFERADRESSE / ABLADESTELLE", sheet.DeliveryAddress), ("ANSPRECHPARTNER VOR ORT", sheet.SiteContact)],
            "HINWEISE (Z. B. ZUFAHRT, KRAN, LAGERPLATZ)", sheet.Notes, "Erstellt durch", "Geprüft / bestellt durch");
        return document;
    }

    private static void Positions(Section section, IReadOnlyList<MaterialListItem> items, int blankRows)
    {
        var table = MaterialForm.Table(section, Columns);
        MaterialForm.TitleBar(table, "MATERIAL");
        MaterialForm.ColumnHead(table, Columns);
        var number = 0;
        foreach (var item in items)
        {
            var row = MaterialForm.Row(table, Columns.Length, RowHeightRule.AtLeast);
            number++;
            MaterialForm.Fit(row.Cells[0], number.ToString(PdfReport.German), Columns[0].Width);
            MaterialForm.Description(row.Cells[1], item.Description, item.Detail, Columns[1].Width);
            MaterialForm.Words(row.Cells[2], item.ArticleNumber, Columns[2].Width);

            // Zahlen und Einheiten nie umbrechen: zu lange Werte werden kleiner gesetzt.
            MaterialForm.Fit(row.Cells[3], item.Quantity, Columns[3].Width);
            MaterialForm.Fit(row.Cells[4], item.Unit, Columns[4].Width);
            MaterialForm.Words(row.Cells[5], item.Supplier, Columns[5].Width);
            MaterialForm.Check(row.Cells[6], item.Ordered);
            MaterialForm.Check(row.Cells[7], item.Delivered);
        }

        for (var i = 0; i < blankRows; i++)
        {
            MaterialForm.Row(table, Columns.Length, RowHeightRule.Exactly);
        }

        table.Rows[table.Rows.Count - 1].Borders.Bottom.Color = MaterialForm.Ink;
    }
}

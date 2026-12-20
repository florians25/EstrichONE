using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Position der Kommissionierliste.</summary>
/// <param name="Key">Schlüssel für die Zusammenstellung (gleiches Material, gleiche Einheit).</param>
/// <param name="Detail">Zweite, kleinere Zeile unter der Bezeichnung (Stand, Lagerhinweis, Termin, Bemerkung).</param>
internal sealed record PickingItem(string Key, string Description, string? Detail, string? ArticleNumber, decimal Quantity, string Unit);

/// <summary>Block einer Bauakte: Kopfangaben und Positionen. Angaben ohne Wert bleiben leer.</summary>
/// <param name="Project">Bauakte-Nummer und Bauvorhaben.</param>
/// <param name="Conditions">Baustellenbedingungen für die Anlieferung (Sattelzug, Zugang, Mischplatz, Restsand), eine Zeile je Angabe.</param>
/// <param name="ProjectNumber">Bauvorhaben-Nr. für den Strichcode rechts im Block (ohne Nummer kein Strichcode).</param>
internal sealed record PickingBlock(string Project, string? Address, string? DeliveryDate, string? Contact, string? Notes, IReadOnlyList<PickingItem> Items,
    string? Conditions = null, string? ProjectNumber = null);

/// <summary>Inhalt der Kommissionierliste.</summary>
/// <param name="Selection">Auswahl der Disposition (Stand, Filter), z. B. „Angefordert“.</param>
internal sealed record PickingSheet(PdfCompany Company, string? Date, string? CreatedBy, string? Selection, IReadOnlyList<PickingBlock> Blocks);

/// <summary>
/// Kommissionierliste der Disposition als Formular im Stil der Materialliste (A4 hoch, Liberation Sans, geschlossene Rahmen): Kopffelder,
/// je Bauakte ein gerahmter Block mit Bauvorhaben, Lieferadresse, Liefertermin, Ansprechpartner sowie Anlieferung und Baustelle über der Tabelle (Block und Spaltenkopf werden
/// auf Folgeseiten wiederholt) mit Ankreuzspalte „Gepackt“, am Ende die Zusammenstellung je Material über alle Bauakten mit Ankreuzspalte
/// „Bereit“, Hinweisfeld und die Unterschriften „Kommissioniert durch“ und „Geprüft / verladen durch“.
/// </summary>
internal static class PickingListForm
{
    public const string Title = "KOMMISSIONIERLISTE";
    public const string Subtitle = "Material je Bauvorhaben zusammenstellen und verladen";

    private static readonly FormColumn[] Columns =
    [
        new("NR.", 0.8, ParagraphAlignment.Center), new("BEZEICHNUNG", 9.0), new("ART.-NR.", 2.4), new("MENGE", 1.9, ParagraphAlignment.Right),
        new("EINHEIT", 1.6), new("GEPACKT", 1.7, ParagraphAlignment.Center),
    ];

    private static readonly FormColumn[] SummaryColumns =
    [
        new("NR.", 0.8, ParagraphAlignment.Center), new("BEZEICHNUNG", 7.6), new("ART.-NR.", 2.4), new("GESAMT", 1.9, ParagraphAlignment.Right),
        new("EINHEIT", 1.6), new("BAUAKTEN", 1.4, ParagraphAlignment.Center), new("BEREIT", 1.7, ParagraphAlignment.Center),
    ];

    public static byte[] Render(PickingSheet sheet)
    {
        var (document, section) = MaterialForm.Create("Kommissionierliste", Subtitle, sheet.Company, sheet.Date is null ? null : $"Ladetag {sheet.Date}");
        MaterialForm.Head(section, sheet.Company, Title, Subtitle, [new("Ladetag", sheet.Date, Highlight: true)]);
        var positions = sheet.Blocks.Sum(b => b.Items.Count);
        MaterialForm.Fields(section,
        [
            ("BETRIEB", sheet.Company.Name), ("LADETAG / DATUM", sheet.Date), ("FAHRZEUG / KOLONNE", null),
            ("ERSTELLT VON", sheet.CreatedBy), ("LISTEN-NR.", null),
            ("AUSWAHL", string.Join(", ", new[]
            {
                sheet.Selection, $"{sheet.Blocks.Count} {(sheet.Blocks.Count == 1 ? "Bauakte" : "Bauakten")}",
                $"{positions} {(positions == 1 ? "Position" : "Positionen")}",
            }.Where(v => !string.IsNullOrWhiteSpace(v)))),
        ]);

        for (var i = 0; i < sheet.Blocks.Count; i++)
        {
            MaterialForm.Space(section, 12);
            Block(section, sheet.Blocks[i], $"BAUAKTE {i + 1} VON {sheet.Blocks.Count}", sheet.Company.ShowBarcodes);
        }

        if (sheet.Blocks.Count == 0)
        {
            MaterialForm.Space(section, 12);
            section.AddParagraph("Keine Positionen für diese Auswahl.");
        }
        else
        {
            MaterialForm.Space(section, 14);
            Summary(section, sheet.Blocks);
        }

        MaterialForm.Space(section, 14);
        MaterialForm.Closing(section, null, "HINWEISE (Z. B. LAGERPLATZ, VERLADUNG, FAHRZEUG)", null, "Kommissioniert durch", "Geprüft / verladen durch");
        return PdfReport.Render(document);
    }

    /// <summary>
    /// Block einer Bauakte als eine Tabelle: Kopfzeilen mit den Angaben der Bauakte und den Spaltenüberschriften gelten als Tabellenkopf. Sie
    /// werden auf Folgeseiten wiederholt und nie von den Positionen getrennt.
    /// </summary>
    private static void Block(Section section, PickingBlock block, string title, bool barcode)
    {
        var table = MaterialForm.Table(section, Columns);
        table.LeftPadding = Unit.FromPoint(4);
        MaterialForm.TitleBar(table, title);
        var left = Columns[0].Width + Columns[1].Width - 0.3;
        var right = Columns.Skip(2).Sum(c => c.Width) - 0.3;
        var first = InfoRow(table);
        first.Cells[0].MergeRight = 1;
        MaterialForm.Field(first.Cells[0], "BAUAKTE / BAUVORHABEN", block.Project, left, prominent: true);
        first.Cells[2].MergeRight = Columns.Length - 3;
        // Strichcode mit der Bauvorhaben-Nr. rechtsbündig neben dem Liefertermin (zum Scannen beim Verladen).
        PdfBarcode.AddTo(first.Cells[2], barcode ? block.ProjectNumber : null, right,
            (cell, width) => MaterialForm.Field(cell, "LIEFERTERMIN", block.DeliveryDate, width));
        var second = InfoRow(table);
        second.Cells[0].MergeRight = 1;
        MaterialForm.Field(second.Cells[0], "LIEFERADRESSE", block.Address, left);
        second.Cells[2].MergeRight = Columns.Length - 3;
        MaterialForm.Field(second.Cells[2], "ANSPRECHPARTNER VOR ORT", block.Contact, right);
        if (!string.IsNullOrWhiteSpace(block.Conditions))
        {
            var conditions = InfoRow(table);
            conditions.Cells[0].MergeRight = Columns.Length - 1;
            MaterialForm.Field(conditions.Cells[0], "ANLIEFERUNG UND BAUSTELLE", block.Conditions, MaterialForm.Width - 0.3);
        }

        if (!string.IsNullOrWhiteSpace(block.Notes))
        {
            var notes = InfoRow(table);
            notes.Cells[0].MergeRight = Columns.Length - 1;
            MaterialForm.Field(notes.Cells[0], "HINWEISE", block.Notes, MaterialForm.Width - 0.3);
        }

        MaterialForm.ColumnHead(table, Columns);
        var number = 0;
        foreach (var item in block.Items)
        {
            number++;
            var row = MaterialForm.Row(table, Columns.Length, RowHeightRule.AtLeast);
            MaterialForm.Fit(row.Cells[0], number.ToString(PdfReport.German), Columns[0].Width);
            MaterialForm.Description(row.Cells[1], item.Description, item.Detail, Columns[1].Width);
            MaterialForm.Words(row.Cells[2], item.ArticleNumber, Columns[2].Width);
            MaterialForm.Fit(row.Cells[3], OrderEndpoints.Quantity(item.Quantity), Columns[3].Width);
            MaterialForm.Fit(row.Cells[4], item.Unit, Columns[4].Width);
        }

        table.Rows[table.Rows.Count - 1].Borders.Bottom.Color = MaterialForm.Ink;
    }

    /// <summary>Kopfzeile eines Blocks: rundum gerahmt (auch die rechte Kante verbundener Zellen), auf Folgeseiten wiederholt.</summary>
    private static Row InfoRow(Table table)
    {
        var row = MaterialForm.FieldRow(table);
        row.HeadingFormat = true;
        row.Height = Unit.FromCentimeter(1.0);
        for (var i = 0; i < Columns.Length; i++)
        {
            MaterialForm.Frame(row.Cells[i].Borders);
            row.Cells[i].Format.Alignment = ParagraphAlignment.Left;
        }

        return row;
    }

    /// <summary>Zusammenstellung: gleiches Material mit gleicher Einheit über alle Bauakten addiert, in der Reihenfolge des ersten Auftretens.</summary>
    private static void Summary(Section section, IReadOnlyList<PickingBlock> blocks)
    {
        var groups = blocks.SelectMany((b, i) => b.Items.Select(item => (Block: i, Item: item)))
            .GroupBy(x => (x.Item.Key, Unit: x.Item.Unit.Trim().ToUpperInvariant()))
            .Select(g => (First: g.First().Item, Total: g.Sum(x => x.Item.Quantity), Blocks: g.Select(x => x.Block).Distinct().Count()))
            .ToList();
        var table = MaterialForm.Table(section, SummaryColumns);
        MaterialForm.TitleBar(table, "ZUSAMMENSTELLUNG (GESAMTMENGE JE MATERIAL ÜBER ALLE BAUAKTEN)");
        MaterialForm.ColumnHead(table, SummaryColumns);
        var number = 0;
        foreach (var (item, total, count) in groups)
        {
            number++;
            var row = MaterialForm.Row(table, SummaryColumns.Length, RowHeightRule.AtLeast);
            MaterialForm.Fit(row.Cells[0], number.ToString(PdfReport.German), SummaryColumns[0].Width);
            MaterialForm.Description(row.Cells[1], item.Description, null, SummaryColumns[1].Width);
            MaterialForm.Words(row.Cells[2], item.ArticleNumber, SummaryColumns[2].Width);
            MaterialForm.Fit(row.Cells[3], OrderEndpoints.Quantity(total), SummaryColumns[3].Width);
            MaterialForm.Fit(row.Cells[4], item.Unit, SummaryColumns[4].Width);
            MaterialForm.Fit(row.Cells[5], count.ToString(PdfReport.German), SummaryColumns[5].Width);
        }

        table.Rows[table.Rows.Count - 1].Borders.Bottom.Color = MaterialForm.Ink;
    }
}

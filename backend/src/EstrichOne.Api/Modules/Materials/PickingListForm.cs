using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Position der Kommissionierliste.</summary>
/// <param name="Key">Schlüssel für das Zusammenfassen (gleiches Material, gleiche Einheit).</param>
/// <param name="Note">Kurzer Hinweis unter dem Artikel (Lagerhinweis der Disposition, Bemerkung der Anforderung).</param>
/// <param name="Location">Lagerplatz aus dem Materialstamm; bestimmt die Reihenfolge (Weg durchs Lager).</param>
/// <param name="Group">Warengruppe (Reihenfolge der Kategorien im Materialstamm) für Positionen ohne Lagerplatz.</param>
internal sealed record PickingItem(string Key, string Description, string? Note, string? ArticleNumber, decimal Quantity, string Unit,
    string? Location = null, int Group = 0);

/// <summary>Bauvorhaben auf der Kommissionierliste.</summary>
/// <param name="Number">Bauvorhaben-Nr. (groß, als Strichcode rechts im Block).</param>
/// <param name="Place">Ort der Baustelle (nur zur Unterscheidung, keine Anschrift).</param>
/// <param name="Date">Liefer- bzw. Abholtermin des Bauvorhabens, falls er vom Termin der Liste abweicht oder die Liste keinen hat.</param>
/// <param name="Notes">Hinweise der Anforderungen (kurz, eine Zeile).</param>
/// <param name="Conditions">Baustellenbedingungen für Anlieferung und Beladung (Sattelzug, Zugang, Mischplatz, Restsand), eine Zeile je Angabe.</param>
internal sealed record PickingBlock(string? Number, string Title, string? Place, string? Date, string? Notes, IReadOnlyList<PickingItem> Items,
    string? Conditions = null);

/// <summary>Inhalt der Kommissionierliste.</summary>
/// <param name="Date">Liefer- bzw. Abholtermin der Liste (leer: zum Ausfüllen frei).</param>
/// <param name="Warehouse">Lager mit Anschrift, an dem kommissioniert und abgeholt wird.</param>
/// <param name="Created">Erstellt am und von (klein unter dem Kopf).</param>
internal sealed record PickingSheet(PdfCompany Company, string? Date, string? Warehouse, string? Created, IReadOnlyList<PickingBlock> Blocks);

/// <summary>
/// Kommissionierliste für das schnelle Zusammensuchen im Lager (A4 hoch, Formularschrift): schlanker Kopf (Titel, Firmenname fett rechts, Liefer- bzw.
/// Abholtermin, Lager, Blatt), je Bauvorhaben ein klar abgesetzter Block mit Nummer und Bezeichnung groß und dem Strichcode der Bauvorhaben-Nr. kompakt
/// rechts, darunter wenige, groß gesetzte Spalten: Abhakkästchen, Menge und Einheit fett, Artikel mit Artikelnummer klein darunter, Lagerplatz (nur wenn
/// gepflegt). Gleiche Artikel eines Bauvorhabens stehen in einer Zeile, sortiert nach Lagerplatz, sonst nach Warengruppe und Bezeichnung. Ein Block bleibt
/// auf einer Seite, solange er auf eine Seite passt; längere Blöcke wiederholen Kopf und Spaltenkopf auf der Folgeseite. Bei mehreren Bauvorhaben folgt
/// nach den Blöcken „Kommissioniert von … am …“ und „Geladen von …“, danach die Sammelliste (Gesamtmenge je Artikel mit Aufteilung). Keine Preise, Anschriften oder
/// Ansprechpartner: Die stehen auf Materialliste und Lieferschein.
/// </summary>
internal static class PickingListForm
{
    public const string Title = "KOMMISSIONIERLISTE";
    public const string Subtitle = "Material je Bauvorhaben zusammenstellen und verladen";

    /// <summary>Schriftgrößen in Punkt: Menge, Artikel, Bauvorhaben im Blockkopf.</summary>
    public const double QuantitySize = 12;
    public const double ItemSize = 11;
    public const double ProjectSize = 15;

    /// <summary>Blöcke bis zu so vielen Positionen werden nicht auf zwei Seiten verteilt.</summary>
    private const int KeepTogetherLimit = 22;

    private static readonly Color Line = Color.FromRgb(0xB4, 0xB4, 0xB4);
    private static readonly Color Band = Color.FromRgb(0xE6, 0xE6, 0xE6);
    private static readonly Color Stripe = Color.FromRgb(0xF4, 0xF4, 0xF4);

    private const double CheckWidth = 1.0;
    private const double QuantityWidth = 2.4;
    private const double UnitWidth = 1.9;
    private const double LocationWidth = 2.8;
    private const double BarcodeWidth = 5.2;

    public static byte[] Render(PickingSheet sheet)
    {
        var (document, section) = MaterialForm.Create("Kommissionierliste", Subtitle, sheet.Company,
            string.Join(", ", new[] { sheet.Date is null ? null : $"Termin {sheet.Date}", sheet.Warehouse }.Where(v => v is not null)));
        var blocks = sheet.Blocks.Select(b => b with { Items = Arrange(b.Items) }).Where(b => b.Items.Count > 0).ToList();
        var withLocation = blocks.Any(b => b.Items.Any(i => i.Location is not null));
        Head(section, sheet, blocks);

        if (blocks.Count == 0)
        {
            MaterialForm.Space(section, 14);
            var empty = section.AddParagraph("Keine Positionen für diese Auswahl.");
            empty.Format.Font.Size = ItemSize;
        }

        foreach (var block in blocks)
        {
            MaterialForm.Space(section, 16);
            Block(section, block.Number, block.Title, Subline(block), block.Items.Select(i => (i, (string?)null)).ToList(), withLocation,
                sheet.Company.ShowBarcodes, block.Conditions);
        }

        // Abschluss direkt unter dem letzten Bauvorhaben: Die Sammelliste ist eine Hilfe zum Zusammensuchen und wird nicht gegengezeichnet.
        MaterialForm.Space(section, 22);
        Signatures(section);

        if (blocks.Count > 1)
        {
            MaterialForm.Space(section, 16);
            Block(section, null, "Sammelliste aller Bauvorhaben", "Gesamtmenge je Artikel, darunter die Aufteilung auf die Bauvorhaben",
                Collect(blocks), withLocation, barcode: false);
        }

        return PdfReport.Render(document);
    }

    /// <summary>
    /// Gleiche Artikel (Schlüssel und Einheit) zusammenfassen und in die Reihenfolge des Wegs durchs Lager bringen: erst nach Lagerplatz (Zahlen
    /// darin numerisch), Positionen ohne Lagerplatz danach nach Warengruppe und Bezeichnung.
    /// </summary>
    internal static IReadOnlyList<PickingItem> Arrange(IEnumerable<PickingItem> items) => items
        .GroupBy(i => (i.Key, Unit: i.Unit.Trim().ToUpperInvariant()))
        .Select(g =>
        {
            var first = g.First();
            var notes = g.Select(i => i.Note?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
            return first with
            {
                Quantity = g.Sum(i => i.Quantity),
                Note = notes.Count == 0 ? null : string.Join(", ", notes),
                Location = g.Select(i => i.Location?.Trim()).FirstOrDefault(l => !string.IsNullOrEmpty(l)),
                ArticleNumber = g.Select(i => i.ArticleNumber?.Trim()).FirstOrDefault(a => !string.IsNullOrEmpty(a)),
            };
        })
        .OrderBy(i => i.Location is null ? 1 : 0)
        .ThenBy(i => NaturalKey(i.Location), StringComparer.Ordinal)
        .ThenBy(i => i.Group)
        .ThenBy(i => i.Description, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    /// <summary>Sortierschlüssel mit auf zehn Stellen aufgefüllten Zahlen, damit „R2“ vor „R10“ steht.</summary>
    private static string NaturalKey(string? value) =>
        value is null ? string.Empty : Regex.Replace(value.ToUpperInvariant(), @"\d+", m => m.Value.PadLeft(10, '0'));

    private static string? Subline(PickingBlock block) =>
        string.Join(", ", new[] { block.Place, block.Date is null ? null : $"Termin {block.Date}", block.Notes }.Where(v => !string.IsNullOrWhiteSpace(v)))
            is { Length: > 0 } text ? text : null;

    /// <summary>Sammelliste: Gesamtmenge je Artikel über alle Bauvorhaben, als Hinweis die Aufteilung (Bauvorhaben-Nr. und Menge).</summary>
    private static List<(PickingItem Item, string? Split)> Collect(IReadOnlyList<PickingBlock> blocks)
    {
        var all = blocks.SelectMany(b => b.Items.Select(i => (Block: b, Item: i))).ToList();
        var totals = Arrange(all.Select(x => x.Item with { Note = null }));
        return totals.Select(total =>
        {
            var parts = all.Where(x => x.Item.Key == total.Key && string.Equals(x.Item.Unit.Trim(), total.Unit.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(x => $"{x.Block.Number ?? x.Block.Title}: {OrderEndpoints.Quantity(x.Item.Quantity)}").ToList();
            return (total, (string?)string.Join(", ", parts));
        }).ToList();
    }

    /// <summary>Kopf auf Blatt 1: Titel groß links, Firmenname fett rechts; darunter Termin, Lager und Blatt; klein Umfang und Erstellung.</summary>
    private static void Head(Section section, PickingSheet sheet, List<PickingBlock> blocks)
    {
        double[] widths = [4.6, 4.2, MaterialForm.Width - 4.6 - 4.2 - 3.4, 3.4];
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        var top = table.AddRow();
        top.BottomPadding = Unit.FromPoint(6);
        top.VerticalAlignment = VerticalAlignment.Bottom;
        top.Cells[0].MergeRight = 1;
        var title = top.Cells[0].AddParagraph(Title);
        title.Format.LeftIndent = Unit.FromPoint(-4);
        title.Format.Font.Size = 20;
        title.Format.Font.Bold = true;
        top.Cells[2].MergeRight = 1;
        var company = top.Cells[2].AddParagraph(PdfReport.Breakable(sheet.Company.Name, (widths[2] + widths[3] - 0.3) * 9.5 / 11));
        company.Format.Alignment = ParagraphAlignment.Right;
        company.Format.RightIndent = Unit.FromPoint(-4);
        company.Format.Font.Size = 11;
        company.Format.Font.Bold = true;

        var fields = table.AddRow();
        fields.TopPadding = Unit.FromPoint(4);
        fields.BottomPadding = Unit.FromPoint(5);
        fields.VerticalAlignment = VerticalAlignment.Top;
        foreach (var border in new[] { fields.Borders.Top, fields.Borders.Bottom })
        {
            border.Width = 1;
            border.Color = MaterialForm.Ink;
        }

        Field(fields.Cells[0], "LIEFER- / ABHOLTERMIN", sheet.Date, 13, widths[0]);
        fields.Cells[1].MergeRight = 1;
        Field(fields.Cells[1], "LAGER", sheet.Warehouse, 9.5, widths[1] + widths[2]);
        var page = Field(fields.Cells[3], "BLATT", null, 13, widths[3], ParagraphAlignment.Right);
        page.AddPageField();
        page.AddText(" von ");
        page.AddNumPagesField();

        var positions = blocks.Sum(b => b.Items.Count);
        var info = string.Join(". ", new[]
        {
            $"{blocks.Count} {(blocks.Count == 1 ? "Bauvorhaben" : "Bauvorhaben")}, {positions} {(positions == 1 ? "Position" : "Positionen")}",
            sheet.Created,
        }.Where(v => !string.IsNullOrWhiteSpace(v))) + ".";
        var note = table.AddRow();
        note.TopPadding = Unit.FromPoint(3);
        note.Cells[0].MergeRight = 3;
        var text = note.Cells[0].AddParagraph(info);
        text.Format.LeftIndent = Unit.FromPoint(-4);
        text.Format.Font.Size = 8;
        text.Format.Font.Color = PdfReport.Muted;
        table.Rows[0].KeepWith = table.Rows.Count - 1;
    }

    /// <summary>Kopffeld: Bezeichnung klein und fett, darunter der Wert (ohne Wert frei zum Ausfüllen). Gibt den Absatz des Werts zurück.</summary>
    private static Paragraph Field(Cell cell, string label, string? value, double size, double width,
        ParagraphAlignment align = ParagraphAlignment.Left)
    {
        var caption = cell.AddParagraph(label);
        MaterialForm.Heading(caption, 7);
        caption.Format.Alignment = align;
        var text = cell.AddParagraph();
        text.Format.Alignment = align;
        text.Format.SpaceBefore = Unit.FromPoint(2);
        text.Format.Font.Size = size;
        text.Format.Font.Bold = size > 10;
        if (!string.IsNullOrWhiteSpace(value))
        {
            text.AddText(PdfReport.Breakable(value, width * 9.5 / size));
        }

        return text;
    }

    /// <summary>
    /// Block eines Bauvorhabens (oder die Sammelliste) als eine Tabelle: grau hinterlegter Kopf mit Nummer und Bezeichnung groß, Strichcode rechts, und
    /// Spaltenkopf (beide auf Folgeseiten wiederholt), darauf die Positionen.
    /// </summary>
    private static void Block(Section section, string? number, string title, string? subline, IReadOnlyList<(PickingItem Item, string? Split)> rows,
        bool withLocation, bool barcode, string? conditions = null)
    {
        // Spalten: Kästchen, Menge, Einheit, Artikel (zwei Spalten, in den Positionen verbunden), Lagerplatz. Der rechte Teil des Artikels und der
        // Lagerplatz sind zusammen so breit wie der Strichcode im Blockkopf.
        var article = MaterialForm.Width - CheckWidth - QuantityWidth - UnitWidth - (withLocation ? LocationWidth : 0);
        var tail = BarcodeWidth - (withLocation ? LocationWidth : 0);
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        table.AddColumn(Unit.FromCentimeter(CheckWidth));
        table.AddColumn(Unit.FromCentimeter(QuantityWidth)).Format.Alignment = ParagraphAlignment.Right;
        table.AddColumn(Unit.FromCentimeter(UnitWidth));
        table.AddColumn(Unit.FromCentimeter(article - tail));
        table.AddColumn(Unit.FromCentimeter(tail));
        if (withLocation)
        {
            table.AddColumn(Unit.FromCentimeter(LocationWidth));
        }

        var columns = table.Columns.Count;
        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Shading.Color = Band;
        head.TopPadding = Unit.FromPoint(5);
        head.BottomPadding = Unit.FromPoint(5);
        head.VerticalAlignment = VerticalAlignment.Center;
        head.Borders.Top.Width = 1.5;
        head.Borders.Top.Color = MaterialForm.Ink;
        var code = barcode && PdfBarcode.Fit(number?.Trim(), (BarcodeWidth - 0.3) * 10) is not null ? number!.Trim() : null;
        var left = head.Cells[0];
        left.MergeRight = code is null ? columns - 1 : 3;
        left.Format.Alignment = ParagraphAlignment.Left;
        var leftWidth = (code is null ? MaterialForm.Width : MaterialForm.Width - BarcodeWidth) - 0.3;
        var name = left.AddParagraph();
        name.Format.Font.Size = ProjectSize;
        name.Format.Font.Bold = true;
        name.Format.KeepTogether = true;
        var scale = 9.5 / ProjectSize;
        if (!string.IsNullOrWhiteSpace(number))
        {
            var indent = PdfReport.Measure(number.Trim(), MaterialForm.Font, ProjectSize, bold: true) + 14;
            name.Format.LeftIndent = Unit.FromPoint(indent);
            name.Format.FirstLineIndent = Unit.FromPoint(-indent);
            name.Format.TabStops.AddTabStop(Unit.FromPoint(indent));
            name.AddText(number.Trim());
            name.AddTab();
            name.AddText(PdfReport.Breakable(title, (leftWidth - Unit.FromPoint(indent).Centimeter) * scale));
        }
        else
        {
            name.AddText(PdfReport.Breakable(title, leftWidth * scale));
        }

        if (!string.IsNullOrWhiteSpace(subline))
        {
            var sub = left.AddParagraph(PdfReport.Breakable(subline, leftWidth));
            sub.Format.SpaceBefore = Unit.FromPoint(2);
            sub.Format.Font.Size = 9;
        }

        // Anlieferung und Baustelle (Fahrzeug, Zugang, Mischplatz, Restsand): bestimmt, was und wie geladen wird; klein unter der Bezeichnung.
        if (!string.IsNullOrWhiteSpace(conditions))
        {
            var label = left.AddParagraph("ANLIEFERUNG UND BAUSTELLE");
            label.Format.SpaceBefore = Unit.FromPoint(4);
            label.Format.Font.Size = 6.5;
            label.Format.Font.Bold = true;
            label.Format.Font.Color = PdfReport.Muted;
            foreach (var condition in conditions.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                left.AddParagraph(PdfReport.Breakable(condition, leftWidth)).Format.Font.Size = 9;
            }
        }

        if (code is not null)
        {
            var right = head.Cells[4];
            right.MergeRight = columns - 5;
            PdfBarcode.AddTo(right, code, BarcodeWidth - 0.3);
        }

        var captions = table.AddRow();
        captions.HeadingFormat = true;
        captions.TopPadding = Unit.FromPoint(3);
        captions.BottomPadding = Unit.FromPoint(2.5);
        captions.Format.Font.Size = 7;
        captions.Format.Font.Bold = true;
        captions.Format.Font.Color = PdfReport.Muted;
        captions.Borders.Bottom.Width = 0.75;
        captions.Borders.Bottom.Color = MaterialForm.Ink;
        captions.Cells[0].AddParagraph("OK").Format.Alignment = ParagraphAlignment.Center;
        captions.Cells[1].AddParagraph("MENGE");
        captions.Cells[2].AddParagraph("EINHEIT");
        captions.Cells[3].MergeRight = 1;
        captions.Cells[3].AddParagraph("ARTIKEL");
        if (withLocation)
        {
            captions.Cells[5].AddParagraph("LAGERPLATZ");
        }

        var index = 0;
        foreach (var (item, split) in rows)
        {
            var row = table.AddRow();
            row.Height = Unit.FromCentimeter(0.95);
            row.HeightRule = RowHeightRule.AtLeast;
            row.TopPadding = Unit.FromPoint(3.5);
            row.BottomPadding = Unit.FromPoint(3.5);
            row.VerticalAlignment = VerticalAlignment.Center;
            row.Borders.Bottom.Width = 0.25;
            row.Borders.Bottom.Color = Line;
            if (index++ % 2 == 1)
            {
                row.Shading.Color = Stripe;
            }

            Box(row.Cells[0]);
            var quantity = row.Cells[1].AddParagraph(OrderEndpoints.Quantity(item.Quantity).Replace(' ', ' '));
            quantity.Format.Font.Size = Fit(OrderEndpoints.Quantity(item.Quantity), QuantityWidth, QuantitySize);
            quantity.Format.Font.Bold = true;
            var unit = row.Cells[2].AddParagraph(item.Unit.Trim());
            unit.Format.Font.Size = Fit(item.Unit.Trim(), UnitWidth, ItemSize);
            unit.Format.Font.Bold = true;
            row.Cells[3].MergeRight = 1;
            var description = row.Cells[3].AddParagraph(PdfReport.Breakable(item.Description, (article - 0.3) * 9.5 / ItemSize));
            description.Format.Font.Size = ItemSize;
            var small = string.Join(", ", new[] { item.ArticleNumber is null ? null : $"Art.-Nr. {item.ArticleNumber}", item.Note }
                .Where(v => !string.IsNullOrWhiteSpace(v)));
            foreach (var line in new[] { small, split is null ? null : $"Aufteilung {split}" }.Where(v => !string.IsNullOrEmpty(v)))
            {
                var detail = row.Cells[3].AddParagraph(PdfReport.Breakable(line!, article - 0.3));
                detail.Format.SpaceBefore = Unit.FromPoint(1);
                detail.Format.Font.Size = 8;
                detail.Format.Font.Color = PdfReport.Muted;
            }

            if (withLocation && item.Location is not null)
            {
                var location = row.Cells[5].AddParagraph(PdfReport.Breakable(item.Location, (LocationWidth - 0.3) * 9.5 / 10));
                location.Format.Font.Size = 10;
                location.Format.Font.Bold = true;
            }
        }

        var last = table.Rows[table.Rows.Count - 1];
        last.Borders.Bottom.Width = 0.75;
        last.Borders.Bottom.Color = MaterialForm.Ink;
        // Kurze Blöcke bleiben auf einer Seite (der Block beginnt dann auf einem neuen Blatt), lange beginnen mit mindestens zwei Positionen.
        // Die Bindung liegt nur auf den Positionen: an Kopfzeilen gebundene Positionen würde MigraDoc auf Folgeseiten mitwiederholen.
        var data = rows.Count;
        if (data > 1)
        {
            table.Rows[2].KeepWith = data <= KeepTogetherLimit ? data - 1 : 1;
        }
    }

    /// <summary>Leeres Kästchen zum Abhaken (gerahmter Absatz, etwa 4,5 mm im Quadrat).</summary>
    private static void Box(Cell cell)
    {
        var box = cell.AddParagraph(" ");
        var side = Unit.FromMillimeter(4.5).Point;
        var inner = Unit.FromCentimeter(CheckWidth).Point - 8;
        box.Format.LeftIndent = Unit.FromPoint((inner - side) / 2);
        box.Format.RightIndent = Unit.FromPoint((inner - side) / 2);
        box.Format.LineSpacingRule = LineSpacingRule.Exactly;
        box.Format.LineSpacing = Unit.FromPoint(side - 1.5);
        box.Format.Font.Size = 6;
        foreach (var border in new[] { box.Format.Borders.Top, box.Format.Borders.Bottom, box.Format.Borders.Left, box.Format.Borders.Right })
        {
            border.Width = 0.9;
            border.Color = MaterialForm.Ink;
        }
    }

    /// <summary>Schriftgröße, mit der ein Wert einzeilig in die Spalte passt (höchstens <paramref name="size"/>, mindestens 7 pt).</summary>
    private static double Fit(string value, double widthCm, double size)
    {
        var available = Unit.FromCentimeter(widthCm).Point - 8;
        var measured = PdfReport.Measure(value, MaterialForm.Font, size, bold: true);
        return measured <= available ? size : Math.Max(7, Math.Floor(size * available / measured * 10) / 10);
    }

    /// <summary>Abschluss: „Kommissioniert von … am …“ und „Geladen von …“ mit Schreiblinien.</summary>
    private static void Signatures(Section section)
    {
        // Bezeichnungen einzeilig (gemessen), die Schreiblinien teilen sich den Rest.
        double Label(string text) => Unit.FromPoint(PdfReport.Measure(text, MaterialForm.Font, 10, bold: true) + 10).Centimeter;
        var rest = MaterialForm.Width - Label("Kommissioniert von") - Label("am") - Label("Geladen von") - 0.8;
        double[] widths = [Label("Kommissioniert von"), rest * 0.42, Label("am") + 0.2, rest * 0.25, 0.6, Label("Geladen von") + 0.2, rest * 0.33];
        var scale = MaterialForm.Width / widths.Sum();
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(2);
        table.RightPadding = Unit.FromPoint(2);
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width * scale));
        }

        var row = table.AddRow();
        row.Height = Unit.FromCentimeter(0.9);
        row.HeightRule = RowHeightRule.AtLeast;
        row.VerticalAlignment = VerticalAlignment.Bottom;
        foreach (var (index, text) in new[] { (0, "Kommissioniert von"), (2, "am"), (5, "Geladen von") })
        {
            var label = row.Cells[index].AddParagraph(text);
            label.Format.Font.Size = 10;
            label.Format.Font.Bold = true;
            label.Format.Alignment = index == 0 ? ParagraphAlignment.Left : ParagraphAlignment.Right;
        }

        foreach (var index in new[] { 1, 3, 6 })
        {
            row.Cells[index].Borders.Bottom.Width = 0.75;
            row.Cells[index].Borders.Bottom.Color = MaterialForm.Ink;
        }
    }
}

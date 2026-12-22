using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Spreadsheets;
using EstrichOne.Api.Modules.Bauakten.Exports;
using MigraDoc.DocumentObjectModel;

namespace EstrichOne.Api.Modules.Measurements;

/// <summary>Aufmaßblatt als PDF (Formularstil) und Excel-Datei.</summary>
internal static class MeasurementOutput
{
    public static string KindName(MeasurementKind kind) => kind switch
    {
        MeasurementKind.Area => "Fläche",
        MeasurementKind.Opening => "Aussparung",
        MeasurementKind.EdgeStrip => "Randdämmstreifen",
        MeasurementKind.MovementJoint => "Bewegungsfuge",
        MeasurementKind.ControlJoint => "Scheinfuge",
        MeasurementKind.Profile => "Profil, Schiene",
        MeasurementKind.Edge => "Kante, Sockel, Kehle",
        MeasurementKind.Interruption => "Unterbrechung",
        MeasurementKind.Step => "Stufe",
        MeasurementKind.MeasuringPoint => "CM-Messstelle",
        _ => "Durchführung, Einbauteil",
    };

    public static string RulesText(MeasurementRules r) =>
        $"Abrechnung nach {r.Standard}:{r.Edition}. Aussparungen bis einschließlich {PdfReport.Number(r.OpeningLimit)} m² je Stück werden übermessen, größere vollständig abgezogen. "
        + $"Fugen werden übermessen. Unterbrechungen von Längenmaßen bis einschließlich {PdfReport.Number(r.InterruptionLimit)} m je Stück werden übermessen, längere abgezogen. "
        + "Das Anarbeiten an abgezogene Aussparungen ist als Abwicklungslänge gesondert ausgewiesen.";

    private static string Remark(MeasurementLine line, MeasurementLineResult result) => (line.Kind, result.Deducted) switch
    {
        (_, false) => "übermessen",
        (MeasurementKind.Opening, true) => result.WorkingLength is { } w ? $"Abzug, Anarbeiten {PdfReport.Number(w)} m" : "Abzug",
        (_, true) => "Abzug",
        _ => string.Empty,
    };

    private static string LineText(MeasurementLine line) =>
        string.Join(": ", new[] { KindName(line.Kind) + (line.Target is { } t ? $" ({KindName(t)})" : string.Empty), line.Text }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static decimal? Signed(MeasurementLine line, MeasurementLineResult result) =>
        result.Deducted == true ? -result.Quantity : result.Deducted == false ? 0 : result.Quantity;

    private static string Thickness(MeasurementArea area, MeasurementAreaResult result) => string.Join(", ", new[]
    {
        area.ThicknessMillimeters is { } t ? $"Solldicke {t} mm" : null,
        result.AverageThickness is { } average && area.ThicknessPoints.Count > 0
            ? $"gemessen im Mittel {PdfReport.Number(average, 1)} mm (min. {result.MinThickness}, max. {result.MaxThickness}, {area.ThicknessPoints.Count} Messpunkte)" : null,
    }.OfType<string>());

    public static string AreaName(MeasurementArea area) => string.IsNullOrWhiteSpace(area.Floor) ? area.Name : $"{area.Floor}, {area.Name}";

    public static byte[] Pdf(MeasurementSheet sheet, MeasurementResult result, BauakteReportInfo info, PdfCompany company, DateTimeOffset now)
    {
        var title = $"Aufmaß {sheet.Number}";
        var (document, section) = PdfErp.Create($"{title} {info.Number}: {info.Title}", "Aufmaß", company, printedAt: now);
        PdfErp.Head(section, company, title,
            [new("Aufgemessen am", PdfReport.Date(sheet.MeasuredOn)), new("Grundlage", sheet.Basis == MeasurementBasis.Plan ? "Zeichnung" : "Baustelle")],
            [new("Stand", sheet.Status == MeasurementStatus.Final ? "abgeschlossen" : "Entwurf", Highlight: true)],
            project: new(info.Number ?? "ohne Nummer", info.Title), barcode: info.Number);
        var block = new PdfErpSheet(section);
        block.Block("Angaben zum Aufmaß");
        block.Fields(
        [
            new("Bezeichnung", sheet.Title),
            new("Baustelle", string.Join("\n", new[] { info.Street, $"{info.PostalCode} {info.City}".Trim() }.Where(s => !string.IsNullOrWhiteSpace(s)))),
            new("Auftraggeber", info.Customer?.Name),
        ]);

        block.Block("Zusammenstellung");
        var width = block.Width;
        var summary = block.Table(new PdfErp.Column("Leistung", width - 7.5), new PdfErp.Column("Menge", 4, ParagraphAlignment.Right), new PdfErp.Column("Einheit", 3.5));
        foreach (var s in result.Screeds)
        {
            var detail = string.Join(", ", new[] { s.ThicknessMillimeters is { } t ? $"{t} mm" : null, s.Heated ? "Heizestrich" : null }.OfType<string>());
            PdfErp.Line(summary, detail.Length > 0 ? $"{s.ScreedType}, {detail}" : s.ScreedType, PdfReport.Number(s.Area), "m²");
        }

        PdfErp.Total(summary, "Fläche gesamt", PdfReport.Number(result.Net), "m²");
        PdfErp.Line(summary, "Volumen (Fläche mal mittlere Dicke)", PdfReport.Number(result.Volume), "m³");
        if (result.WorkingLength > 0)
        {
            PdfErp.Line(summary, "Anarbeiten an Aussparungen (Abwicklung)", PdfReport.Number(result.WorkingLength), "m");
        }

        foreach (var total in result.Totals)
        {
            PdfErp.Line(summary, KindName(total.Kind), PdfReport.Number(total.Quantity, total.Unit == "St" && total.Quantity % 1 == 0 ? 0 : 2), total.Unit == "St" ? "Stück" : total.Unit);
        }

        block.Close(summary);
        block.Note(RulesText(sheet.Rules), muted: true);

        foreach (var (area, values) in sheet.Areas.Zip(result.Areas))
        {
            block.Block(AreaName(area));
            var facts = string.Join(", ", new[] { area.ScreedType, area.Heated ? "Heizestrich" : null, Thickness(area, values) }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (facts.Length > 0)
            {
                block.Sub(facts);
            }

            var table = block.Table(new PdfErp.Column("Bezeichnung", width - 12.4), new PdfErp.Column("Anzahl", 1.6, ParagraphAlignment.Right),
                new PdfErp.Column("Rechenansatz", 4), new PdfErp.Column("Ergebnis", 2.6, ParagraphAlignment.Right), new PdfErp.Column("Hinweis", 4.2));
            foreach (var (line, r) in area.Lines.Zip(values.Lines))
            {
                PdfErp.Line(table, LineText(line), PdfReport.Number(line.Count, line.Count % 1 == 0 ? 0 : 2), line.Expression,
                    Signed(line, r) is { } q ? $"{PdfReport.Number(q)} {MeasurementCalculator.Unit(line.Kind)}" : "–", r.Problem ?? Remark(line, r));
            }

            PdfErp.Total(table, "Fläche", string.Empty, string.Empty, $"{PdfReport.Number(values.Net)} m²",
                values.Volume is { } v ? $"Volumen {PdfReport.Number(v)} m³" : string.Empty);
            block.Close(table);
            if (!string.IsNullOrWhiteSpace(area.Note))
            {
                block.Note(area.Note);
            }
        }

        if (!string.IsNullOrWhiteSpace(sheet.Note))
        {
            block.Block("Bemerkungen");
            block.Note(sheet.Note);
        }

        block.End();
        PdfReport.AddSignatures(section, 1.8, new PdfSignature("Auftragnehmer", "Ort, Datum, Name, Unterschrift"),
            new PdfSignature("Auftraggeber", "Ort, Datum, Name, Unterschrift"));
        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    public static byte[] Excel(MeasurementSheet sheet, MeasurementResult result, BauakteReportInfo info)
    {
        var writer = new XlsxWriter();
        var s = writer.AddSheet($"Aufmaß {sheet.Number}");
        s.Set(1, 1, $"Aufmaß {sheet.Number}: {sheet.Title}", XlsxStyle.Title).Set(2, 1, $"{info.Number} {info.Title}".Trim())
            .Set(3, 1, "Aufgemessen am").Set(3, 2, sheet.MeasuredOn, XlsxStyle.Date).Set(4, 1, RulesText(sheet.Rules));
        string[] head = ["Geschoss", "Raum", "Estrichart", "Art", "Bezeichnung", "Anzahl", "Rechenansatz", "Ergebnis", "Einheit", "Hinweis"];
        const int first = 6;
        for (var c = 0; c < head.Length; c++)
        {
            s.Set(first, c + 1, head[c], XlsxStyle.Header);
        }

        var row = first + 1;
        foreach (var (area, values) in sheet.Areas.Zip(result.Areas))
        {
            foreach (var (line, r) in area.Lines.Zip(values.Lines))
            {
                s.Set(row, 1, area.Floor).Set(row, 2, area.Name).Set(row, 3, area.ScreedType).Set(row, 4, KindName(line.Kind)).Set(row, 5, line.Text)
                    .Set(row, 6, line.Count).Set(row, 7, line.Expression).Set(row, 8, Signed(line, r)).Set(row, 9, MeasurementCalculator.Unit(line.Kind))
                    .Set(row, 10, r.Problem ?? Remark(line, r));
                row++;
            }
        }

        double[] widths = [16, 24, 26, 24, 30, 9, 26, 12, 9, 34];
        for (var c = 0; c < widths.Length; c++)
        {
            s.Width(c + 1, widths[c]);
        }

        s.Freeze(first);

        var t = writer.AddSheet("Zusammenstellung");
        t.Set(1, 1, "Leistung", XlsxStyle.Header).Set(1, 2, "Menge", XlsxStyle.Header).Set(1, 3, "Einheit", XlsxStyle.Header).Width(1, 48).Width(2, 14).Width(3, 10);
        row = 2;
        foreach (var x in result.Screeds)
        {
            t.Set(row, 1, string.Join(", ", new[] { x.ScreedType, x.ThicknessMillimeters is { } mm ? $"{mm} mm" : null, x.Heated ? "Heizestrich" : null }.OfType<string>()))
                .Set(row, 2, x.Area).Set(row++, 3, "m²");
        }

        t.Set(row, 1, "Fläche gesamt", XlsxStyle.Bold).Set(row, 2, result.Net, XlsxStyle.Bold).Set(row++, 3, "m²");
        t.Set(row, 1, "Volumen").Set(row, 2, result.Volume).Set(row++, 3, "m³");
        t.Set(row, 1, "Anarbeiten an Aussparungen").Set(row, 2, result.WorkingLength).Set(row++, 3, "m");
        foreach (var total in result.Totals)
        {
            t.Set(row, 1, KindName(total.Kind)).Set(row, 2, total.Quantity).Set(row++, 3, total.Unit);
        }

        return writer.Build();
    }
}

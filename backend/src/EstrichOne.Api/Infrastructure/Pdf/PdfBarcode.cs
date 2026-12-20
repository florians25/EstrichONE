using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Strichcode (Code 128, <see cref="Code128"/>) in Ausdrucken, z. B. mit der Bauvorhaben- oder Bestellnummer. Gezeichnet als Vektorgrafik
/// (schwarz gefüllte Tabellenzellen, kein Bild), damit er in jeder Auflösung scharf druckt: Modulbreite 0,375 mm (bei wenig Platz bis
/// 0,33 mm), Strichhöhe 12 mm, Ruhezone links und rechts je 10 Module, darunter der Klartext. Rechtsbündig in der Zelle; links daneben
/// kann der Aufrufer weiteren Inhalt setzen.
/// </summary>
public static class PdfBarcode
{
    /// <summary>Bevorzugte und kleinste Modulbreite in mm.</summary>
    public const double Module = 0.375;
    public const double MinModule = 0.33;

    /// <summary>Strichhöhe in mm.</summary>
    public const double BarHeight = 12;

    /// <summary>Schriftgröße des Klartexts in Punkt.</summary>
    public const double TextSize = 8;

    /// <summary>Gesamthöhe in mm (Striche, Abstand, Klartext).</summary>
    public const double Height = BarHeight + 4.2;

    /// <summary>Kennzeichen der Tabelle mit den Strichen (für Prüfungen).</summary>
    public const string Tag = "eo-barcode";

    /// <summary>Modulbreite in mm, mit der der Code samt Ruhezonen in <paramref name="widthMm"/> passt; null, wenn er nicht passt oder leer ist.</summary>
    public static double? Fit(string? value, double widthMm)
    {
        if (!Code128.CanEncode(value))
        {
            return null;
        }

        var modules = Code128.Modules(value!) + (2 * Code128.QuietZone);
        var module = Math.Min(Module, Math.Floor(widthMm / modules * 1000) / 1000);
        return module >= MinModule ? module : null;
    }

    /// <summary>Breite in mm samt Ruhezonen; null, wenn kein Code möglich ist.</summary>
    public static double? Width(string? value, double widthMm = double.MaxValue) =>
        Fit(value, widthMm) is { } module ? (Code128.Modules(value!) + (2 * Code128.QuietZone)) * module : null;

    /// <summary>
    /// Setzt den Strichcode rechtsbündig in <paramref name="cell"/> (verfügbare Breite <paramref name="widthCm"/>). Links daneben setzt
    /// <paramref name="side"/> optional weiteren Inhalt (Breite in cm als zweiter Wert). Ohne Nummer, mit nicht darstellbaren Zeichen oder bei zu
    /// wenig Platz entfällt der Code (Rückgabe false); dann setzt <paramref name="side"/> seinen Inhalt direkt in die Zelle.
    /// </summary>
    public static bool AddTo(Cell cell, string? value, double widthCm, Action<Cell, double>? side = null)
    {
        var text = value?.Trim();
        if (Fit(text, widthCm * 10) is not { } module)
        {
            side?.Invoke(cell, widthCm);
            return false;
        }

        var widths = Code128.Widths(text!);
        var codeMm = (widths.Sum() + (2 * Code128.QuietZone)) * module;
        var restMm = Math.Max(0, (widthCm * 10) - codeMm - 0.05);
        var frame = cell.AddTextFrame();
        frame.Width = Unit.FromMillimeter((widthCm * 10) - 0.05);
        frame.Height = Unit.FromMillimeter(Height);
        frame.MarginLeft = 0;
        frame.MarginRight = 0;
        frame.MarginTop = 0;
        frame.MarginBottom = 0;
        frame.WrapFormat.Style = WrapStyle.TopBottom;
        frame.WrapFormat.DistanceTop = 0;
        frame.WrapFormat.DistanceBottom = 0;

        var table = frame.AddTable();
        table.Tag = Tag;
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.TopPadding = 0;
        table.BottomPadding = 0;
        var filler = restMm > 0;
        if (filler)
        {
            table.AddColumn(Unit.FromMillimeter(restMm));
        }

        table.AddColumn(Unit.FromMillimeter(Code128.QuietZone * module));
        foreach (var w in widths)
        {
            table.AddColumn(Unit.FromMillimeter(w * module));
        }

        table.AddColumn(Unit.FromMillimeter(Code128.QuietZone * module));
        var first = filler ? 1 : 0;
        var bars = table.AddRow();
        bars.HeightRule = RowHeightRule.Exactly;
        bars.Height = Unit.FromMillimeter(BarHeight);
        for (var i = 0; i < widths.Count; i += 2)
        {
            bars.Cells[first + 1 + i].Shading.Color = Colors.Black;
        }

        var caption = table.AddRow();
        caption.TopPadding = Unit.FromPoint(1.5);
        caption.Cells[first].MergeRight = widths.Count + 1;
        var label = caption.Cells[first].AddParagraph(text!);
        label.Format.Alignment = ParagraphAlignment.Center;
        label.Format.Font.Name = PdfErp.Font;
        label.Format.Font.Size = TextSize;
        label.Format.Font.Bold = false;
        label.Format.Font.Color = PdfErp.Ink;
        label.Format.SpaceBefore = 0;
        label.Format.SpaceAfter = 0;
        label.Format.LineSpacingRule = LineSpacingRule.Single;
        if (filler)
        {
            bars.Cells[0].MergeDown = 1;
            side?.Invoke(bars.Cells[0], (restMm / 10) - 0.1);
        }

        return true;
    }
}

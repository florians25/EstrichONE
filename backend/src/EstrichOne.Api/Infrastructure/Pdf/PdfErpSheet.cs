using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Bericht im ERP-Formularstil (<see cref="PdfErp"/>) aus Blöcken, z. B. Bauakte, Anlageprotokoll, Bautagebuch: Jeder Block ist ein gerahmter
/// Kasten mit grauer Titelleiste (<see cref="Block"/>), darin Feldraster (<see cref="Fields"/>), Tabellen (<see cref="Table"/>) und Hinweise
/// (<see cref="Note"/>) direkt untereinander, Zwischentitel (<see cref="Sub"/>) fett mit Linie darunter. Die Titelleiste steht in der ersten
/// Tabelle des Blocks und bleibt mit der ersten Zeile zusammen; ein Block ohne Inhalt entfällt ganz. Zwischen den Blöcken 10 pt Abstand.
/// </summary>
public sealed class PdfErpSheet
{
    private readonly Section section;
    private readonly List<string> subs = [];
    private string? title;
    private bool open;

    public PdfErpSheet(Section section)
    {
        this.section = section;
        Width = PdfReport.Usable(section);
    }

    /// <summary>Nutzbare Breite in cm.</summary>
    public double Width { get; }

    public Section Section => section;

    /// <summary>Spalten einer Tabelle, im Verhältnis der angegebenen Breiten auf die volle Satzbreite verteilt.</summary>
    public PdfErp.Column[] Columns(params (string Title, double Width, ParagraphAlignment Align)[] columns)
    {
        var factor = Width / columns.Sum(c => c.Width);
        return [.. columns.Select(c => new PdfErp.Column(c.Title, c.Width * factor, c.Align))];
    }

    /// <summary>Neuer Block mit Titelleiste; der vorige wird geschlossen. Die Titelleiste erscheint erst mit dem ersten Inhalt.</summary>
    public void Block(string blockTitle)
    {
        End();
        title = blockTitle;
    }

    /// <summary>Zwischentitel im Block (fett, Linie darunter), erscheint mit dem nächsten Inhalt.</summary>
    public void Sub(string subTitle) => subs.Add(subTitle);

    /// <summary>Block schließen: Abstand zum nächsten Inhalt; Titel ohne Inhalt entfallen.</summary>
    public void End()
    {
        if (open)
        {
            PdfErp.Space(section, 10);
        }

        open = false;
        title = null;
        subs.Clear();
    }

    /// <summary>Überschrift eines größeren Teils (z. B. „Dokumentation der Bauakte“) über den folgenden Blöcken.</summary>
    public Paragraph Heading(string text)
    {
        End();
        var paragraph = section.AddParagraph(text);
        paragraph.Format.Font.Name = PdfErp.Font;
        paragraph.Format.Font.Size = PdfErp.Title - 2;
        paragraph.Format.Font.Bold = true;
        paragraph.Format.SpaceBefore = 0;
        paragraph.Format.SpaceAfter = Unit.FromPoint(6);
        paragraph.Format.KeepWithNext = true;
        return paragraph;
    }

    /// <summary>
    /// Tabelle des laufenden Blocks beginnen: Titelleiste und Zwischentitel, falls offen, und optional der Spaltenkopf (auf Folgeseiten
    /// wiederholt). <c>Top</c> sagt, ob die erste eigene Zeile eine Linie oben braucht (Tabelle ohne Kopfzeilen am Anfang eines Kastens).
    /// </summary>
    public (Table Table, bool Top) Begin(IReadOnlyList<PdfErp.Column> columns, bool columnHead = false)
    {
        var table = PdfErp.Table(section, columns);
        var count = columns.Count;
        var heads = new List<Row>();
        if (title is not null)
        {
            heads.Add(PdfErp.TitleBar(table, title));
            title = null;
        }

        foreach (var text in subs)
        {
            var row = table.AddRow();
            row.Format.Font.Bold = true;
            row.Format.Font.Size = PdfErp.Heading;
            row.TopPadding = Unit.FromPoint(PdfErp.RowPadding + 1);
            row.BottomPadding = Unit.FromPoint(PdfErp.RowPadding);
            PdfErp.FrameRow(row, count, top: heads.Count == 0 && !open);
            row.Borders.Bottom.Width = PdfErp.Hair;
            row.Borders.Bottom.Color = PdfErp.Grid;
            row.Cells[0].MergeRight = count - 1;
            row.Cells[0].AddParagraph(text);
            heads.Add(row);
        }

        subs.Clear();
        if (columnHead)
        {
            var head = PdfErp.ColumnHead(table, columns, top: heads.Count == 0 && !open);
            heads.Add(head);
        }

        // Kopfzeilen bleiben mit der ersten Zeile zusammen; mit Spaltenkopf wiederholen sie sich auf Folgeseiten.
        foreach (var row in heads)
        {
            row.HeadingFormat = columnHead;
            row.KeepWith = 1;
        }

        var top = heads.Count == 0 && !open;
        open = true;
        return (table, top);
    }

    /// <summary>
    /// Feldraster in <paramref name="columns"/> Spalten („Bezeichnung:“ fett und klein über dem Wert), Zeilen im Wechsel hellgrau, Spalten durch
    /// Linien getrennt. Leere Angaben entfallen, ein Raster ohne Angaben ganz.
    /// </summary>
    public Table? Fields(IEnumerable<PdfErp.Meta> fields, int columns = 3)
    {
        var list = fields.Where(f => !string.IsNullOrWhiteSpace(f.Value)).ToList();
        if (list.Count == 0)
        {
            return null;
        }

        var each = Width / columns;
        var (table, top) = Begin([.. Enumerable.Range(0, columns).Select(_ => new PdfErp.Column(string.Empty, each))]);
        table.TopPadding = Unit.FromPoint(2);
        table.BottomPadding = Unit.FromPoint(2.5);
        var heads = table.Rows.Count;
        var rows = (list.Count + columns - 1) / columns;
        for (var r = 0; r < rows; r++)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            PdfErp.FrameRow(row, columns, top: top && r == 0);
            if (r % 2 == 1)
            {
                row.Shading.Color = PdfErp.Zebra;
            }

            for (var c = 0; c < columns; c++)
            {
                if (c > 0)
                {
                    row.Cells[c].Borders.Left.Width = PdfErp.Frame;
                    row.Cells[c].Borders.Left.Color = PdfErp.Ink;
                }

                var index = (r * columns) + c;
                if (index < list.Count)
                {
                    PdfErp.Field(row.Cells[c], list[index], each - 0.3);
                }
            }
        }

        // Kurze Raster bleiben zusammen, lange dürfen umbrechen.
        if (rows <= 6)
        {
            for (var r = heads; r < table.Rows.Count - 1; r++)
            {
                table.Rows[r].KeepWith = table.Rows.Count - 1 - r;
            }
        }

        CloseRows(table);
        return table;
    }

    /// <summary>
    /// Angaben als zweispaltige Liste im laufenden Block: Bezeichnung fett links mit fester Breite, Wert rechts daneben (mehrzeilig mit „\n“,
    /// lange Wörter wie Prüfsummen umbrechbar), Zeilen im Wechsel hellgrau. Für lange Werte, die im Feldraster zu eng stünden. Leere Angaben entfallen.
    /// </summary>
    public Table? Facts(IEnumerable<PdfErp.Meta> facts, double labelWidth = 4.6)
    {
        var list = facts.Where(f => !string.IsNullOrWhiteSpace(f.Value)).ToList();
        if (list.Count == 0)
        {
            return null;
        }

        var (table, top) = Begin([new PdfErp.Column(string.Empty, labelWidth), new PdfErp.Column(string.Empty, Width - labelWidth)]);
        for (var i = 0; i < list.Count; i++)
        {
            var row = PdfErp.Line(table, list[i].Label, list[i].Value);
            PdfErp.FrameRow(row, 2, top && i == 0);
            row.Cells[0].Format.Font.Bold = true;
            row.Cells[1].Borders.Left.Width = PdfErp.Hair;
            row.Cells[1].Borders.Left.Color = PdfErp.Grid;
            if (list[i].Highlight)
            {
                row.Cells[1].Format.Font.Bold = true;
            }
        }

        CloseRows(table);
        return table;
    }

    /// <summary>Tabelle mit Spaltenkopf im laufenden Block; Zeilen mit <see cref="PdfErp.Line"/> und <see cref="PdfErp.Total"/>, Abschluss mit <see cref="Close"/>.</summary>
    public Table Table(params PdfErp.Column[] columns) => Begin(columns, columnHead: true).Table;

    /// <summary>Linie unter der letzten Zeile; die letzten beiden Zeilen bleiben zusammen.</summary>
    public void Close(Table table)
    {
        if (table.Rows.Cast<Row>().Count(r => !r.HeadingFormat) > 3)
        {
            table.Rows[table.Rows.Count - 2].KeepWith = 1;
        }

        CloseRows(table);
    }

    /// <summary>Hinweis oder Fließtext über die volle Breite des Kastens (mehrzeilig mit „\n“).</summary>
    public Row Note(string text, bool muted = false)
    {
        var (table, top) = Begin([new PdfErp.Column(string.Empty, Width)]);
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        PdfErp.FrameRow(row, 1, top);
        var paragraph = row.Cells[0].AddParagraph();
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                paragraph.AddLineBreak();
            }

            paragraph.AddText(PdfReport.Breakable(lines[i], Width));
        }

        if (muted)
        {
            paragraph.Format.Font.Color = PdfErp.Grid;
        }

        CloseRows(table);
        return row;
    }

    private static void CloseRows(Table table)
    {
        var last = table.Rows[table.Rows.Count - 1];
        last.Borders.Bottom.Width = PdfErp.Frame;
        last.Borders.Bottom.Color = PdfErp.Ink;
    }
}

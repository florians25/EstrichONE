using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Xml;

namespace EstrichOne.Api.Infrastructure.Spreadsheets;

/// <summary>Zelle einer gelesenen Tabelle: Text, Zahl (bei Datumsformat zusätzlich als Datum) und ggf. die Formel.</summary>
public sealed record XlsxCell(string? Text, double? Number, bool IsDate, string? Formula)
{
    public DateTime? Date => IsDate && Number is { } n && n is > 0 and < 2958466 ? DateTime.FromOADate(n) : null;

    /// <summary>Anzeigetext: Text, sonst die Zahl in deutscher Schreibweise.</summary>
    public string Display => Text ?? Number?.ToString("0.##", CultureInfo.GetCultureInfo("de-DE")) ?? string.Empty;

    public bool IsEmpty => string.IsNullOrWhiteSpace(Text) && Number is null;
}

/// <summary>Erstes Tabellenblatt einer Excel-Datei (zeilen- und spaltenweise ab 1).</summary>
public sealed class XlsxSheet(string name, IReadOnlyDictionary<(int Row, int Column), XlsxCell> cells)
{
    public string Name { get; } = name;

    public int MaxRow { get; } = cells.Count == 0 ? 0 : cells.Keys.Max(k => k.Row);

    public int MaxColumn { get; } = cells.Count == 0 ? 0 : cells.Keys.Max(k => k.Column);

    public XlsxCell? this[int row, int column] => cells.GetValueOrDefault((row, column));

    public static string ColumnName(int column)
    {
        var name = string.Empty;
        for (var c = column; c > 0; c = (c - 1) / 26)
        {
            name = (char)('A' + ((c - 1) % 26)) + name;
        }

        return name;
    }
}

public sealed class XlsxFormatException(string message) : Exception(message);

/// <summary>
/// Liest das erste Blatt einer .xlsx-Datei (Office Open XML) ohne Fremdbibliothek: gemeinsame Texte, Inline-Texte, Zahlen,
/// Datumsformate und zwischengespeicherte Formelergebnisse. Schutz vor Zip-Bomben (Größe entpackt), ohne DTD und externe Verweise.
/// </summary>
public static class XlsxReader
{
    private const long MaxEntryBytes = 60L * 1024 * 1024;
    private const int MaxRows = 50_000;
    private const int MaxColumns = 200;
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static XlsxSheet ReadFirstSheet(byte[] bytes)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            var workbook = Load(zip, "xl/workbook.xml") ?? throw new XlsxFormatException("Die Datei ist keine Excel-Arbeitsmappe (.xlsx).");
            var ns = new XmlNamespaceManager(workbook.NameTable);
            ns.AddNamespace("m", Main);
            ns.AddNamespace("r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
            var sheet = workbook.SelectSingleNode("//m:sheets/m:sheet", ns) as XmlElement ?? throw new XlsxFormatException("Die Arbeitsmappe enthält kein Tabellenblatt.");
            var relationId = sheet.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
            var path = "xl/worksheets/sheet1.xml";
            if (Load(zip, "xl/_rels/workbook.xml.rels") is { } rels)
            {
                foreach (XmlElement rel in rels.GetElementsByTagName("Relationship"))
                {
                    if (rel.GetAttribute("Id") == relationId)
                    {
                        var target = rel.GetAttribute("Target").TrimStart('/');
                        path = target.StartsWith("xl/", StringComparison.Ordinal) ? target : "xl/" + target;
                    }
                }
            }

            var shared = SharedStrings(zip);
            var dateStyles = DateStyles(zip);
            var cells = new Dictionary<(int, int), XlsxCell>();
            var entry = zip.GetEntry(path) ?? throw new XlsxFormatException("Das Tabellenblatt fehlt in der Datei.");
            using var stream = Open(entry);
            using var reader = XmlReader.Create(stream, Settings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "c")
                {
                    continue;
                }

                var reference = reader.GetAttribute("r") ?? string.Empty;
                var type = reader.GetAttribute("t");
                var style = int.TryParse(reader.GetAttribute("s"), CultureInfo.InvariantCulture, out var s) ? s : 0;
                var (row, column) = Parse(reference);
                if (row is < 1 or > MaxRows || column is < 1 or > MaxColumns)
                {
                    using var skipped = reader.ReadSubtree();
                    while (skipped.Read())
                    {
                    }

                    continue;
                }

                string? value = null, formula = null, inline = null;
                using (var cellReader = reader.ReadSubtree())
                {
                    cellReader.Read();
                    while (!cellReader.EOF)
                    {
                        if (cellReader.NodeType == XmlNodeType.Element && cellReader.Depth > 0)
                        {
                            switch (cellReader.LocalName)
                            {
                                case "v": value = cellReader.ReadElementContentAsString(); continue;
                                case "f": formula = cellReader.ReadElementContentAsString(); continue;
                                case "is": inline = InlineText(cellReader); continue;
                            }
                        }

                        cellReader.Read();
                    }
                }

                XlsxCell cell = type switch
                {
                    "s" => new XlsxCell(int.TryParse(value, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < shared.Count ? shared[index] : null,
                        null, false, formula),
                    "inlineStr" => new XlsxCell(inline, null, false, formula),
                    "str" or "e" => new XlsxCell(value, null, false, formula),
                    "b" => new XlsxCell(value == "1" ? "WAHR" : "FALSCH", null, false, formula),
                    _ => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                        ? new XlsxCell(null, number, dateStyles.Contains(style), formula)
                        : new XlsxCell(null, null, false, formula),
                };
                if (!cell.IsEmpty || cell.Formula is not null)
                {
                    cells[(row, column)] = cell;
                }
            }

            return new XlsxSheet(sheet.GetAttribute("name"), cells);
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException or IOException)
        {
            throw new XlsxFormatException("Die Datei ist keine gültige Excel-Arbeitsmappe (.xlsx). Ältere .xls-Dateien bitte in Excel als .xlsx speichern.");
        }
    }

    private static readonly XmlReaderSettings Settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = false };

    private static Stream Open(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxEntryBytes)
        {
            throw new XlsxFormatException("Die Excel-Datei ist zu groß.");
        }

        return entry.Open();
    }

    private static XmlDocument? Load(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path);
        if (entry is null)
        {
            return null;
        }

        using var stream = Open(entry);
        using var reader = XmlReader.Create(stream, Settings);
        var document = new XmlDocument { XmlResolver = null };
        document.Load(reader);
        return document;
    }

    private static List<string> SharedStrings(ZipArchive zip)
    {
        var result = new List<string>();
        var entry = zip.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return result;
        }

        using var stream = Open(entry);
        using var reader = XmlReader.Create(stream, Settings);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "si")
            {
                result.Add(InlineText(reader));
            }
        }

        return result;
    }

    /// <summary>
    /// Text eines si- bzw. is-Elements (auch formatierter Text aus mehreren Läufen, ohne Lautschrift). Danach steht der Leser auf
    /// dem Ende des Elements.
    /// </summary>
    private static string InlineText(XmlReader reader)
    {
        var text = new StringBuilder();
        using (var sub = reader.ReadSubtree())
        {
            sub.Read();
            while (!sub.EOF)
            {
                if (sub.NodeType == XmlNodeType.Element && sub.LocalName == "rPh")
                {
                    sub.Skip();
                    continue;
                }

                if (sub.NodeType == XmlNodeType.Element && sub.LocalName == "t")
                {
                    text.Append(sub.ReadElementContentAsString());
                    continue;
                }

                sub.Read();
            }
        }

        // ReadSubtree lässt den Leser auf dem Endelement stehen; ein weiteres Read() führt zum nächsten Geschwister.
        return text.ToString();
    }

    /// <summary>Stilnummern mit Datumsformat (eingebaute Formate 14 bis 22, 45 bis 47 und eigene mit Tag, Monat oder Jahr).</summary>
    private static HashSet<int> DateStyles(ZipArchive zip)
    {
        var result = new HashSet<int>();
        var styles = Load(zip, "xl/styles.xml");
        if (styles is null)
        {
            return result;
        }

        var custom = new Dictionary<int, string>();
        foreach (XmlElement format in styles.GetElementsByTagName("numFmt"))
        {
            if (int.TryParse(format.GetAttribute("numFmtId"), CultureInfo.InvariantCulture, out var id))
            {
                custom[id] = format.GetAttribute("formatCode");
            }
        }

        var xfs = styles.GetElementsByTagName("cellXfs");
        if (xfs.Count == 0)
        {
            return result;
        }

        var index = 0;
        foreach (XmlNode node in xfs[0]!.ChildNodes)
        {
            if (node is not XmlElement { LocalName: "xf" } xf)
            {
                continue;
            }

            if (int.TryParse(xf.GetAttribute("numFmtId"), CultureInfo.InvariantCulture, out var formatId)
                && (formatId is >= 14 and <= 22 or >= 45 and <= 47 || (custom.TryGetValue(formatId, out var code) && IsDateFormat(code))))
            {
                result.Add(index);
            }

            index++;
        }

        return result;
    }

    internal static bool IsDateFormat(string code)
    {
        // Texte in Anführungszeichen, Farben und Bedingungen in eckigen Klammern sowie maskierte Zeichen entfernen.
        var plain = new StringBuilder();
        var quoted = false;
        var bracket = false;
        for (var i = 0; i < code.Length; i++)
        {
            var c = code[i];
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && c == '[')
            {
                bracket = true;
            }
            else if (!quoted && c == ']')
            {
                bracket = false;
            }
            else if (!quoted && c == '\\')
            {
                i++;
            }
            else if (!quoted && !bracket)
            {
                plain.Append(char.ToLowerInvariant(c));
            }
        }

        var text = plain.ToString();
        return text.IndexOfAny(['d', 'y', 'j', 't']) >= 0 || (text.Contains('m') && !text.Contains('h') && !text.Contains('s') && !text.Contains('0') && !text.Contains('#'));
    }

    internal static (int Row, int Column) Parse(string reference)
    {
        var column = 0;
        var i = 0;
        for (; i < reference.Length && char.IsAsciiLetter(reference[i]); i++)
        {
            column = column * 26 + (char.ToUpperInvariant(reference[i]) - 'A' + 1);
            if (column > 16384)
            {
                return (0, 0);
            }
        }

        return int.TryParse(reference.AsSpan(i), CultureInfo.InvariantCulture, out var row) ? (row, column) : (0, 0);
    }
}

/// <summary>Zellformat beim Schreiben.</summary>
public enum XlsxStyle
{
    Default = 0,
    Bold = 1,
    Date = 2,
    Money = 3,
    Liters = 4,
    WholeNumber = 5,
    MoneyBold = 6,
    Title = 7,
    Header = 8,
}

/// <summary>
/// Schreibt eine einfache .xlsx-Datei (ein oder mehrere Blätter) ohne Fremdbibliothek: Texte, Zahlen mit deutschen Formaten
/// (Datum, Euro, Liter, Kilometer), Formeln mit zwischengespeichertem Ergebnis, Spaltenbreiten, verbundene Zellen, fixierte Kopfzeilen.
/// </summary>
public sealed class XlsxWriter
{
    private readonly List<Sheet> _sheets = [];

    public Sheet AddSheet(string name)
    {
        var sheet = new Sheet(name.Length > 31 ? name[..31] : name);
        _sheets.Add(sheet);
        return sheet;
    }

    public sealed class Sheet(string name)
    {
        internal string Name { get; } = name;
        internal SortedDictionary<int, SortedDictionary<int, (object? Value, string? Formula, XlsxStyle Style)>> Rows { get; } = [];
        internal Dictionary<int, double> Widths { get; } = [];
        internal List<string> Merges { get; } = [];
        internal int FrozenRows { get; private set; }

        public Sheet Set(int row, int column, object? value, XlsxStyle style = XlsxStyle.Default)
        {
            if (value is null or "")
            {
                return this;
            }

            Row(row)[column] = (value, null, style);
            return this;
        }

        /// <summary>Formel (ohne „=“, englische Funktionsnamen) mit dem bereits berechneten Ergebnis.</summary>
        public Sheet Formula(int row, int column, string formula, double cached, XlsxStyle style = XlsxStyle.Default)
        {
            Row(row)[column] = (cached, formula, style);
            return this;
        }

        public Sheet Width(int column, double width)
        {
            Widths[column] = width;
            return this;
        }

        public Sheet Merge(int row1, int column1, int row2, int column2)
        {
            Merges.Add($"{XlsxSheet.ColumnName(column1)}{row1}:{XlsxSheet.ColumnName(column2)}{row2}");
            return this;
        }

        public Sheet Freeze(int rows)
        {
            FrozenRows = rows;
            return this;
        }

        private SortedDictionary<int, (object?, string?, XlsxStyle)> Row(int row)
        {
            if (!Rows.TryGetValue(row, out var cells))
            {
                Rows[row] = cells = [];
            }

            return cells;
        }
    }

    public byte[] Build()
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>"""
                + string.Concat(_sheets.Select((_, i) => $"""<Override PartName="/xl/worksheets/sheet{i + 1}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>"""))
                + "</Types>");
            Write(zip, "_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Write(zip, "xl/workbook.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><workbookPr/><sheets>"""
                + string.Concat(_sheets.Select((s, i) => $"""<sheet name="{SecurityElement.Escape(s.Name)}" sheetId="{i + 1}" r:id="rId{i + 1}"/>"""))
                + """</sheets><calcPr calcId="191029" fullCalcOnLoad="1"/></workbook>""");
            Write(zip, "xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">"""
                + string.Concat(_sheets.Select((_, i) => $"""<Relationship Id="rId{i + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i + 1}.xml"/>"""))
                + $"""<Relationship Id="rId{_sheets.Count + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Write(zip, "xl/styles.xml", Styles);
            for (var i = 0; i < _sheets.Count; i++)
            {
                Write(zip, $"xl/worksheets/sheet{i + 1}.xml", SheetXml(_sheets[i]));
            }
        }

        return memory.ToArray();
    }

    private const string Styles = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="4"><numFmt numFmtId="164" formatCode="dd/mm/yyyy"/><numFmt numFmtId="165" formatCode="#,##0.00\ &quot;€&quot;"/><numFmt numFmtId="166" formatCode="#,##0.00\ &quot;L&quot;"/><numFmt numFmtId="167" formatCode="#,##0"/></numFmts><fonts count="3"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><b/><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><b/><sz val="14"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFF2F4F6"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border><left/><right/><top/><bottom style="thin"><color rgb="FFB0B8C0"/></bottom><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="9"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="167" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="165" fontId="1" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/><xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="0" fontId="1" fillId="2" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf></cellXfs><cellStyles count="1"><cellStyle name="Standard" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

    private static string SheetXml(Sheet sheet)
    {
        var xml = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");
        if (sheet.FrozenRows > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<sheetViews><sheetView workbookViewId="0"><pane ySplit="{sheet.FrozenRows}" topLeftCell="A{sheet.FrozenRows + 1}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        }

        if (sheet.Widths.Count > 0)
        {
            xml.Append("<cols>");
            foreach (var (column, width) in sheet.Widths.OrderBy(w => w.Key))
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<col min="{column}" max="{column}" width="{width:0.##}" customWidth="1"/>""");
            }

            xml.Append("</cols>");
        }

        xml.Append("<sheetData>");
        foreach (var (row, cells) in sheet.Rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}">""");
            foreach (var (column, (value, formula, style)) in cells)
            {
                var reference = XlsxSheet.ColumnName(column) + row.ToString(CultureInfo.InvariantCulture);
                var s = style == XlsxStyle.Default ? string.Empty : $" s=\"{(int)style}\"";
                switch (value)
                {
                    case string text when formula is null:
                        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{reference}" t="inlineStr"{s}><is><t xml:space="preserve">{SecurityElement.Escape(Clean(text))}</t></is></c>""");
                        break;
                    case DateOnly day:
                        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{reference}"{s}><v>{day.ToDateTime(TimeOnly.MinValue).ToOADate():0}</v></c>""");
                        break;
                    default:
                        var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                        var f = formula is null ? string.Empty : $"<f>{SecurityElement.Escape(formula)}</f>";
                        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{reference}"{s}>{f}<v>{number.ToString("R", CultureInfo.InvariantCulture)}</v></c>""");
                        break;
                }
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        if (sheet.Merges.Count > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCells count="{sheet.Merges.Count}">""");
            foreach (var merge in sheet.Merges)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{merge}"/>""");
            }

            xml.Append("</mergeCells>");
        }

        xml.Append("""<pageMargins left="0.5" right="0.5" top="0.6" bottom="0.6" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="landscape" fitToHeight="0"/></worksheet>""");
        return xml.ToString();
    }

    /// <summary>Steuerzeichen entfernen (in XML nicht erlaubt).</summary>
    private static string Clean(string text) => new(text.Where(c => c is '\t' or '\n' or '\r' || !char.IsControl(c)).ToArray());

    private static void Write(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes);
    }
}

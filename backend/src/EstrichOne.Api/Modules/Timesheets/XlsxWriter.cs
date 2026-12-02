using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace EstrichOne.Api.Modules.Timesheets;

/// <summary>Zellformat für <see cref="XlsxWriter"/>.</summary>
internal sealed record XlsxStyle(
    string? NumberFormat = null, bool Bold = false, double FontSize = 10, string? Fill = null, bool Border = false, string? Align = null, bool Wrap = false,
    string? Color = null);

/// <summary>
/// Kleiner Schreiber für Excel-Dateien (Office Open XML) ohne Fremdbibliothek: Texte, Zahlen, Formeln mit zwischengespeichertem
/// Ergebnis, verbundene Zellen, Spaltenbreiten, Querformat. Excel und LibreOffice rechnen die Formeln beim Öffnen neu.
/// </summary>
internal sealed class XlsxWriter
{
    private readonly List<XlsxSheet> _sheets = [];
    private readonly List<XlsxStyle> _styles = [new()];
    private readonly Dictionary<string, int> _formats = new(StringComparer.Ordinal);

    public XlsxSheet AddSheet(string name)
    {
        var clean = new string(name.Where(c => c is not ('\\' or '/' or '?' or '*' or '[' or ']' or ':')).ToArray()).Trim();
        clean = clean.Length == 0 ? "Blatt" : clean[..Math.Min(clean.Length, 28)];
        var unique = clean;
        for (var i = 2; _sheets.Any(s => string.Equals(s.Name, unique, StringComparison.OrdinalIgnoreCase)); i++)
        {
            unique = $"{clean} {i}";
        }

        var sheet = new XlsxSheet(unique, this);
        _sheets.Add(sheet);
        return sheet;
    }

    internal int StyleIndex(XlsxStyle style)
    {
        var index = _styles.IndexOf(style);
        if (index >= 0)
        {
            return index;
        }

        _styles.Add(style);
        return _styles.Count - 1;
    }

    public byte[] Save()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml", ContentTypes());
            Write(zip, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Write(zip, "xl/workbook.xml", Workbook());
            Write(zip, "xl/_rels/workbook.xml.rels", WorkbookRels());
            Write(zip, "xl/styles.xml", Styles());
            for (var i = 0; i < _sheets.Count; i++)
            {
                Write(zip, $"xl/worksheets/sheet{i + 1}.xml", _sheets[i].Xml());
            }
        }

        return stream.ToArray();
    }

    private static void Write(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private string ContentTypes()
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        for (var i = 0; i < _sheets.Count; i++)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/worksheets/sheet{i + 1}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        }

        return sb.Append("</Types>").ToString();
    }

    private string Workbook()
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
        for (var i = 0; i < _sheets.Count; i++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"""<sheet name="{Escape(_sheets[i].Name)}" sheetId="{i + 1}" r:id="rId{i + 1}"/>""");
        }

        return sb.Append("""</sheets><calcPr calcId="191029" fullCalcOnLoad="1"/></workbook>""").ToString();
    }

    private string WorkbookRels()
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (var i = 0; i < _sheets.Count; i++)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{i + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i + 1}.xml"/>""");
        }

        var styles = _sheets.Count + 1;
        return sb.Append(CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{styles}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""").ToString();
    }

    private string Styles()
    {
        foreach (var format in _styles.Select(s => s.NumberFormat).OfType<string>().Distinct())
        {
            if (!_formats.ContainsKey(format) && format != "0")
            {
                _formats[format] = 164 + _formats.Count;
            }
        }

        var fills = _styles.Select(s => s.Fill).OfType<string>().Distinct().ToList();
        var fonts = _styles.Select(s => (s.Bold, s.FontSize, s.Color)).Distinct().ToList();
        if (!fonts.Contains((false, 10, null)))
        {
            fonts.Insert(0, (false, 10, null));
        }

        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        sb.Append(CultureInfo.InvariantCulture, $"""<numFmts count="{_formats.Count}">""");
        foreach (var (code, id) in _formats)
        {
            sb.Append(CultureInfo.InvariantCulture, $"""<numFmt numFmtId="{id}" formatCode="{Escape(code)}"/>""");
        }

        sb.Append(CultureInfo.InvariantCulture, $"""</numFmts><fonts count="{fonts.Count}">""");
        foreach (var (bold, size, color) in fonts)
        {
            sb.Append("<font>").Append(bold ? "<b/>" : string.Empty)
                .Append(CultureInfo.InvariantCulture, $"""<sz val="{size.ToString(CultureInfo.InvariantCulture)}"/>""")
                .Append(color is null ? string.Empty : $"""<color rgb="{color}"/>""")
                .Append("""<name val="Arial"/><family val="2"/></font>""");
        }

        sb.Append(CultureInfo.InvariantCulture, $"""</fonts><fills count="{fills.Count + 2}"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>""");
        foreach (var fill in fills)
        {
            sb.Append(CultureInfo.InvariantCulture, $"""<fill><patternFill patternType="solid"><fgColor rgb="{fill}"/><bgColor indexed="64"/></patternFill></fill>""");
        }

        sb.Append("""</fills><borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border><left style="thin"><color rgb="FF808080"/></left><right style="thin"><color rgb="FF808080"/></right><top style="thin"><color rgb="FF808080"/></top><bottom style="thin"><color rgb="FF808080"/></bottom><diagonal/></border></borders>""");
        sb.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        sb.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{_styles.Count}">""");
        foreach (var style in _styles)
        {
            var numFmt = style.NumberFormat is null ? 0 : style.NumberFormat == "0" ? 1 : _formats[style.NumberFormat];
            var font = fonts.IndexOf((style.Bold, style.FontSize, style.Color));
            var fill = style.Fill is null ? 0 : fills.IndexOf(style.Fill) + 2;
            sb.Append(CultureInfo.InvariantCulture,
                $"""<xf numFmtId="{numFmt}" fontId="{font}" fillId="{fill}" borderId="{(style.Border ? 1 : 0)}" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1">""");
            sb.Append("<alignment vertical=\"center\"")
                .Append(style.Align is null ? string.Empty : $" horizontal=\"{style.Align}\"")
                .Append(style.Wrap ? " wrapText=\"1\"" : string.Empty).Append("/></xf>");
        }

        return sb.Append("""</cellXfs><cellStyles count="1"><cellStyle name="Standard" xfId="0" builtinId="0"/></cellStyles></styleSheet>""").ToString();
    }

    internal static string Escape(string value) => SecurityElement.Escape(value) ?? string.Empty;

    /// <summary>Spaltenbuchstaben (1 = A).</summary>
    public static string Column(int index)
    {
        var name = string.Empty;
        while (index > 0)
        {
            var rest = (index - 1) % 26;
            name = (char)('A' + rest) + name;
            index = (index - rest - 1) / 26;
        }

        return name;
    }
}

internal sealed class XlsxSheet(string name, XlsxWriter writer)
{
    private readonly SortedDictionary<int, SortedDictionary<int, string>> _cells = [];
    private readonly List<string> _merges = [];
    private readonly Dictionary<int, double> _widths = [];
    private readonly Dictionary<int, double> _heights = [];

    public string Name { get; } = name;

    public void Width(int column, double width) => _widths[column] = width;

    public void Height(int row, double points) => _heights[row] = points;

    public void Merge(string range) => _merges.Add(range);

    public void Text(int row, int column, string? text, XlsxStyle? style = null)
    {
        var s = writer.StyleIndex(style ?? new XlsxStyle());
        Put(row, column, string.IsNullOrEmpty(text)
            ? $"""<c r="{Ref(row, column)}" s="{s}"/>"""
            : $"""<c r="{Ref(row, column)}" s="{s}" t="inlineStr"><is><t xml:space="preserve">{XlsxWriter.Escape(text)}</t></is></c>""");
    }

    public void Number(int row, int column, decimal? value, XlsxStyle? style = null)
    {
        var s = writer.StyleIndex(style ?? new XlsxStyle());
        Put(row, column, value is { } v
            ? $"""<c r="{Ref(row, column)}" s="{s}"><v>{v.ToString(CultureInfo.InvariantCulture)}</v></c>"""
            : $"""<c r="{Ref(row, column)}" s="{s}"/>""");
    }

    /// <summary>Formel (ohne „=“) mit dem Ergebnis, das EstrichONE berechnet hat (für Programme ohne Neuberechnung).</summary>
    public void Formula(int row, int column, string formula, decimal cached, XlsxStyle? style = null)
    {
        var s = writer.StyleIndex(style ?? new XlsxStyle());
        Put(row, column,
            $"""<c r="{Ref(row, column)}" s="{s}"><f>{XlsxWriter.Escape(formula)}</f><v>{cached.ToString(CultureInfo.InvariantCulture)}</v></c>""");
    }

    public static string Ref(int row, int column) => XlsxWriter.Column(column) + row.ToString(CultureInfo.InvariantCulture);

    private void Put(int row, int column, string xml)
    {
        if (!_cells.TryGetValue(row, out var cells))
        {
            cells = [];
            _cells[row] = cells;
        }

        cells[column] = xml;
    }

    internal string Xml()
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheetPr><pageSetUpPr fitToPage="1"/></sheetPr><sheetViews><sheetView workbookViewId="0" zoomScale="90"/></sheetViews><sheetFormatPr defaultRowHeight="13"/>""");
        if (_widths.Count > 0)
        {
            sb.Append("<cols>");
            foreach (var (column, width) in _widths.OrderBy(w => w.Key))
            {
                sb.Append(CultureInfo.InvariantCulture, $"""<col min="{column}" max="{column}" width="{width.ToString(CultureInfo.InvariantCulture)}" customWidth="1"/>""");
            }

            sb.Append("</cols>");
        }

        sb.Append("<sheetData>");
        foreach (var row in _cells.Keys.Union(_heights.Keys).OrderBy(r => r))
        {
            sb.Append(CultureInfo.InvariantCulture, $"""<row r="{row}" """);
            if (_heights.TryGetValue(row, out var height))
            {
                sb.Append(CultureInfo.InvariantCulture, $"""ht="{height.ToString(CultureInfo.InvariantCulture)}" customHeight="1" """);
            }

            sb.Append('>');
            if (_cells.TryGetValue(row, out var cells))
            {
                foreach (var cell in cells.Values)
                {
                    sb.Append(cell);
                }
            }

            sb.Append("</row>");
        }

        sb.Append("</sheetData>");
        if (_merges.Count > 0)
        {
            sb.Append(CultureInfo.InvariantCulture, $"""<mergeCells count="{_merges.Count}">""");
            foreach (var merge in _merges)
            {
                sb.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{merge}"/>""");
            }

            sb.Append("</mergeCells>");
        }

        return sb.Append("""<pageMargins left="0.4" right="0.4" top="0.5" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="landscape" fitToWidth="1" fitToHeight="0"/></worksheet>""").ToString();
    }
}

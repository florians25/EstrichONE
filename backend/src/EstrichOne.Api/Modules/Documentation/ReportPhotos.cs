using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>Ein Eintrag der Fotodokumentation: Bild oder Hinweis, dazu die Bildunterschrift.</summary>
public sealed record ReportPhoto(PdfImageResult Image, string Title, IReadOnlyList<string?> Lines);

/// <summary>
/// Fotos aus der Bauakte für PDF-Ausdrucke (Bauaktenbericht, Erstbegehung, Abnahme). Quelle in dieser Reihenfolge:
/// Vorschau-Variante <c>display</c> bzw. <c>large</c> (schon aufgerichtet), sonst das Original, auch wenn es auf den Storage
/// bzw. die Akte ins Archiv ausgelagert ist. HEIC ohne Decoder, Videos und ein nicht erreichbares Archiv erscheinen als Hinweisfeld.
/// </summary>
public sealed partial class ReportPhotos
{
    private readonly LocalFileStorage storage;
    private readonly OriginalFiles originals;
    private readonly ILogger<ReportPhotos> logger;

    internal ReportPhotos(LocalFileStorage storage, OriginalFiles originals, ILogger<ReportPhotos> logger)
    {
        this.storage = storage;
        this.originals = originals;
        this.logger = logger;
    }

    public const string VideoHint = "Video. Die Wiedergabe ist nur in der Bauakte möglich (Web oder App).";

    public const string ArchivedHint = "Foto liegt im Archiv, der Archivserver ist gerade nicht erreichbar. Bitte den Bericht später erneut erzeugen.";

    public async Task<PdfImageResult> LoadAsync(FileRecord file, CancellationToken cancellationToken)
    {
        if (file.Kind == FileKind.Video)
        {
            return PdfImageResult.Missing(VideoHint);
        }

        try
        {
            foreach (var variant in new[] { "display", "large" })
            {
                var path = storage.VariantPath(file.Id, variant);
                if (File.Exists(path))
                {
                    var prepared = PdfImages.PreparePhoto(await File.ReadAllBytesAsync(path, cancellationToken));
                    if (prepared.Image is not null)
                    {
                        return prepared;
                    }
                }
            }

            if (file.StorageKey is null)
            {
                return PdfImageResult.Missing(PdfImages.UnreadableHint);
            }

            string original;
            try
            {
                // Lokal, vom Storage oder (ausgelagerte Akte) vom Archivserver.
                (original, _) = await originals.LocateAsync(file, cancellationToken);
            }
            catch (OffloadUnavailableException exception)
            {
                LogUnavailable(logger, file.Id, exception.Message);
                return PdfImageResult.Missing("Foto liegt auf dem Storage, der gerade nicht erreichbar ist. Bitte später erneut drucken.");
            }
            catch (Exports.ArchiveUnavailableException exception)
            {
                LogUnavailable(logger, file.Id, exception.Message);
                return PdfImageResult.Missing(ArchivedHint);
            }

            var result = PdfImages.PreparePhoto(await File.ReadAllBytesAsync(original, cancellationToken));
            if (result.Image is null)
            {
                LogUnreadable(logger, file.Id, file.DetectedContentType ?? file.ContentType);
            }

            return result;
        }
        catch (IOException exception)
        {
            LogUnavailable(logger, file.Id, exception.Message);
            return PdfImageResult.Missing(PdfImages.UnreadableHint);
        }
    }

    /// <summary>Kleine Fassung für Miniaturen (z. B. Fotos im Bautagebuch): Vorschau <c>thumb</c>, sonst wie <see cref="LoadAsync"/>.</summary>
    public async Task<PdfImageResult> LoadThumbnailAsync(FileRecord file, CancellationToken cancellationToken)
    {
        if (file.Kind == FileKind.Photo)
        {
            try
            {
                var path = storage.VariantPath(file.Id, "thumb");
                if (File.Exists(path))
                {
                    var prepared = PdfImages.PreparePhoto(await File.ReadAllBytesAsync(path, cancellationToken));
                    if (prepared.Image is not null)
                    {
                        return prepared;
                    }
                }
            }
            catch (IOException exception)
            {
                LogUnavailable(logger, file.Id, exception.Message);
            }
        }

        return await LoadAsync(file, cancellationToken);
    }

    /// <summary>Videolänge als „m:ss“ bzw. „h:mm:ss“ (für Hinweise im PDF).</summary>
    public static string? Duration(int? seconds) => seconds is not > 0 ? null
        : seconds >= 3600 ? $"{seconds / 3600}:{seconds % 3600 / 60:00}:{seconds % 60:00}"
        : $"{seconds / 60}:{seconds % 60:00}";

    /// <summary>
    /// Fotoraster im ERP-Formularstil als Kasten des laufenden Blocks (<paramref name="sheet"/>, Titelleiste des Blocks darüber): 1 bis 3
    /// Spalten, durch Linien getrennt; je Fotozeile eine Bildzeile (Bilder unten bündig auf einer gemeinsamen Linie) und darunter die
    /// Bildunterschriften (Titel fett, Angaben darunter), die so über die ganze Reihe auf gleicher Höhe beginnen. Bild- und Unterschriftszeile
    /// bleiben zusammen; die Bildhöhe ist so begrenzt, dass zwei Reihen auf eine Seite passen. Nicht lesbare Fotos und Videos als Hinweisfeld.
    /// </summary>
    public static void AddGrid(PdfErpSheet sheet, int columns, IReadOnlyList<ReportPhoto> photos)
    {
        if (photos.Count == 0)
        {
            return;
        }

        columns = Math.Clamp(columns, 1, 3);
        const double padding = 0.2;
        var column = sheet.Width / columns;
        var inner = column - (2 * padding);
        var maxHeight = columns switch { 1 => 11.5, 2 => 8.0, _ => 5.4 };
        var (grid, top) = sheet.Begin([.. Enumerable.Range(0, columns).Select(_ => new PdfErp.Column(string.Empty, column))]);
        grid.LeftPadding = Unit.FromCentimeter(padding);
        grid.RightPadding = Unit.FromCentimeter(padding);
        for (var start = 0; start < photos.Count; start += columns)
        {
            var pictures = grid.AddRow();
            pictures.TopPadding = Unit.FromCentimeter(padding);
            pictures.BottomPadding = 0;
            pictures.VerticalAlignment = VerticalAlignment.Bottom;
            pictures.KeepWith = 1;
            PdfErp.FrameRow(pictures, columns, top && start == 0);
            if (start > 0)
            {
                pictures.Borders.Top.Width = PdfErp.Hair;
                pictures.Borders.Top.Color = PdfErp.Grid;
            }

            var captions = grid.AddRow();
            captions.TopPadding = Unit.FromPoint(4);
            captions.BottomPadding = Unit.FromCentimeter(padding);
            captions.VerticalAlignment = VerticalAlignment.Top;
            PdfErp.FrameRow(captions, columns);
            // Trennlinien nur zwischen belegten Spalten; eine angefangene letzte Reihe bleibt rechts offen.
            for (var c = 1; c < Math.Min(columns, photos.Count - start); c++)
            {
                foreach (var row in new[] { pictures, captions })
                {
                    row.Cells[c].Borders.Left.Width = PdfErp.Frame;
                    row.Cells[c].Borders.Left.Color = PdfErp.Ink;
                }
            }

            for (var index = start; index < Math.Min(start + columns, photos.Count); index++)
            {
                var at = index - start;
                var photo = photos[index];
                if (photo.Image.Image is { } image)
                {
                    // Einfacher Zeilenabstand: mit dem Faktor des Fließtexts stünde unter jedem Bild ein Leerraum von gut einem Zehntel der Bildhöhe.
                    var holder = pictures.Cells[at].AddParagraph();
                    holder.Format.SpaceBefore = 0;
                    holder.Format.SpaceAfter = 0;
                    holder.Format.LineSpacingRule = LineSpacingRule.Single;
                    PdfImages.Add(holder, image, inner, maxHeight);
                }
                else
                {
                    AddPlaceholder(pictures.Cells[at], inner, Math.Min(maxHeight, inner * 0.75), photo.Image.Hint ?? PdfImages.UnreadableHint);
                }

                var cell = captions.Cells[at];
                var title = cell.AddParagraph(photo.Title);
                title.Format.Font.Size = PdfErp.Body;
                title.Format.Font.Bold = true;
                title.Format.SpaceAfter = Unit.FromPoint(1);
                title.Format.LineSpacingRule = LineSpacingRule.Single;
                var lines = photo.Lines.OfType<string>().Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
                if (lines.Count > 0)
                {
                    var details = cell.AddParagraph();
                    details.Format.Font.Size = PdfErp.Small + 0.5;
                    details.Format.SpaceAfter = 0;
                    for (var i = 0; i < lines.Count; i++)
                    {
                        if (i > 0)
                        {
                            details.AddLineBreak();
                        }

                        details.AddText(PdfReport.Breakable(lines[i], inner));
                    }
                }
            }
        }

        var last = grid.Rows[grid.Rows.Count - 1];
        last.Borders.Bottom.Width = PdfErp.Frame;
        last.Borders.Bottom.Color = PdfErp.Ink;
    }

    /// <summary>Hellgraues Hinweisfeld in Bildgröße mit feinem Rahmen (MigraDoc kann keine Tabellen in Zellen, daher ein Textrahmen).</summary>
    private static void AddPlaceholder(Cell cell, double width, double height, string hint)
    {
        var frame = cell.AddTextFrame();
        frame.Width = Unit.FromCentimeter(width);
        frame.Height = Unit.FromCentimeter(height);
        frame.FillFormat.Color = PdfErp.Zebra;
        frame.LineFormat.Color = PdfErp.Grid;
        frame.LineFormat.Width = PdfErp.Hair;
        frame.MarginLeft = Unit.FromCentimeter(0.5);
        frame.MarginRight = Unit.FromCentimeter(0.5);
        frame.MarginTop = Unit.FromCentimeter(Math.Max(0.3, height / 2 - 0.7));
        frame.WrapFormat.Style = MigraDoc.DocumentObjectModel.Shapes.WrapStyle.TopBottom;
        var text = frame.AddParagraph(hint);
        text.Format.Alignment = ParagraphAlignment.Center;
        text.Format.Font.Size = PdfErp.Small + 0.5;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Foto {FileId} für das PDF nicht verfügbar: {Reason}")]
    private static partial void LogUnavailable(ILogger logger, Guid fileId, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Foto {FileId} ({ContentType}) für das PDF nicht lesbar.")]
    private static partial void LogUnreadable(ILogger logger, Guid fileId, string contentType);
}

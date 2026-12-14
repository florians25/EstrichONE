using System.Globalization;
using System.Text.Json;
using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using MigraDoc.DocumentObjectModel;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static EstrichOne.Api.Infrastructure.Pdf.PdfForm;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>
/// Bautagebuch-Bericht als PDF im Stil des Bauakte-Berichts (Briefkopf, Logo auf Seite 1): ein Tag, ein Zeitraum oder die ganze Bauakte,
/// mit wählbaren Elementen (z. B. nur Personal und Leistungen, mit oder ohne Fotos). Art „behinderungen“: Behinderungsprotokoll mit allen
/// Tagen, an denen Behinderungen oder Bedenken vermerkt sind, und Feldern zur Kenntnisnahme. Optional in der Bauakte abgelegt
/// (Protokolle / Bautagebuch, je Druck eine neue Fassung).
/// </summary>
internal static class DiaryReportEndpoints
{
    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/bauakten/{id:guid}/diary/report.pdf", CreateAsync).WithTags("Ausdrucke").WithName("DiaryReportPdf")
            .WithSummary("Bautagebuch-Bericht als PDF; from/to (ohne: ganze Bauakte), kind=tagebuch|behinderungen, parts (Standard: alle): "
                + "worktime,staff,equipment,work,values,text,hindrances,incidents,instructions,visitors,photos,signature,summary,deliveries,weather "
                + "(Materialeingang und Wetter kompakt am Ende); "
                + "pagePerDay, store (in der Bauakte ablegen)")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.BauaktenRead).RequireModule(AppModules.Diary);

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> CreateAsync(
        Guid id, DiaryReportBuilder builder, IBauakteAccess access, IGeneratedDocuments generated, ICurrentUser currentUser, EstrichOneDbContext db,
        CancellationToken cancellationToken, [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null, [FromQuery] string? kind = null,
        [FromQuery] string? parts = null, [FromQuery] bool pagePerDay = false, [FromQuery] bool store = false)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return TypedResults.Problem(statusCode: 404, title: "Bauakte nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "BAUAKTE_NOT_FOUND" });
        }

        var hindrances = string.Equals(kind, "behinderungen", StringComparison.OrdinalIgnoreCase);
        var selected = string.IsNullOrWhiteSpace(parts)
            ? DiaryReportBuilder.AllParts
            : parts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(DiaryReportBuilder.AllParts.Contains)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = await builder.BuildAsync(id, new DiaryReportOptions(from, to, hindrances, selected, pagePerDay), cancellationToken);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: 404, title: "Bauakte nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "BAUAKTE_NOT_FOUND" });
        }

        if (store)
        {
            await generated.StoreAsync(id, currentUser.UserId, result.Value.FileName, result.Value.Pdf, "protocol", "Bautagebuch",
                hindrances ? "Behinderungsprotokoll" : "Bautagebuch-Bericht", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.File(result.Value.Pdf, "application/pdf", result.Value.FileName);
    }
}

/// <param name="Hindrances">Behinderungsprotokoll statt Bautagebuch-Bericht.</param>
/// <param name="Parts">Gewählte Elemente (<see cref="DiaryReportBuilder.AllParts"/>).</param>
/// <param name="PagePerDay">Jeden Tag auf einer neuen Seite beginnen.</param>
internal sealed record DiaryReportOptions(DateOnly? From, DateOnly? To, bool Hindrances, IReadOnlySet<string> Parts, bool PagePerDay = false);

internal sealed class DiaryReportBuilder(
    EstrichOneDbContext db, IBauakteReportSource bauakten, IPdfBranding branding, ReportPhotos photoSource, ICurrentUser currentUser, IAuditLog audit,
    TimeProvider clock, IFormSchemas forms, IValueLists valueLists, ISystemSettings settings)
{
    public static readonly IReadOnlySet<string> AllParts = new HashSet<string>(
    [
        "worktime", "staff", "equipment", "work", "values", "text", "hindrances", "incidents", "instructions", "visitors",
        "photos", "signature", "summary", "deliveries", "weather",
    ], StringComparer.OrdinalIgnoreCase);

    /// <summary>Höchstzahl der Fotos je Tag im Bericht; weitere stehen als Hinweis darunter.</summary>
    internal const int PhotosPerDay = 12;

    public static readonly IReadOnlyDictionary<DiaryWeather, string> WeatherNames = new Dictionary<DiaryWeather, string>
    {
        [DiaryWeather.Sunny] = "sonnig", [DiaryWeather.Cloudy] = "bewölkt", [DiaryWeather.Rain] = "Regen", [DiaryWeather.Snow] = "Schnee",
        [DiaryWeather.Frost] = "Frost", [DiaryWeather.Wind] = "windig",
    };

    public static readonly IReadOnlyDictionary<DiaryPrecipitation, string> PrecipitationNames = new Dictionary<DiaryPrecipitation, string>
    {
        [DiaryPrecipitation.None] = "kein Niederschlag", [DiaryPrecipitation.Light] = "leichter Niederschlag",
        [DiaryPrecipitation.Moderate] = "mäßiger Niederschlag", [DiaryPrecipitation.Heavy] = "starker Niederschlag",
    };

    public static readonly IReadOnlyDictionary<DiaryWind, string> WindNames = new Dictionary<DiaryWind, string>
    {
        [DiaryWind.Calm] = "windstill", [DiaryWind.Light] = "schwacher Wind", [DiaryWind.Strong] = "starker Wind", [DiaryWind.Storm] = "Sturm",
    };

    public async Task<(byte[] Pdf, string FileName)?> BuildAsync(Guid bauakteId, DiaryReportOptions options, CancellationToken cancellationToken)
    {
        var info = await bauakten.GetAsync(bauakteId, cancellationToken);
        if (info is null)
        {
            return null;
        }

        var (from, to) = options.From is { } f && options.To is { } t && t < f ? (options.To, options.From) : (options.From, options.To);
        var entries = await db.Set<DiaryEntry>().AsNoTracking()
            .Where(d => d.BauakteId == bauakteId && (from == null || d.Day >= from) && (to == null || d.Day <= to))
            .OrderBy(d => d.Day).ThenBy(d => d.CreatedAt).ToListAsync(cancellationToken);
        if (options.Hindrances)
        {
            entries = [.. entries.Where(e => e.Hindrances is not null || e.Concerns is not null || e.HindranceNotice)];
        }

        var authorIds = entries.Select(e => e.AuthorUserId).Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => authorIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var company = await branding.GetAsync(cancellationToken);
        var title = options.Hindrances ? "Behinderungsprotokoll" : "Bautagebuch";
        var period = PeriodText(from, to, entries);
        var (document, section) = Create($"{title} {info.Number ?? string.Empty}: {info.Title}", title, company);
        DecorateSheet(section, company, title,
        [
            ("Bauvorhaben-Nr.", info.Number ?? "ohne Nummer"),
            (from is not null && from == to ? "Tag" : "Zeitraum", period),
            ("Erstellt am", PdfReport.Date(Today(clock))),
        ]);
        var width = Usable(section);
        PdfForm.Title(section, width, info.Title);

        var hours = entries.SelectMany(e => e.Staff).Sum(s => s.Hours ?? 0);
        var area = entries.SelectMany(e => e.Work).Sum(w => w.AreaSquareMeters ?? 0);
        var days = entries.Select(e => e.Day).Distinct().Count();
        AddFields(section, width,
        [
            new("Baustelle", Join("\n", info.Street, Join(" ", info.PostalCode, info.City))),
            new("Auftraggeber", info.Customer?.Name),
            new("Bauleitung", info.ResponsibleName),
            new("Umfang", options.Hindrances ? null : Join("\n", days == 1 ? "1 Tag" : $"{days} Tage",
                hours > 0 ? $"{Number(hours, hours % 1 == 0 ? 0 : 2)} Stunden Personal" : null,
                area > 0 ? $"{Number(area)} m² ausgeführt" : null)),
            new("Behinderungen", options.Hindrances ? null : entries.Count(e => e.Hindrances is not null || e.HindranceNotice) is var h and > 0
                ? $"an {(h == 1 ? "1 Tag" : $"{h} Tagen")} vermerkt" : null),
        ]);

        if (entries.Count == 0)
        {
            SectionHead(section, options.Hindrances ? "Behinderungen und Bedenken" : "Tagesberichte");
            Note(section, options.Hindrances ? "Im gewählten Zeitraum sind keine Behinderungen oder Bedenken vermerkt." : "Im gewählten Zeitraum gibt es keine Tagesberichte.");
        }
        else if (options.Hindrances)
        {
            RenderHindrances(section, width, entries, names, company);
        }
        else
        {
            var fields = (await forms.FieldsAsync(FormSchemaKeys.Bautagebuch, cancellationToken)).ToList();
            var lists = await valueLists.GetAllAsync(cancellationToken);
            var perRow = Math.Clamp((await settings.GetAsync(cancellationToken)).Pdf.PhotosPerRow, 2, 3);
            if (options.Parts.Contains("summary") && days > 1)
            {
                RenderSummary(section, entries, options.Parts.Contains("weather"));
            }

            var mediaIds = options.Parts.Contains("photos") ? entries.SelectMany(e => e.PhotoFileIds.Concat(e.VideoFileIds)).Distinct().ToList() : [];
            var media = mediaIds.Count == 0 ? new Dictionary<Guid, FileRecord>()
                : await db.Set<FileRecord>().AsNoTracking().Where(m => mediaIds.Contains(m.Id) && m.BauakteId == bauakteId).ToDictionaryAsync(m => m.Id, cancellationToken);
            var first = true;
            foreach (var day in entries.GroupBy(e => e.Day))
            {
                if (options.PagePerDay && !first)
                {
                    section.AddPageBreak();
                }

                var head = SectionHead(section, day.Key.ToString("dddd, dd.MM.yyyy", German));
                if (options.PagePerDay && !first)
                {
                    head.Format.SpaceBefore = 0;
                }

                first = false;
                var several = day.Count() > 1;
                foreach (var entry in day)
                {
                    if (several)
                    {
                        SubHead(section, $"Bericht von {names.GetValueOrDefault(entry.AuthorUserId) ?? "unbekannt"}");
                    }

                    await RenderEntryAsync(section, width, entry, options.Parts, fields, lists, media, perRow, several ? null : names.GetValueOrDefault(entry.AuthorUserId),
                        cancellationToken);
                }
            }
        }

        audit.Record("bauakte.diary_report_printed", currentUser.UserId, "bauakte", bauakteId.ToString(), new Dictionary<string, string?>
        {
            ["kind"] = options.Hindrances ? "behinderungen" : "tagebuch",
            ["from"] = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["to"] = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["parts"] = string.Join(",", options.Parts.Order(StringComparer.Ordinal)),
        });
        await db.SaveChangesAsync(cancellationToken);

        var span = from is not null && from == to ? from.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : from is not null || to is not null ? $"{from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "Beginn"} bis {to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "heute"}"
            : "gesamt";
        return (Render(document), SafeName($"{title} {info.Number ?? string.Empty} {span}".Replace("  ", " ", StringComparison.Ordinal)) + ".pdf");
    }

    /// <summary>Übersicht für Zeiträume: je Tag Personal, Fläche und ob Behinderungen vermerkt sind; das Wetter (falls gewählt) als letzte Spalte.</summary>
    private static void RenderSummary(Section section, IReadOnlyList<DiaryEntry> entries, bool weather)
    {
        SectionHead(section, "Übersicht");
        var table = weather
            ? AddPositions(section, new("Tag", 3.0), new("Personal", 2.0, true), new("Stunden", 1.9, true), new("Fläche", 2.4, true), new("Hinweise", 3.0),
                new("Wetter", 4.2))
            : AddPositions(section, new("Tag", 3.0), new("Personal", 2.0, true), new("Stunden", 1.9, true), new("Fläche", 2.4, true), new("Hinweise", 7.2));
        foreach (var day in entries.GroupBy(e => e.Day))
        {
            var list = day.ToList();
            var staff = list.SelectMany(e => e.Staff).Select(s => s.UserId?.ToString() ?? s.Name).Distinct().Count();
            var workers = staff > 0 ? staff : list.Max(e => e.WorkersPresent ?? 0);
            var hours = list.SelectMany(e => e.Staff).Sum(s => s.Hours ?? 0);
            var area = list.SelectMany(e => e.Work).Sum(w => w.AreaSquareMeters ?? 0);
            var notes = Join(", ", list.Any(e => e.Hindrances is not null || e.HindranceNotice) ? "Behinderung" : null,
                list.Any(e => e.Concerns is not null) ? "Bedenken" : null, list.Any(e => e.Instructions is not null) ? "Anordnung" : null);
            string?[] values = [day.Key.ToString("ddd dd.MM.yyyy", German), workers > 0 ? workers.ToString(German) : null,
                hours > 0 ? Number(hours, hours % 1 == 0 ? 0 : 2) : null, area > 0 ? $"{Number(area)} m²" : null, notes];
            AddPosition(table, weather ? [.. values, WeatherLine(list[0])] : values);
        }

        var totalHours = entries.SelectMany(e => e.Staff).Sum(s => s.Hours ?? 0);
        var totalArea = entries.SelectMany(e => e.Work).Sum(w => w.AreaSquareMeters ?? 0);
        string?[] sums = ["Summe", null, totalHours > 0 ? Number(totalHours, totalHours % 1 == 0 ? 0 : 2) : null, totalArea > 0 ? $"{Number(totalArea)} m²" : null, null];
        AddSum(table, weather ? [.. sums, null] : sums);
        Space(section, 2);
    }

    private async Task RenderEntryAsync(Section section, double width, DiaryEntry entry, IReadOnlySet<string> parts, IReadOnlyList<FormFieldInfo> fields,
        IReadOnlyDictionary<string, IReadOnlyList<ValueListEntry>> lists, IReadOnlyDictionary<Guid, FileRecord> media, int perRow, string? author,
        CancellationToken cancellationToken)
    {
        // Eckdaten des Tages im Feldraster.
        var facts = new List<Field>();
        if (parts.Contains("worktime"))
        {
            facts.Add(new("Arbeitszeit", entry.StartTime is { } s ? $"{s:HH\\:mm}{(entry.EndTime is { } e ? $" bis {e:HH\\:mm}" : string.Empty)} Uhr" : null));
            facts.Add(new("Kolonne", entry.Crew));
            if (entry.Staff.Count == 0 && entry.WorkersPresent is { } n)
            {
                facts.Add(new("Anwesend", n == 1 ? "1 Person" : $"{n} Personen"));
            }
        }

        facts.Add(new("Verfasser", author));
        AddFields(section, width, facts);

        if (parts.Contains("staff") && entry.Staff.Count > 0)
        {
            SubHead(section, "Personal vor Ort");
            var table = AddPositions(section, new("Name", 8.0), new("Funktion", 5.5), new("Stunden", 3.0, true));
            foreach (var s in entry.Staff)
            {
                AddPosition(table, s.Name, s.Role, s.Hours is { } h ? Number(h, h % 1 == 0 ? 0 : 2) : null);
            }

            var total = entry.Staff.Sum(s => s.Hours ?? 0);
            AddSum(table, entry.Staff.Count == 1 ? "1 Person" : $"{entry.Staff.Count} Personen", null, total > 0 ? Number(total, total % 1 == 0 ? 0 : 2) : null);
            Space(section, 2);
        }

        if (parts.Contains("equipment") && entry.Equipment.Count > 0)
        {
            SubHead(section, "Geräte und Fahrzeuge");
            section.AddParagraph(string.Join(", ", entry.Equipment)).Format.Font.Size = Body;
        }

        if (parts.Contains("work") && entry.Work.Count > 0)
        {
            SubHead(section, "Ausgeführte Leistungen");
            var table = AddPositions(section, new("Raum oder Fläche", 5.0), new("Estrich", 3.6), new("Dicke", 1.6, true), new("Fläche", 2.4, true), new("Bemerkung", 3.9));
            foreach (var w in entry.Work)
            {
                AddPosition(table, w.Room, w.ScreedType, w.ThicknessMm is { } t ? $"{t} mm" : null, w.AreaSquareMeters is { } a ? $"{Number(a)} m²" : null, w.Note);
            }

            var area = entry.Work.Sum(w => w.AreaSquareMeters ?? 0);
            AddSum(table, "Summe", null, null, area > 0 ? $"{Number(area)} m²" : null, null);
            Space(section, 2);
        }

        if (parts.Contains("values") && entry.Values.Count > 0)
        {
            var values = new List<Field>();
            foreach (var field in fields.Where(f => f.Type != "section" && entry.Values.ContainsKey(f.Key)))
            {
                values.Add(new(field.Label, ValueText(field, entry.Values[field.Key], lists, media)));
            }

            var known = fields.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var orphan in entry.Values.Where(v => !known.Contains(v.Key)))
            {
                values.Add(new(orphan.Key, ValueText(new FormFieldInfo(orphan.Key, orphan.Key, "text", null, null), orphan.Value, lists, media)));
            }

            if (Filled(values).Count > 0)
            {
                SubHead(section, "Baustellenwerte");
                AddFields(section, width, values);
            }
        }

        var texts = new List<Field>();
        if (parts.Contains("text") && entry.Text.Length > 0)
        {
            texts.Add(new("Tagesbericht", entry.Text));
        }

        if (parts.Contains("hindrances"))
        {
            texts.Add(new("Behinderungen", entry.Hindrances is null && !entry.HindranceNotice ? null
                : Join("\n", entry.Hindrances, entry.HindranceNotice ? "Behinderungsanzeige nach § 6 Abs. 1 VOB/B erforderlich bzw. erstattet." : null)));
            texts.Add(new("Bedenken", entry.Concerns));
        }

        if (parts.Contains("incidents"))
        {
            texts.Add(new("Besondere Vorkommnisse", entry.Incidents));
        }

        if (parts.Contains("instructions"))
        {
            texts.Add(new("Anordnungen des Auftraggebers", entry.Instructions));
        }

        if (parts.Contains("visitors"))
        {
            texts.Add(new("Besucher", entry.Visitors));
        }

        if (Filled(texts).Count > 0)
        {
            Space(section, 4);
            AddFields(section, width, texts, columns: 1);
        }

        if (parts.Contains("photos"))
        {
            await RenderMediaAsync(section, width, entry, media, perRow, cancellationToken);
        }

        // Materialeingang und Wetter haben geringe Priorität: kompakt am Ende des Tages.
        if (parts.Contains("deliveries") && entry.Deliveries.Count > 0)
        {
            var line = Note(section, $"Materialeingang: {string.Join("; ", entry.Deliveries.Select(DeliveryCompact))}");
            line.Format.SpaceBefore = Unit.FromPoint(4);
        }

        if (parts.Contains("weather") && WeatherCompact(entry) is { } weather)
        {
            var line = Note(section, $"Wetter: {weather}");
            line.Format.SpaceBefore = Unit.FromPoint(parts.Contains("deliveries") && entry.Deliveries.Count > 0 ? 0 : 4);
        }

        if (parts.Contains("signature") && entry.SignaturePng is { } png)
        {
            AddSignatures(section, 1.6, new PdfSignature("Bauleiter", $"{entry.SignedByName}, {PdfReport.DateTime(entry.SignedAt)}", Image: png));
        }
    }

    private async Task RenderMediaAsync(Section section, double width, DiaryEntry entry, IReadOnlyDictionary<Guid, FileRecord> media, int perRow,
        CancellationToken cancellationToken)
    {
        var photos = entry.PhotoFileIds.Select(media.GetValueOrDefault).OfType<FileRecord>().Where(f => f.Kind == FileKind.Photo).ToList();
        var stored = photos.Where(f => f.State == FileState.Stored).Take(PhotosPerDay).ToList();
        var videos = entry.VideoFileIds.Select(media.GetValueOrDefault).OfType<FileRecord>().Where(f => f.Kind == FileKind.Video).ToList();
        if (stored.Count == 0 && photos.Count == 0 && videos.Count == 0)
        {
            return;
        }

        SubHead(section, "Fotos und Videos");
        if (stored.Count > 0)
        {
            var list = new List<ReportPhoto>(stored.Count);
            for (var i = 0; i < stored.Count; i++)
            {
                var photo = stored[i];
                list.Add(new ReportPhoto(await photoSource.LoadAsync(photo, cancellationToken), $"Foto {i + 1}, {PdfReport.DateTime(photo.CapturedAt ?? photo.CreatedAt)}",
                    [photo.Caption is "Bautagebuch" ? null : photo.Caption]));
            }

            ReportPhotos.AddGrid(section, width, perRow, list);
        }

        var lines = new List<string>();
        if (photos.Count > stored.Count)
        {
            var rest = photos.Count - stored.Count;
            lines.Add(rest == 1 ? "1 weiteres Foto in der Bauakte" : $"{rest} weitere Fotos in der Bauakte");
        }

        lines.AddRange(videos.Select(v => $"Video: {v.OriginalName}{(ReportPhotos.Duration(v.DurationSeconds) is { } length ? $" (Länge {length})" : string.Empty)}"));
        if (lines.Count > 0)
        {
            var note = Note(section, string.Join("\n", lines));
            note.Format.SpaceBefore = Unit.FromPoint(4);
        }
    }

    /// <summary>Behinderungsprotokoll: je Tag Beschreibung, Bedenken und Kennzeichen; am Ende Felder zur Kenntnisnahme.</summary>
    private static void RenderHindrances(Section section, double width, IReadOnlyList<DiaryEntry> entries, IReadOnlyDictionary<Guid, string> names, PdfCompany company)
    {
        SectionHead(section, "Behinderungen und Bedenken");
        var table = AddPositions(section, new("Tag", 2.6), new("Behinderung bzw. Bedenken", 9.0), new("Anzeige", 2.2), new("Erfasst von", 2.7));
        foreach (var e in entries)
        {
            var text = Join("\n\n", e.Hindrances, e.Concerns is null ? null : $"Bedenken: {e.Concerns}", e.Instructions is null ? null : $"Anordnung des Auftraggebers: {e.Instructions}");
            var row = AddPosition(table, e.Day.ToString("ddd dd.MM.yyyy", German), text ?? "Behinderung vermerkt", e.HindranceNotice ? "erforderlich bzw. erstattet" : "nein",
                names.GetValueOrDefault(e.AuthorUserId));
            if (e.HindranceNotice)
            {
                row.Cells[2].Format.Font.Bold = true;
            }
        }

        Close(section, table);
        Space(section, 4);
        Note(section, "Behinderungen sind dem Auftraggeber nach § 6 Abs. 1 VOB/B unverzüglich schriftlich anzuzeigen. Bedenken nach § 4 Abs. 3 VOB/B "
            + "sind möglichst vor Beginn der Arbeiten schriftlich mitzuteilen. Dieses Protokoll dokumentiert die im Bautagebuch vermerkten Umstände.");
        AddSignatures(section, 1.6, new PdfSignature($"Für {company.Name}", "Ort, Datum, Unterschrift"),
            new PdfSignature("Auftraggeber (zur Kenntnis genommen)", "Ort, Datum, Unterschrift"));
    }

    /// <summary>Lieferung in Kurzform: Menge, Material, Lieferant und Lieferschein.</summary>
    internal static string DeliveryCompact(DiaryDelivery d) =>
        Join(", ", Join(" ", d.Quantity is { } q ? Quantity(q, d.Unit) : null, d.Material), d.Supplier, d.DeliveryNote is { } note ? $"Lieferschein {note}" : null)
        ?? d.Material;

    /// <summary>Wetter in einer Zeile: Wetterlage, Temperaturen, Niederschlag und Wind.</summary>
    internal static string? WeatherCompact(DiaryEntry e) =>
        Join(", ", WeatherLine(e), e.Precipitation is { } p ? PrecipitationNames[p] : null, e.Wind is { } w ? WindNames[w] : null);

    internal static string? WeatherLine(DiaryEntry e)
    {
        var temperatures = e.TemperatureCelsius is { } morning
            ? e.TemperatureNoonCelsius is { } noon ? $"morgens {morning} °C, mittags {noon} °C" : $"{morning} °C"
            : e.TemperatureNoonCelsius is { } only ? $"mittags {only} °C" : null;
        return Join(", ", e.Weather is { } w ? WeatherNames[w] : null, temperatures);
    }

    private static string? ValueText(FormFieldInfo field, JsonElement value, IReadOnlyDictionary<string, IReadOnlyList<ValueListEntry>> lists,
        IReadOnlyDictionary<Guid, FileRecord> media)
    {
        var unit = field.Unit is null ? string.Empty : $" {field.Unit}";
        return value.ValueKind switch
        {
            JsonValueKind.True => "ja",
            JsonValueKind.False => "nein",
            JsonValueKind.Number => $"{value.GetDecimal().ToString(field.Type == "integer" ? "0" : "#,##0.##", German)}{unit}",
            JsonValueKind.Array => value.GetArrayLength() switch { 0 => null, 1 => "1 Foto", var n => $"{n} Fotos" },
            JsonValueKind.String when field.Type == "date" && DateOnly.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var day) => PdfReport.Date(day),
            JsonValueKind.String when field.Type == "time" && value.GetString() is { Length: >= 5 } time => $"{time[..5]} Uhr",
            JsonValueKind.String when field.List is { } list && lists.TryGetValue(list, out var entries) =>
                entries.FirstOrDefault(e => e.Key == value.GetString())?.Label ?? value.GetString(),
            JsonValueKind.String => $"{value.GetString()}{unit}",
            _ => value.ToString(),
        };
    }

    private static string PeriodText(DateOnly? from, DateOnly? to, List<DiaryEntry> entries)
    {
        var start = from ?? (entries.Count > 0 ? entries[0].Day : null);
        var end = to ?? (entries.Count > 0 ? entries[^1].Day : null);
        return start is null && end is null ? "gesamte Bauakte" : start == end ? PdfReport.Date(start) : $"{PdfReport.Date(start)} bis {PdfReport.Date(end)}";
    }

    private static string? Join(string separator, params string?[] values)
    {
        var text = string.Join(separator, values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()));
        return text.Length == 0 ? null : text;
    }

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '"']).ToHashSet();
        return new string(value.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray()).Trim();
    }
}

using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Work.Exports;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>Ablauf der Abnahme: erfassen, Kundenlink, Freigabe, PDF ablegen, Bauakte ggf. abschließen.</summary>
public sealed class AcceptanceService(
    EstrichOneDbContext db,
    IAuditLog audit,
    IBauakteReportSource bauakten,
    IWorkReportSource work,
    IPdfBranding branding,
    IBauakteAutoStatus autoStatus,
    ISystemSettings settings,
    IMailService mail,
    FileService files,
    ReportPhotos photoSource,
    IOptions<EstrichOneOptions> options,
    TimeProvider clock,
    Notifications.Exports.INotifier notifier,
    Teams.Exports.ITeamsIntegration teams)
{
    private const string EntityType = "bauakte";

    /// <summary>Nach dem Anlegen: Verlauf; mit beiden Unterschriften sofort abschließen (PDF, ggf. Akte abschließen).</summary>
    public async Task RecordCreatedAsync(AcceptanceProtocol protocol, Guid actor, CancellationToken cancellationToken)
    {
        audit.Record("bauakte.acceptance_added", actor, EntityType, protocol.BauakteId.ToString(), new Dictionary<string, string?>
        {
            ["result"] = protocol.Result.ToString(), ["signed"] = protocol.IsSigned ? "true" : "false",
        });
        await db.SaveChangesAsync(cancellationToken);
        if (protocol.IsSigned)
        {
            await FinalizeAsync(protocol, actor, cancellationToken);
        }
    }

    /// <summary>Freigabelink für den Kunden; mit E-Mail-Adresse und eingerichtetem Konto wird er verschickt.</summary>
    public async Task<(string Url, DateTimeOffset ExpiresAt, bool Emailed)> IssueLinkAsync(AcceptanceProtocol protocol, string? email, string baseUrl,
        Guid actor, CancellationToken cancellationToken)
    {
        var days = (await settings.GetAsync(cancellationToken)).Bauakte.AcceptanceLinkDays;
        var expires = clock.GetUtcNow().AddDays(days);
        var token = protocol.IssueCustomerLink(expires, email);
        var url = $"{(PublicAddress.Portal(options.Value) ?? options.Value.PublicUrl?.ToString() ?? baseUrl).TrimEnd('/')}/abnahme/{token}";
        var emailed = false;
        if (!string.IsNullOrWhiteSpace(email))
        {
            var info = await bauakten.GetAsync(protocol.BauakteId, cancellationToken);
            var name = protocol.ClientName ?? info?.Customer?.Name ?? "Sehr geehrte Damen und Herren";
            var title = info is null ? "Ihr Bauvorhaben" : $"{info.Number} {info.Title}".Trim();
            var deadline = PdfReport.DateTime(expires);
            var values = new Dictionary<string, string?> { ["name"] = name, ["bauakte"] = title, ["link"] = url, ["frist"] = deadline };
            Guid? queued;
            try
            {
                queued = await mail.QueueTemplateAsync(MailTemplateKeys.AcceptanceCustomerApproval, email, values, $"bauakte:{protocol.BauakteId}", null, cancellationToken);
            }
            catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException)
            {
                // Vorlage noch nicht vorhanden: einfache Mail.
                queued = await mail.QueueAsync(new MailRequest(email, $"Abnahmeprotokoll zur Freigabe: {title}",
                    $"Guten Tag {name},\n\nbitte prüfen Sie das Abnahmeprotokoll für „{title}“ und geben Sie es frei:\n{url}\n\nDer Link ist gültig bis {deadline}.\n",
                    "acceptance", $"bauakte:{protocol.BauakteId}"), cancellationToken);
            }

            emailed = queued is not null;
        }

        audit.Record("bauakte.acceptance_link_sent", actor, EntityType, protocol.BauakteId.ToString(), new Dictionary<string, string?>
        {
            ["emailed"] = emailed ? "true" : "false", ["expires"] = expires.ToString("O"),
        });
        await db.SaveChangesAsync(cancellationToken);
        return (url, expires, emailed);
    }

    /// <summary>Entscheidung des Kunden über den Link (ohne Anmeldung). Mit Freigabe wird das Protokoll abgeschlossen.</summary>
    public async Task DecideAsync(AcceptanceProtocol protocol, bool approve, string name, string? comment, string? ip, byte[]? signature,
        CancellationToken cancellationToken)
    {
        protocol.Decide(approve, name, comment, ip, clock.GetUtcNow(), signature);
        audit.Record(approve ? "bauakte.acceptance_customer_approved" : "bauakte.acceptance_customer_rejected", null, EntityType,
            protocol.BauakteId.ToString(), new Dictionary<string, string?> { ["name"] = protocol.CustomerDecisionName, ["comment"] = protocol.CustomerComment, ["ip"] = ip });
        await db.SaveChangesAsync(cancellationToken);
        if (approve)
        {
            await FinalizeAsync(protocol, null, cancellationToken);
        }

        if (!approve)
        {
            teams.Publish(new Teams.Exports.TeamsEvent(protocol.BauakteId, Teams.Exports.TeamsEventKind.AcceptanceRejected,
                "Der Kunde hat die Abnahme über den Link abgelehnt.", Link: $"/bauakten/{protocol.BauakteId}"));
        }

        // Team der Bauakte: nur Ergebnis und Bauakte, nie Kommentar oder Name des Kunden.
        var info = await bauakten.GetAsync(protocol.BauakteId, cancellationToken);
        await notifier.NotifyAsync(await bauakten.TeamUserIdsAsync(protocol.BauakteId, cancellationToken),
            new Notifications.Exports.NotificationRequest(Notifications.Exports.NotificationCategory.Bauakte,
                approve ? "Abnahme unterschrieben" : "Abnahme abgelehnt",
                info is null ? null : $"{info.Number} {info.Title}".Trim(), $"/bauakten/{protocol.BauakteId}", "bauakte", protocol.BauakteId,
                approve ? Notifications.Exports.NotificationUrgency.Normal : Notifications.Exports.NotificationUrgency.High,
                Event: Notifications.Exports.NotificationEvents.AcceptanceSigned), cancellationToken);
    }

    /// <summary>PDF erzeugen, unter „Abnahmen“ ablegen und die Bauakte auf „Abgenommen“ setzen (Regel der automatischen Statuswechsel).</summary>
    public async Task FinalizeAsync(AcceptanceProtocol protocol, Guid? actor, CancellationToken cancellationToken)
    {
        var info = await bauakten.GetAsync(protocol.BauakteId, cancellationToken)
            ?? throw new InvalidOperationException("Bauakte nicht gefunden.");
        var rows = await work.ListAsync(protocol.BauakteId, cancellationToken);
        var pdf = await RenderAsync(protocol, info, rows, cancellationToken);
        var name = $"Abnahmeprotokoll {info.Number ?? info.Title} {protocol.PerformedAt.ToOffset(TimeSpan.FromHours(1)):yyyy-MM-dd}.pdf";
        var file = await files.StoreGeneratedAsync(protocol.BauakteId, protocol.PerformedByUserId, name.Replace('/', '-'), "application/pdf", pdf, "acceptance",
            null, $"Abnahme: {Result(protocol.Result)}", clock.GetUtcNow(), cancellationToken);
        protocol.Complete(file.Id);
        audit.Record("bauakte.file_added", actor, EntityType, protocol.BauakteId.ToString(), new Dictionary<string, string?> { ["kind"] = "Document" });
        audit.Record("bauakte.acceptance_completed", actor, EntityType, protocol.BauakteId.ToString(), new Dictionary<string, string?> { ["result"] = protocol.Result.ToString() });

        // Abnahme unterschrieben (auch mit Vorbehalt): Phase „Abgenommen“. Abschließen bleibt eine Handlung im Büro.
        if (protocol.Result is AcceptanceResult.Accepted or AcceptanceResult.AcceptedWithReservations)
        {
            await autoStatus.TryAdvanceAsync(protocol.BauakteId, BauakteAutoRule.Accepted,
                protocol.Result == AcceptanceResult.Accepted ? "Abnahme unterschrieben" : "Abnahme mit Vorbehalt unterschrieben", null, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        teams.Publish(new Teams.Exports.TeamsEvent(protocol.BauakteId, Teams.Exports.TeamsEventKind.AcceptanceSigned,
            $"Ergebnis: {Result(protocol.Result)}", Link: $"/bauakten/{protocol.BauakteId}"));
    }

    public static string Result(AcceptanceResult result) => result switch
    {
        AcceptanceResult.Accepted => "abgenommen",
        AcceptanceResult.AcceptedWithReservations => "abgenommen mit Vorbehalt",
        _ => "Abnahme verweigert",
    };

    /// <summary>Leerer Vordruck zum Ausfüllen von Hand (alle Räume, Ergebnis zum Ankreuzen).</summary>
    public async Task<byte[]?> RenderBlankAsync(Guid bauakteId, Guid userId, CancellationToken cancellationToken)
    {
        var info = await bauakten.GetAsync(bauakteId, cancellationToken);
        if (info is null)
        {
            return null;
        }

        var blank = AcceptanceProtocol.Create(Guid.Empty, bauakteId, userId, clock.GetUtcNow(), null, null, null, null, [], AcceptanceResult.Accepted,
            null, [], [], null, null, null, null);
        return await RenderAsync(blank, info, [], cancellationToken, blankForm: true);
    }

    private async Task<byte[]> RenderAsync(AcceptanceProtocol p, BauakteReportInfo info, IReadOnlyList<WorkReportRow> rows, CancellationToken cancellationToken,
        bool blankForm = false)
    {
        PdfReport.EnsureFonts();
        var company = await branding.GetAsync(cancellationToken);
        var (document, section) = PdfErp.Create("Abnahmeprotokoll", $"Abnahme {info.Number} {info.Title}", company);
        var width = PdfReport.Usable(section);
        var address = string.Join(", ", new[] { info.Street, string.Join(' ', new[] { info.PostalCode, info.City }.Where(v => !string.IsNullOrWhiteSpace(v))) }
            .Where(v => !string.IsNullOrWhiteSpace(v)));
        PdfErp.Head(section, company, "Abnahmeprotokoll",
        [
            // Auftragnehmer ist die Firma im Kopf links.
            new("Erstellt am", PdfReport.DateTime(clock.GetUtcNow())), new("Grundlage", "§ 12 VOB/B bzw. § 640 BGB"),
        ],
        [
            new("Abnahme am", blankForm ? "__________________" : PdfReport.DateTime(p.PerformedAt), Highlight: true),
        ],
        [new("Auftraggeber", info.Customer?.Name)], project: new(info.Number ?? "ohne Nummer", info.Title), barcode: info.Number);

        PdfErp.Fields(section, "Angaben zur Abnahme",
        [
            // Bauvorhaben, Auftraggeber und Auftragnehmer (Firma) stehen im Kopf; der Ort der Abnahme nur, wenn er von der Baustelle abweicht.
            new("Baustelle", string.IsNullOrEmpty(address) ? "nicht erfasst" : address),
            new("Ort der Abnahme", p.Location is { } location && location != address ? location : null),
            new("Für den Auftraggeber", p.ClientName ?? p.CustomerDecisionName),
            new("Für den Auftragnehmer", p.ContractorName is { } contractor && contractor != company.Name ? contractor : null),
        ], columns: 3, keepEmpty: blankForm);

        var rooms = info.Rooms.Where(r => p.RoomIds.Count == 0 || p.RoomIds.Contains(r.Id)).ToList();
        var scopeWidth = width;
        PdfErp.Column[] roomColumns = [new("Raum", 5.0), new("Geschoss", 2.6), new("Fläche", 2.4, ParagraphAlignment.Right), new("Estrich", scopeWidth - 10.0)];
        var scope = PdfErp.Box(section, "Abgenommene Leistung", [.. roomColumns.Select(c => c with { Title = string.Empty })]);
        var scopeRow = PdfErp.Note(scope, p.Scope ?? "Estricharbeiten gemäß Auftrag.");
        scopeRow.Cells[0].Elements.OfType<Paragraph>().First().Format.Font.Color = PdfReport.Text;
        scopeRow.Cells[0].Elements.OfType<Paragraph>().First().Format.Font.Bold = true;
        scopeRow.TopPadding = Unit.FromPoint(4);
        scopeRow.BottomPadding = Unit.FromPoint(4);
        if (rooms.Count > 0)
        {
            PdfErp.ColumnHead(scope, roomColumns);
        }

        foreach (var room in rooms)
        {
            PdfErp.Line(scope, room.Name, room.Floor ?? "", room.AreaSquareMeters is { } a ? $"{PdfReport.Number(a)} m²" : "",
                $"{room.ScreedType ?? "nicht angegeben"}{(room.ThicknessMillimeters is { } t ? $", {t} mm" : "")}{(room.UnderfloorHeating ? ", beheizt" : "")}");
        }

        if (rooms.Count > 0)
        {
            PdfErp.Total(scope, "Summe", "", $"{PdfReport.Number(rooms.Sum(r => r.AreaSquareMeters ?? 0))} m²", "");
        }

        PdfErp.Close(section, scope);

        var result = PdfErp.Box(section, "Ergebnis der Abnahme", new PdfErp.Column(string.Empty, width));
        var resultRow = PdfErp.Note(result, " ");
        var resultText = resultRow.Cells[0].Elements.OfType<Paragraph>().First();
        resultText.Elements.Clear();
        resultText.Format.Font.Color = PdfReport.Text;
        resultRow.TopPadding = Unit.FromPoint(4);
        resultRow.BottomPadding = Unit.FromPoint(4);
        if (blankForm)
        {
            foreach (var option in new[] { "abgenommen", "abgenommen mit Vorbehalt", "Abnahme verweigert" })
            {
                resultText.AddFormattedText("□", new Font { Size = 12 });
                resultText.AddText($" {option}          ");
            }
        }
        else
        {
            var chosen = resultText.AddFormattedText(Result(p.Result), TextFormat.Bold);
            chosen.Font.Size = 10.5;
        }

        PdfErp.Close(section, result);

        if (blankForm)
        {
            var lines = PdfErp.Box(section, "Mängel und Restarbeiten (mit Frist)", new PdfErp.Column("Beschreibung", width - 6.0), new PdfErp.Column("Frist", 3.0),
                new PdfErp.Column("Erledigt", 3.0));
            for (var i = 0; i < 6; i++)
            {
                var row = PdfErp.Line(lines, " ");
                row.Height = Unit.FromCentimeter(0.75);
                row.HeightRule = RowHeightRule.AtLeast;
            }

            PdfErp.Close(section, lines);
        }

        var defects = rows.Where(r => p.DefectWorkItemIds.Contains(r.Id)).ToList();
        if (defects.Count > 0)
        {
            var table = PdfErp.Box(section, "Mängel und Restarbeiten", new PdfErp.Column("Beschreibung", width - 6.2), new PdfErp.Column("Frist", 3.0),
                new PdfErp.Column("Stand", 3.2));
            foreach (var d in defects)
            {
                PdfErp.Line(table, d.Title, PdfReport.Date(d.DueDate), d.Status);
            }

            PdfErp.Close(section, table);
        }

        if (!string.IsNullOrWhiteSpace(p.Notes))
        {
            var notes = PdfErp.Box(section, "Notizen", new PdfErp.Column(string.Empty, width));
            PdfErp.Line(notes, p.Notes.Trim());
            PdfErp.Close(section, notes);
        }

        await AddPhotosAsync(section, width, p.PhotoFileIds, cancellationToken);

        PdfReport.AddSignatures(section, 2.4,
            new PdfSignature((p.ClientName ?? p.CustomerDecisionName) is { } client ? $"Auftraggeber: {client}" : "Auftraggeber", "Ort, Datum, Unterschrift", Image: p.ClientSignature,
                Note: p.ClientSignedAt is { } c ? $"unterschrieben {PdfReport.DateTime(c)}" : "nicht unterschrieben"),
            new PdfSignature($"Für {company.Name}, Auftragnehmer: {p.ContractorName ?? company.Name}", "Ort, Datum, Name, Unterschrift", Stamp: true,
                Image: p.ContractorSignature, Note: p.ContractorSignedAt is { } k ? $"unterschrieben {PdfReport.DateTime(k)}" : "nicht unterschrieben"));

        if (p.CustomerDecision is { } decision && p.CustomerDecidedAt is { } decidedAt)
        {
            PdfErp.Space(section, 8);
            var online = PdfErp.Box(section, "Freigabe durch den Auftraggeber (online)", new PdfErp.Column(string.Empty, width));
            PdfErp.Line(online, $"{(decision == CustomerDecision.Approved ? "Freigegeben" : "Abgelehnt")} von {p.CustomerDecisionName} am {PdfReport.DateTime(decidedAt)}"
                + (p.CustomerIp is null ? "" : $" (IP-Adresse {p.CustomerIp})") + (p.CustomerComment is null ? "." : $": „{p.CustomerComment}“"));
            PdfErp.Close(section, online);
        }

        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    private async Task AddPhotosAsync(Section section, double width, List<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return;
        }

        // Reihenfolge wie bei der Abnahme ausgewählt; Videos als Hinweisfeld, Fotos aufgerichtet und unverzerrt.
        var files = await db.Set<FileRecord>().AsNoTracking().Where(f => ids.Contains(f.Id) && f.State == FileState.Stored).ToListAsync(cancellationToken);
        var photos = ids.Select(id => files.FirstOrDefault(f => f.Id == id)).OfType<FileRecord>().Take(8).ToList();
        if (photos.Count == 0)
        {
            return;
        }

        var entries = new List<ReportPhoto>(photos.Count);
        for (var i = 0; i < photos.Count; i++)
        {
            var photo = photos[i];
            entries.Add(new ReportPhoto(await photoSource.LoadAsync(photo, cancellationToken),
                $"{(photo.Kind == FileKind.Video ? "Video" : "Foto")} {i + 1}, {PdfReport.DateTime(photo.CapturedAt ?? photo.CreatedAt)}", [photo.Caption]));
        }

        var sheet = new PdfErpSheet(section);
        sheet.Block("Fotos");
        ReportPhotos.AddGrid(sheet, 2, entries);
        sheet.End();
    }
}

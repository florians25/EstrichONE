using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Contacts;

public sealed record ContactResponse(
    Guid Id, ContactKind Kind, string Name, string? CustomerNumber, string? Street, string? PostalCode, string? City,
    string? Phone, string? Email, string? Notes, long Version,
    IReadOnlyList<ContactPhone> Phones, IReadOnlyList<ContactEmail> Emails, string? Salutation, string? Title,
    ContactAddress? BillingAddress, ContactAddress? DeliveryAddress, string? VatId, string? TaxNumber,
    ContactChannel? PreferredChannel, DateOnly? Birthday, string? Website,
    DateTimeOffset? ArchivedAt = null, DateTimeOffset? AnonymizedAt = null, bool LexwareSync = false, DateTimeOffset? LexwareGoneAt = null);

/// <summary>
/// Erweiterte Kundendaten im Anlegen/Ändern. Sendet ein Client keines dieser Felder (ältere App), bleiben sie
/// unverändert; <c>phone</c>/<c>email</c> ersetzen dann nur die erste Nummer bzw. Adresse.
/// </summary>
public interface IContactDetailsRequest
{
    IReadOnlyList<ContactPhone>? Phones { get; }
    IReadOnlyList<ContactEmail>? Emails { get; }
    string? Salutation { get; }
    string? Title { get; }
    ContactAddress? BillingAddress { get; }
    ContactAddress? DeliveryAddress { get; }
    string? VatId { get; }
    string? TaxNumber { get; }
    ContactChannel? PreferredChannel { get; }
    DateOnly? Birthday { get; }
    string? Website { get; }
}

public sealed record ContactPersonResponse(Guid Id, string Name, string? Function, string? Phone, string? Email);

public sealed record SaveContactRequest(
    [property: Required] Guid Id,
    ContactKind Kind,
    [property: Required, MaxLength(200)] string Name,
    [property: MaxLength(50)] string? CustomerNumber = null,
    [property: MaxLength(200)] string? Street = null,
    [property: MaxLength(10)] string? PostalCode = null,
    [property: MaxLength(100)] string? City = null,
    [property: MaxLength(50)] string? Phone = null,
    [property: MaxLength(320), EmailAddress] string? Email = null,
    [property: MaxLength(4000)] string? Notes = null,
    [property: MaxLength(10)] IReadOnlyList<ContactPhone>? Phones = null,
    [property: MaxLength(10)] IReadOnlyList<ContactEmail>? Emails = null,
    [property: MaxLength(30)] string? Salutation = null,
    [property: MaxLength(50)] string? Title = null,
    ContactAddress? BillingAddress = null,
    ContactAddress? DeliveryAddress = null,
    [property: MaxLength(30)] string? VatId = null,
    [property: MaxLength(30)] string? TaxNumber = null,
    ContactChannel? PreferredChannel = null,
    DateOnly? Birthday = null,
    [property: MaxLength(200)] string? Website = null,
    bool? LexwareSync = null,
    bool LexwareCreateAnyway = false,
    bool LexwareSkipCheck = false) : IContactDetailsRequest;

public sealed record UpdateContactRequest(
    long Version,
    ContactKind Kind,
    [property: Required, MaxLength(200)] string Name,
    [property: MaxLength(50)] string? CustomerNumber = null,
    [property: MaxLength(200)] string? Street = null,
    [property: MaxLength(10)] string? PostalCode = null,
    [property: MaxLength(100)] string? City = null,
    [property: MaxLength(50)] string? Phone = null,
    [property: MaxLength(320), EmailAddress] string? Email = null,
    [property: MaxLength(4000)] string? Notes = null,
    [property: MaxLength(10)] IReadOnlyList<ContactPhone>? Phones = null,
    [property: MaxLength(10)] IReadOnlyList<ContactEmail>? Emails = null,
    [property: MaxLength(30)] string? Salutation = null,
    [property: MaxLength(50)] string? Title = null,
    ContactAddress? BillingAddress = null,
    ContactAddress? DeliveryAddress = null,
    [property: MaxLength(30)] string? VatId = null,
    [property: MaxLength(30)] string? TaxNumber = null,
    ContactChannel? PreferredChannel = null,
    DateOnly? Birthday = null,
    [property: MaxLength(200)] string? Website = null,
    bool? LexwareSync = null) : IContactDetailsRequest;

internal static class ContactEndpoints
{
    private const long MaxImportBytes = 5 * 1024 * 1024;

    /// <summary>Kundenanlage abgelehnt: In Lexware Office gibt es bereits einen ähnlichen Kontakt (Treffer unter <c>candidates</c>).</summary>
    public const string LexwareCustomerExistsCode = "LEXWARE_CUSTOMER_EXISTS";

    /// <summary>Kundenanlage abgelehnt: Die Prüfung in Lexware Office war nicht möglich.</summary>
    public const string LexwareCheckUnavailableCode = "LEXWARE_CHECK_UNAVAILABLE";

    public static void Map(IEndpointRouteBuilder api)
    {
        var contacts = api.MapGroup("/contacts").WithTags("Kontakte");

        contacts.MapGet("/", SearchAsync).WithName("SearchContacts")
            .WithSummary("Kunden suchen (Name, Kundennummer, Ort, alle Telefonnummern und E-Mail-Adressen, Ansprechpartner); kind=company|person, sort=name|number|city|recent, status=active (Standard)|archived|all")
            .RequirePermission(Permissions.ContactsRead);

        contacts.MapGet("/{id:guid}", async (Guid id, EstrichOneDbContext db, CancellationToken ct) =>
                await db.Set<Contact>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct) is { } contact
                    ? Results.Ok(ToResponse(contact))
                    : Results.Problem(statusCode: 404, title: "Kontakt nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "CONTACT_NOT_FOUND" }))
            .WithName("GetContact").Produces<ContactResponse>().ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.ContactsRead);

        contacts.MapGet("/{id:guid}/persons", async (Guid id, EstrichOneDbContext db, CancellationToken ct) =>
                TypedResults.Ok(await db.Set<ContactPerson>().AsNoTracking().Where(p => p.ContactId == id).OrderBy(p => p.Name)
                    .Select(p => new ContactPersonResponse(p.Id, p.Name, p.Function, p.Phone, p.Email)).ToListAsync(ct)))
            .WithName("ListContactPersons").WithSummary("Ansprechpartner des Kunden")
            .RequirePermission(Permissions.ContactsRead);

        contacts.MapPost("/", CreateAsync).WithName("CreateContact")
            .WithSummary("Kontakt anlegen (idempotent über die ID). Mit Lexware Office prüft der Server vor dem Speichern, ob es den Kunden dort schon gibt: bei Treffern 409 LEXWARE_CUSTOMER_EXISTS mit candidates (anlegen nur mit lexwareCreateAnyway), ohne Antwort 409 LEXWARE_CHECK_UNAVAILABLE (anlegen nur mit lexwareSkipCheck)")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.ContactsEdit);

        contacts.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateContact")
            .WithSummary("Kontakt ändern; erfordert die zuletzt gelesene Version (version im Inhalt)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .RequirePermission(Permissions.ContactsEdit);

        ContactDuplicates.Map(contacts);
        ContactNumbers.Map(contacts);
        ContactPersons.Map(contacts);
        ContactLifecycle.Map(contacts);

        contacts.MapPost("/import", ImportAsync).WithName("ImportContacts")
            .WithSummary("CSV-Import (text/csv im Anfragekörper); mit dryRun=true nur prüfen")
            .Accepts<string>("text/csv")
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.ContactsEdit);
    }

    /// <summary>Höchstzahl Kunden je Abruf der Liste.</summary>
    internal const int MaxListLimit = 10000;

    /// <summary>
    /// Art aus der Abfrage (<c>company</c>, <c>person</c>, ohne Rücksicht auf Groß- und Kleinschreibung). Die Bindung eines
    /// Enum-Parameters durch ASP.NET Core unterscheidet Groß- und Kleinschreibung: <c>kind=company</c> aus dem Filter
    /// „Firmen“ wurde mit 400 abgewiesen. Deshalb wird der Wert hier selbst gelesen.
    /// </summary>
    internal static bool TryKind(string? value, out ContactKind? kind)
    {
        kind = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!int.TryParse(value, out _) && Enum.TryParse<ContactKind>(value.Trim(), ignoreCase: true, out var parsed))
        {
            kind = parsed;
            return true;
        }

        return false;
    }

    private static async Task<Results<Ok<List<ContactResponse>>, ProblemHttpResult>> SearchAsync(EstrichOneDbContext db, CancellationToken cancellationToken,
        [FromQuery] string? search = null, [FromQuery] int? limit = null, [FromQuery(Name = "kind")] string? kindText = null, [FromQuery] string? sort = null,
        [FromQuery] string? status = null)
    {
        if (!TryKind(kindText, out var kind))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Ungültige Art",
                detail: "Der Filter kind erlaubt nur company (Firmen) oder person (Privat).", extensions: new Dictionary<string, object?> { ["code"] = "INVALID_KIND" });
        }

        var query = db.Set<Contact>().AsNoTracking();
        // Archivierte Kunden erscheinen nur auf Wunsch (Filter „Archivierte anzeigen“), nie in Auswahllisten.
        query = status switch
        {
            "all" => query,
            "archived" => query.Where(c => c.ArchivedAt != null),
            _ => query.Where(c => c.ArchivedAt == null),
        };
        if (kind is { } k)
        {
            query = query.Where(c => c.Kind == k);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            var pattern = "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            // Telefonnummern ohne Leer-/Sonderzeichen vergleichen; E-Mail-Adressen und Ansprechpartner per SQL (jsonb, Tabelle).
            var digits = new string(text.Where(char.IsDigit).ToArray());
            var digitPattern = digits.Length >= 4 ? "%" + digits + "%" : null;
            var extra = await db.Database.SqlQuery<Guid>($"""
                SELECT c.id AS "Value" FROM contacts c
                WHERE c.deleted_at IS NULL AND (c.emails::text ILIKE {pattern}
                   OR ({digitPattern}::text IS NOT NULL AND regexp_replace(c.phones::text, '[^0-9]', '', 'g') LIKE {digitPattern})
                   OR c.street ILIKE {pattern} OR c.postal_code ILIKE {pattern}
                   OR EXISTS (SELECT 1 FROM contact_persons p WHERE p.contact_id = c.id
                      AND (p.name ILIKE {pattern} OR p.email ILIKE {pattern}
                           OR ({digitPattern}::text IS NOT NULL AND regexp_replace(coalesce(p.phone, ''), '[^0-9]', '', 'g') LIKE {digitPattern}))))
                LIMIT 500
                """).ToListAsync(cancellationToken);
            query = query.Where(c => EF.Functions.ILike(c.Name, pattern, "\\")
                || (c.CustomerNumber != null && EF.Functions.ILike(c.CustomerNumber, pattern, "\\"))
                || (c.City != null && EF.Functions.ILike(c.City, pattern, "\\"))
                || extra.Contains(c.Id));
        }

        query = sort switch
        {
            "number" => query.OrderBy(c => c.CustomerNumber == null).ThenBy(c => c.CustomerNumber).ThenBy(c => c.Name),
            "city" => query.OrderBy(c => c.City == null).ThenBy(c => c.City).ThenBy(c => c.Name),
            "recent" => query.OrderByDescending(c => c.UpdatedAt),
            _ => query.OrderBy(c => c.Name),
        };
        // Die Kundenliste im Web lädt den ganzen Bestand (auch nach einer Übernahme aus Lexware Office deutlich über 500 Kunden).
        var contacts = await query.Take(Math.Clamp(limit ?? 25, 1, MaxListLimit)).ToListAsync(cancellationToken);
        return TypedResults.Ok(contacts.Select(ToResponse).ToList());
    }

    private static async Task<Results<Created<ContactResponse>, Ok<ContactResponse>, ProblemHttpResult>> CreateAsync(
        SaveContactRequest request, EstrichOneDbContext db, ICustomerNumbers numbers, ICustomerSyncDefault syncDefault,
        [FromServices] IEnumerable<ICustomerCreationCheck> creationChecks, CancellationToken cancellationToken)
    {
        var existing = await db.Set<Contact>().IgnoreQueryFilters([QueryFilters.NotDeleted]).AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (existing is not null)
        {
            return existing.Name == request.Name.Trim() && existing.DeletedAt is null
                ? TypedResults.Ok(ToResponse(existing))
                : TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "ID bereits vergeben",
                    extensions: new Dictionary<string, object?> { ["code"] = "ID_CONFLICT" });
        }

        // Kundennummern kommen ausschließlich aus dem Nummernkreis (Ausnahme: Kunden-Import).
        if (NumberProblems.RejectManual(request.CustomerNumber, null) is { } manual)
        {
            return manual;
        }

        if (Invalid(request) is { } invalid)
        {
            return invalid;
        }

        var contact = Contact.Create(request.Id, request.Kind, request.Name);
        contact.Update(request.Kind, request.Name, null, request.Street, request.PostalCode, request.City,
            request.Phone, request.Email, request.Notes);
        ApplyDetails(contact, request);
        // Ohne Angabe (ältere Apps) gilt die Vorgabe aus den Lexware-Einstellungen.
        contact.SetLexwareSync(request.LexwareSync ?? await syncDefault.NewCustomersAsync(cancellationToken));
        // Vor dem Speichern: Gibt es den Kunden in Lexware Office schon? Geprüft wird hier auf dem Server mit den endgültigen
        // Angaben. Bei Treffern oder ohne Antwort wird nichts gespeichert, außer der Nutzer hat ausdrücklich bestätigt.
        if (!request.LexwareCreateAnyway)
        {
            foreach (var check in creationChecks)
            {
                var result = await check.CheckAsync(contact, cancellationToken);
                if (!result.Active)
                {
                    continue;
                }

                if (!result.Available && !request.LexwareSkipCheck)
                {
                    return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Prüfung in Lexware Office nicht möglich",
                        detail: "Die Prüfung in Lexware Office ist derzeit nicht möglich. Lexware Office antwortet nicht. Der Kunde wurde nicht angelegt.",
                        extensions: new Dictionary<string, object?> { ["code"] = LexwareCheckUnavailableCode });
                }

                if (result.Candidates.Count > 0)
                {
                    return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Kunde in Lexware Office vorhanden",
                        detail: "Achtung: Dieser Kunde ist bereits in Lexware Office vorhanden. Der Kunde wurde nicht angelegt. "
                            + "Übernehmen Sie ihn aus Lexware Office oder legen Sie ihn bewusst neu an.",
                        extensions: new Dictionary<string, object?>
                        {
                            ["code"] = LexwareCustomerExistsCode, ["candidates"] = result.Candidates, ["canImport"] = result.CanImport,
                        });
                }
            }
        }

        // Der Server vergibt die nächste Nummer aus dem Kunden-Nummernkreis.
        try
        {
            await numbers.AssignIfMissingAsync(contact, cancellationToken);
        }
        catch (CustomerNumbersExhaustedException exhausted)
        {
            return exhausted.ToProblem();
        }

        db.Add(contact);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: "23505" } unique
            && unique.ConstraintName?.Contains("customer_number", StringComparison.Ordinal) == true)
        {
            // Gleichzeitig dieselbe Nummer vergeben (z. B. parallel zum Import; eindeutiger Index).
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Kundennummer bereits vergeben",
                extensions: new Dictionary<string, object?> { ["code"] = "CUSTOMER_NUMBER_TAKEN" });
        }

        return TypedResults.Created($"/api/v1/contacts/{contact.Id}", ToResponse(contact));
    }

    private static async Task<Results<Ok<ContactResponse>, ProblemHttpResult>> UpdateAsync(
        Guid id, UpdateContactRequest request, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var contact = await db.Set<Contact>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contact is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Kontakt nicht gefunden",
                extensions: new Dictionary<string, object?> { ["code"] = "CONTACT_NOT_FOUND" });
        }

        if (contact.Version != request.Version)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Zwischenzeitlich geändert",
                detail: "Der Kontakt wurde inzwischen geändert. Bitte neu laden.", extensions: new Dictionary<string, object?> { ["code"] = "VERSION_CONFLICT" });
        }

        // Leer oder unverändert gesendet: vergebene Nummer bleibt erhalten; eine andere Nummer wird abgelehnt.
        if (NumberProblems.RejectManual(request.CustomerNumber, contact.CustomerNumber) is { } manual)
        {
            return manual;
        }

        var number = contact.CustomerNumber;

        if (Invalid(request) is { } invalid)
        {
            return invalid;
        }

        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        contact.Update(request.Kind, request.Name, number, Clean(request.Street), Clean(request.PostalCode), Clean(request.City),
            Clean(request.Phone), Clean(request.Email), Clean(request.Notes));
        ApplyDetails(contact, request);
        if (request.LexwareSync is { } lexwareSync)
        {
            contact.SetLexwareSync(lexwareSync);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToResponse(contact));
    }

    private static async Task<Results<Ok<ContactImportResult>, ProblemHttpResult>> ImportAsync(
        HttpRequest request, ContactImport import, CancellationToken cancellationToken, [FromQuery] bool dryRun = true)
    {
        if (request.ContentLength > MaxImportBytes)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Datei zu groß",
                detail: "Höchstens 5 MB je Import.", extensions: new Dictionary<string, object?> { ["code"] = "FILE_TOO_LARGE" });
        }

        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length > MaxImportBytes)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Datei zu groß",
                extensions: new Dictionary<string, object?> { ["code"] = "FILE_TOO_LARGE" });
        }

        try
        {
            return TypedResults.Ok(await import.ImportAsync(buffer.ToArray(), dryRun, cancellationToken));
        }
        catch (CustomerNumbersExhaustedException exhausted)
        {
            return exhausted.ToProblem();
        }
    }

    internal static ContactResponse ToResponse(Contact c) => new(c.Id, c.Kind, c.Name, c.CustomerNumber, c.Street, c.PostalCode,
        c.City, c.Phone, c.Email, c.Notes, c.Version, c.Phones, c.Emails, c.Salutation, c.Title, c.BillingAddress, c.DeliveryAddress,
        c.VatId, c.TaxNumber, c.PreferredChannel, c.Birthday, c.Website, c.ArchivedAt, c.AnonymizedAt, c.LexwareSync, c.LexwareGoneAt);

    private static bool HasDetails(IContactDetailsRequest r) =>
        r.Phones is not null || r.Emails is not null || r.Salutation is not null || r.Title is not null || r.BillingAddress is not null
        || r.DeliveryAddress is not null || r.VatId is not null || r.TaxNumber is not null || r.PreferredChannel is not null
        || r.Birthday is not null || r.Website is not null;

    internal static void ApplyDetails(Contact contact, IContactDetailsRequest r)
    {
        if (!HasDetails(r))
        {
            return;
        }

        contact.UpdateDetails(new ContactDetails(r.Phones ?? contact.Phones, r.Emails ?? contact.Emails, r.Salutation, r.Title, r.BillingAddress,
            r.DeliveryAddress, r.VatId, r.TaxNumber, r.PreferredChannel, r.Birthday, r.Website));
    }

    private static ProblemHttpResult? Invalid(IContactDetailsRequest r)
    {
        static bool TooLong(string? v, int max) => v is not null && v.Trim().Length > max;
        static bool BadAddress(ContactAddress? a) => a is not null && (TooLong(a.Name, 200) || TooLong(a.Street, 200) || TooLong(a.PostalCode, 10) || TooLong(a.City, 100));
        var problem = (r.Phones ?? []).Any(p => TooLong(p.Number, 50) || TooLong(p.Label, 50)) ? "Telefonnummern höchstens 50 Zeichen, Bezeichnung höchstens 50."
            : (r.Emails ?? []).Any(e => TooLong(e.Address, 320) || TooLong(e.Label, 50)
                || (!string.IsNullOrWhiteSpace(e.Address) && !System.Text.RegularExpressions.Regex.IsMatch(e.Address.Trim(), @"^[^\s@]+@[^\s@]+\.[^\s@]+$")))
                ? "Bitte gültige E-Mail-Adressen angeben."
            : BadAddress(r.BillingAddress) || BadAddress(r.DeliveryAddress) ? "Die abweichende Anschrift ist zu lang."
            : r.Birthday is { } b && (b > DateOnly.FromDateTime(DateTime.Today) || b.Year < 1900) ? "Bitte ein gültiges Geburtsdatum angeben."
            : null;
        return problem is null ? null : TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Ungültige Angaben",
            detail: problem, extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_FAILED" });
    }
}

using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Confirmations;

/// <summary>Was der Empfänger über den Link sieht: nur dieses eine Dokument und die Angaben zur Anfrage.</summary>
/// <param name="RecipientEmail">Adresse der Anfrage, teilweise unkenntlich (z. B. k***@example.org).</param>
/// <param name="Contact">Anschrift, Telefon und E-Mail des Betriebs für Rückfragen.</param>
/// <param name="CodeActive">Ein Code wurde gesendet und ist noch gültig.</param>
public sealed record PublicConfirmationView(
    string CompanyName, bool HasCompanyLogo, string? BauakteNumber, string BauakteTitle, string DocumentName, long DocumentSize, string DocumentSha256,
    string? RecipientName, string RecipientEmail, string? Message, string? RequestedByName, DateTimeOffset RequestedAt, DateTimeOffset ExpiresAt,
    bool RequireCode, bool CodeActive, CompanyInfo? Contact = null);

/// <param name="Confirm">true = bestätigen, false = ablehnen bzw. Rückfrage (dann ist <paramref name="Comment"/> Pflicht).</param>
/// <param name="Accepted">Kästchen „Ich habe das Dokument gelesen und bestätige es“ (Pflicht beim Bestätigen).</param>
/// <param name="Code">6-stelliger Code aus der E-Mail, wenn die Anfrage ihn verlangt (nur beim Bestätigen).</param>
public sealed record PublicConfirmationDecision(
    bool Confirm,
    bool Accepted,
    [property: Required, MaxLength(ConfirmationRequest.MaxNameLength)] string Name,
    [property: MaxLength(ConfirmationRequest.MaxMessageLength)] string? Comment = null,
    [property: MaxLength(12)] string? Code = null);

public sealed record PublicConfirmationResult(ConfirmationState State, DateTimeOffset DecidedAt, string Name, string DocumentName, string CompanyName);

public sealed record PublicConfirmationCode(string SentTo, DateTimeOffset ExpiresAt);

/// <summary>
/// Öffentliche Endpunkte hinter dem Link aus der E-Mail (ohne Anmeldung). Strikt: Nur ein Link, der genau zu einer offenen, nicht
/// abgelaufenen Anfrage mit unverändertem Dokument passt, wird angenommen. Alles andere ergibt dieselbe allgemeine Antwort
/// (404 LINK_INVALID) ohne Daten und wird protokolliert. Grenze je Adresse über die Richtlinie <see cref="RateLimitPolicy"/>.
/// </summary>
internal static class PublicConfirmationEndpoints
{
    public const string RateLimitPolicy = "confirmation-public";
    public const string InvalidCode = "LINK_INVALID";
    public const string InvalidMessage =
        "Dieser Link ist nicht gültig. Er ist abgelaufen, wurde bereits verwendet oder widerrufen, oder das Dokument hat sich geändert. "
        + "Bitte wenden Sie sich an den Absender der E-Mail.";

    public static void Map(IEndpointRouteBuilder api)
    {
        var open = api.MapGroup("/public/confirmations/{token}").WithTags("Bestätigungen (öffentlich)").AllowAnonymous()
            .RequireModule(AppModules.Confirmations).RequireRateLimiting(RateLimitPolicy)
            .AddEndpointFilter(async (context, next) =>
            {
                // Antworten mit Daten aus dem Link nie zwischenspeichern (Proxy, Browser-Verlauf).
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                context.HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
                return await next(context);
            });
        open.MapGet("/", ViewAsync).WithName("GetPublicConfirmation").WithSummary("Anfrage hinter dem Link (ohne Anmeldung)")
            .ProducesProblem(StatusCodes.Status404NotFound);
        open.MapGet("/document", DocumentAsync).WithName("GetPublicConfirmationDocument")
            .WithSummary("Das zu bestätigende Dokument, genau in der Fassung mit der gespeicherten Prüfsumme (download = true als Anhang)")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf").ProducesProblem(StatusCodes.Status404NotFound);
        open.MapPost("/code", CodeAsync).WithName("SendPublicConfirmationCode")
            .WithSummary("Bestätigungscode an die Adresse der Anfrage senden (nur wenn die Anfrage ihn verlangt)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        open.MapPost("/decision", DecideAsync).WithName("DecidePublicConfirmation")
            .WithSummary("Bestätigen oder ablehnen (nur einmal möglich)").ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).ProducesValidationProblem();
    }

    private static ConfirmationClient Client(HttpContext http) =>
        new(http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null);

    private static ProblemHttpResult Invalid() => ConfirmationEndpoints.Problem(StatusCodes.Status404NotFound, InvalidCode, InvalidMessage);

    internal static string Mask(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at <= 0 ? "***" : $"{email[0]}***{email[at..]}";
    }

    private static async Task<Results<Ok<PublicConfirmationView>, ProblemHttpResult>> ViewAsync(
        string token, ConfirmationService service, EstrichOneDbContext db, IBauakteReportSource bauakten, ICompanyProfiles companies, IPdfBranding branding,
        TimeProvider clock, HttpContext http, CancellationToken cancellationToken)
    {
        try
        {
            var active = await service.ResolveAsync(token, Client(http), "view", cancellationToken);
            if (active is null)
            {
                return Invalid();
            }

            var r = active.Request;
            await service.RecordAsync(r, ConfirmationEventKinds.Opened, Client(http), cancellationToken);
            var info = await bauakten.GetAsync(r.BauakteId, cancellationToken);
            var sender = await db.Set<User>().AsNoTracking().Where(u => u.Id == r.RequestedByUserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
            var now = clock.GetUtcNow();
            return TypedResults.Ok(new PublicConfirmationView(await companies.GetDisplayNameAsync(cancellationToken), await branding.HasLogoAsync(cancellationToken),
                info?.Number, info?.Title ?? "Bauvorhaben", r.DocumentName, r.DocumentSize, r.DocumentSha256, r.RecipientName, Mask(r.RecipientEmail), r.Message,
                sender, r.RequestedAt, r.ExpiresAt, r.RequireCode, r.CodeHash is not null && r.CodeExpiresAt > now,
                await companies.GetProfileAsync(cancellationToken)));
        }
        catch (ConfirmationException exception)
        {
            return ConfirmationEndpoints.Problem(exception.Status, exception.Code, exception.Message);
        }
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> DocumentAsync(
        string token, bool? download, ConfirmationService service, HttpContext http, CancellationToken cancellationToken)
    {
        try
        {
            var active = await service.ResolveAsync(token, Client(http), "document", cancellationToken);
            if (active is null)
            {
                return Invalid();
            }

            await service.RecordAsync(active.Request, ConfirmationEventKinds.DocumentViewed, Client(http), cancellationToken);
            if (download != true)
            {
                // Vorschau im Rahmen der Bestätigungsseite (gleiche Herkunft); sonst bleibt die Antwort unrahmbar.
                http.Items[Infrastructure.Http.SecurityHeadersMiddleware.AllowSameOriginFramingKey] = true;
            }

            // Genau die geprüften Bytes; Anzeige im eigenen Fenster bzw. als Download.
            return TypedResults.File(active.Document.Content, "application/pdf", download == true ? active.Request.DocumentName : null);
        }
        catch (ConfirmationException exception)
        {
            return ConfirmationEndpoints.Problem(exception.Status, exception.Code, exception.Message);
        }
    }

    private static async Task<Results<Ok<PublicConfirmationCode>, ProblemHttpResult>> CodeAsync(
        string token, ConfirmationService service, HttpContext http, CancellationToken cancellationToken)
    {
        try
        {
            var active = await service.ResolveAsync(token, Client(http), "code", cancellationToken);
            if (active is null)
            {
                return Invalid();
            }

            var expires = await service.SendCodeAsync(active.Request, Client(http), cancellationToken);
            return TypedResults.Ok(new PublicConfirmationCode(Mask(active.Request.RecipientEmail), expires));
        }
        catch (ConfirmationException exception)
        {
            return ConfirmationEndpoints.Problem(exception.Status, exception.Code, exception.Message);
        }
    }

    private static async Task<Results<Ok<PublicConfirmationResult>, ProblemHttpResult>> DecideAsync(
        string token, PublicConfirmationDecision decision, ConfirmationService service, ICompanyProfiles companies, HttpContext http,
        CancellationToken cancellationToken)
    {
        try
        {
            var active = await service.ResolveAsync(token, Client(http), decision.Confirm ? "confirm" : "reject", cancellationToken);
            if (active is null)
            {
                return Invalid();
            }

            await service.DecideAsync(active, decision.Confirm, decision.Accepted, decision.Name, decision.Comment, decision.Code, Client(http), cancellationToken);
            var r = active.Request;
            return TypedResults.Ok(new PublicConfirmationResult(decision.Confirm ? ConfirmationState.Confirmed : ConfirmationState.Rejected, r.DecidedAt!.Value,
                r.DecisionName!, r.DocumentName, await companies.GetDisplayNameAsync(cancellationToken)));
        }
        catch (ConfirmationException exception)
        {
            return ConfirmationEndpoints.Problem(exception.Status, exception.Code, exception.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Zweite Antwort zur selben Zeit: nur eine zählt.
            return Invalid();
        }
    }
}

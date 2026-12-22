using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Mail;

public sealed record OutboxEntry(Guid Id, string To, string Subject, string? Category, CustomerMailState State, bool Automatic, bool CanRetry, DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt, string? Error, string? Attachments, Guid? BauakteId, string? Bauakte, Guid? ContactId, string? Customer, string? SenderName);

public sealed record OutboxPage(IReadOnlyList<OutboxEntry> Items, int Total, int Page, int PageSize, int Open, int Failed);

/// <summary>Postausgang: alle E-Mails an Kunden und Beteiligte aus Bauakten, Kundenseiten, Rundschreiben und Automatik an einer Stelle.</summary>
internal static class CustomerOutboxEndpoints
{
    private const int PageSize = 50;

    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/customer-outbox").WithTags("Kundenmailings").RequireModule(AppModules.Mailings).RequirePermission(Permissions.MailingsManage);
        group.MapGet("/", ListAsync).WithName("ListCustomerOutbox").WithSummary("Postausgang der Kundenmails, neueste zuerst");
        group.MapPost("/{id:guid}/retry", RetryAsync).WithName("RetryCustomerMail").WithSummary("Fehlgeschlagene E-Mail erneut senden").ProducesProblem(404).ProducesProblem(422);
    }

    /// <summary>Nur E-Mails an Kunden und Beteiligte; interne Mails (Passwörter, Benachrichtigungen) bleiben im Versandprotokoll des Systems.</summary>
    private static IQueryable<MailLogEntry> Customers(EstrichOneDbContext db) =>
        db.Set<MailLogEntry>().Where(m => m.BauakteId != null || m.ContactId != null || (m.Category != null && m.Category.StartsWith("customer.")));

    private static async Task<Ok<OutboxPage>> ListAsync(EstrichOneDbContext db, CancellationToken cancellationToken, CustomerMailState? state = null, string? category = null,
        string? search = null, int page = 1)
    {
        var all = Customers(db).AsNoTracking();
        var open = await all.CountAsync(m => m.Status == MailStatus.Queued, cancellationToken);
        var failed = await all.CountAsync(m => m.Status == MailStatus.Failed, cancellationToken);
        var query = all;
        if (state is { } wanted)
        {
            var status = wanted switch
            {
                CustomerMailState.Queued => MailStatus.Queued, CustomerMailState.Sent => MailStatus.Sent, CustomerMailState.Failed => MailStatus.Failed, _ => MailStatus.Skipped,
            };
            query = query.Where(m => m.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(m => m.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            query = query.Where(m => EF.Functions.ILike(m.To, pattern) || EF.Functions.ILike(m.Subject, pattern)
                || db.Set<Contact>().Any(c => c.Id == m.ContactId && EF.Functions.ILike(c.Name, pattern))
                || db.Set<Bauakte>().Any(b => b.Id == m.BauakteId && (EF.Functions.ILike(b.Title, pattern) || (b.Number != null && EF.Functions.ILike(b.Number, pattern)))));
        }

        page = Math.Clamp(page, 1, 10_000);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(m => new
            {
                m.Id, m.To, m.Subject, m.Category, m.Status, m.AutomaticType, HasBody = m.Body != "", m.CreatedAt, m.SentAt, m.Error, m.AttachmentNames, m.BauakteId, m.ContactId,
                Bauakte = db.Set<Bauakte>().Where(b => b.Id == m.BauakteId).Select(b => b.Number + " " + b.Title).FirstOrDefault(),
                Customer = db.Set<Contact>().Where(c => c.Id == m.ContactId).Select(c => c.Name).FirstOrDefault(),
                Sender = db.Set<User>().Where(u => u.Id == m.SenderUserId).Select(u => u.DisplayName).FirstOrDefault(),
            }).ToListAsync(cancellationToken);
        return TypedResults.Ok(new OutboxPage(rows.Select(m => new OutboxEntry(m.Id, m.To, m.Subject, m.Category, CustomerMailSender.State(m.Status), m.AutomaticType is not null,
            m.Status == MailStatus.Failed && m.HasBody, m.CreatedAt, m.SentAt, m.Error, m.AttachmentNames, m.BauakteId, m.Bauakte?.Trim(), m.ContactId, m.Customer, m.Sender)).ToList(),
            total, page, PageSize, open, failed));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RetryAsync(Guid id, EstrichOneDbContext db, TimeProvider clock, MailSignal signal, CancellationToken cancellationToken)
    {
        var entry = await Customers(db).SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (entry is null)
        {
            return TypedResults.Problem(statusCode: 404, title: "Die E-Mail gibt es nicht.", extensions: new Dictionary<string, object?> { ["code"] = "MAIL_NOT_FOUND" });
        }

        if (entry.Status != MailStatus.Failed || entry.Body.Length == 0)
        {
            return TypedResults.Problem(statusCode: 422, title: "Nur fehlgeschlagene E-Mails lassen sich erneut senden.",
                extensions: new Dictionary<string, object?> { ["code"] = "MAIL_NOT_RETRYABLE" });
        }

        entry.Retry(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return TypedResults.NoContent();
    }
}

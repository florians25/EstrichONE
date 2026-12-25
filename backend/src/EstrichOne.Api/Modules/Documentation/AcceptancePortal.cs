using System.Globalization;
using System.Security.Cryptography;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.CustomerAccess.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>
/// Kurzlebiger, signierter Zugang vom Kundenportal zur Freigabe eines Abnahmeprotokolls. Er gilt nur, solange der vom Büro erstellte
/// Freigabelink gilt, und ersetzt ihn nicht: Der versendete Link bleibt nutzbar.
/// </summary>
internal sealed class AcceptancePortalLinks(IDataProtectionProvider protection, TimeProvider clock)
{
    private const string Prefix = "portal-";
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    private IDataProtector Protector => protection.CreateProtector("EstrichOne.Acceptances.Portal.v1");

    public string Issue(AcceptanceProtocol protocol) => Prefix + Protector.Protect(
        $"{Convert.ToHexString(protocol.CustomerTokenHash!)}|{(clock.GetUtcNow() + Lifetime).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}");

    /// <summary>Prüfsumme des Freigabelinks, für den der Zugang ausgestellt wurde; null, wenn er ungültig oder abgelaufen ist.</summary>
    public byte[]? Read(string token)
    {
        if (!token.StartsWith(Prefix, StringComparison.Ordinal) || token.Length > 600)
        {
            return null;
        }

        try
        {
            return Protector.Unprotect(token[Prefix.Length..]).Split('|') is [var hash, var until]
                && long.Parse(until, CultureInfo.InvariantCulture) > clock.GetUtcNow().ToUnixTimeSeconds() ? Convert.FromHexString(hash) : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>Abnahmen, die auf den Kunden warten, nur aus für ihn freigegebenen Bauakten.</summary>
internal sealed class AcceptancePortalSource(EstrichOneDbContext db, AcceptancePortalLinks links, TimeProvider clock) : ICustomerPortalSource
{
    public string ModuleKey => AppModules.Acceptance;

    public async Task<IReadOnlyList<CustomerPortalItem>> ListAsync(CustomerPortalViewer viewer, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var ids = viewer.BauakteIds.ToList();
        var open = await db.Set<AcceptanceProtocol>().AsNoTracking().Where(a => ids.Contains(a.BauakteId) && a.State == AcceptanceState.AwaitingCustomer
            && a.CustomerTokenHash != null && a.CustomerLinkExpiresAt > now).OrderBy(a => a.PerformedAt).ToListAsync(cancellationToken);
        return open.Select(a => new CustomerPortalItem("Abnahmeprotokoll freigeben", "Protokoll ansehen und unterschreiben", a.PerformedAt, "Offen",
            $"/abnahme/{links.Issue(a)}", null, true, a.BauakteId)).ToList();
    }
}

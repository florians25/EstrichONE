using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Mail;

/// <summary>
/// Festgelegter Absender einer Mail. <paramref name="Address"/> leer = Postfach des E-Mail-Kontos.
/// <paramref name="SendAs"/>: tatsächlich von <paramref name="Address"/> senden; sonst aus dem Postfach des Kontos.
/// <paramref name="ReplyTo"/>: Antwortadresse (leer = Antworten gehen an den Absender).
/// </summary>
public sealed record MailSenderChoice(string? Address, string Name, bool SendAs, string? ReplyTo);

/// <summary>
/// Absender jeder Mail: Anzeigename immer der Betrieb (Firmendaten, wahlweise mit Benutzer), nie der Produktname; Adresse nur aus der
/// Liste erlaubter Absender, der eigenen Adresse (wenn erlaubt) oder dem Postfach des Kontos. Keine freie Absenderadresse.
/// </summary>
public sealed class MailSenderResolver(EstrichOneDbContext db, ICompanyProfiles companies, IOptions<EstrichOneOptions> options)
{
    private const string ProductName = "estrichone";

    /// <summary>Firmenname für Absender und Platzhalter <c>{{firma}}</c>; nie der Produktname (dann leer).</summary>
    public async Task<string> CompanyNameAsync(CancellationToken cancellationToken)
    {
        var name = Clean(await companies.GetNameAsync(cancellationToken));
        if (name.Length > 0)
        {
            return name;
        }

        var fallback = Clean(options.Value.ServerName);
        return IsProductName(fallback) ? string.Empty : fallback;
    }

    /// <summary>Enthält den Produktnamen (z. B. „EstrichONE“ oder „EstrichONE Büro“): als Absendername ungeeignet.</summary>
    public static bool IsProductName(string? name) =>
        (name ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Contains(ProductName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Anzeigename: eigener Name der Adresse, sonst Firmenname (bzw. Name im Konto), je nach Einstellung mit Benutzer davor.</summary>
    public async Task<string> NameAsync(MailAccount account, string? addressName, Guid? userId, bool companyOnly, CancellationToken cancellationToken)
    {
        var own = Clean(addressName);
        if (own.Length > 0 && !IsProductName(own))
        {
            return own;
        }

        var accountName = Clean(account.FromName);
        var company = accountName.Length > 0 && !IsProductName(accountName) ? accountName : await CompanyNameAsync(cancellationToken);
        if (companyOnly || account.SenderNameMode != MailSenderNameMode.UserAndCompany || userId is not { } id)
        {
            return company;
        }

        var user = Clean(await db.Set<User>().AsNoTracking().Where(u => u.Id == id).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken));
        return user.Length == 0 ? company : company.Length == 0 ? user : Limit($"{user}, {company}", 200);
    }

    /// <summary>Auswahl „Senden als“ für einen Benutzer (Postfach des Kontos, erlaubte Adressen, eigene Adresse).</summary>
    public async Task<IReadOnlyList<MailSenderOption>> OptionsAsync(MailAccount account, Guid? userId, CancellationToken cancellationToken)
    {
        var list = new List<MailSenderOption>();
        var technical = account.SenderAddress.Trim().ToLowerInvariant();
        var defaultAddress = DefaultAddress(account);
        var accountName = await NameAsync(account, null, userId, false, cancellationToken);
        if (technical.Length > 0)
        {
            list.Add(new MailSenderOption(technical, accountName, "account", true, account.ReplyTo ?? technical, defaultAddress == technical));
        }

        foreach (var entry in await db.Set<MailSenderAddress>().AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Address).ToListAsync(cancellationToken))
        {
            if (entry.Address == technical)
            {
                continue;
            }

            list.Add(new MailSenderOption(entry.Address, await NameAsync(account, entry.DisplayName, userId, false, cancellationToken), "list", entry.SendAs,
                entry.Address, defaultAddress == entry.Address));
        }

        if (account.AllowOwnAddress && await OwnAddressAsync(userId, cancellationToken) is { } email && list.All(o => o.Address != email))
        {
            list.Add(new MailSenderOption(email, accountName, "own", false, email, false));
        }

        return list;
    }

    /// <summary>Standard-Absender (nur wenn noch in der Liste), sonst Postfach des Kontos.</summary>
    public static string DefaultAddress(MailAccount account) =>
        (account.DefaultSenderAddress ?? account.SenderAddress).Trim().ToLowerInvariant();

    /// <summary>
    /// Absender für eine Mail. <paramref name="requested"/> leer = Standard-Absender. <paramref name="locked"/> (Sign and Confirm): immer das Postfach
    /// des Kontos, Anzeigename nur die Firma, keine abweichende Antwortadresse, damit Antworten beim verarbeitenden Postfach bleiben.
    /// </summary>
    /// <returns>Absender oder verständlicher Fehler (nicht erlaubte Adresse).</returns>
    public async Task<(MailSenderChoice? Choice, string? Error)> ResolveAsync(MailAccount account, string? requested, Guid? userId, bool locked,
        string? replyTo, CancellationToken cancellationToken)
    {
        if (locked)
        {
            if (!string.IsNullOrWhiteSpace(requested) && !SameAddress(requested, account.SenderAddress))
            {
                return (null, "Bestätigungsanfragen werden immer aus dem Postfach des E-Mail-Kontos gesendet; ein anderer Absender ist nicht möglich.");
            }

            if (!string.IsNullOrWhiteSpace(replyTo))
            {
                return (null, "Bei Bestätigungsanfragen ist keine abweichende Antwortadresse möglich.");
            }

            return (new MailSenderChoice(null, await NameAsync(account, null, null, true, cancellationToken), false, null), null);
        }

        var wanted = string.IsNullOrWhiteSpace(requested) ? DefaultAddress(account) : requested.Trim().ToLowerInvariant();
        var options = await OptionsAsync(account, userId, cancellationToken);
        var option = options.FirstOrDefault(o => o.Address == wanted);
        if (option is null)
        {
            if (!string.IsNullOrWhiteSpace(requested))
            {
                return (null, $"Die Absenderadresse {Limit(requested.Trim(), 100)} ist nicht freigegeben. Erlaubte Absender pflegt die Verwaltung unter System, E-Mail.");
            }

            // Standard-Absender nicht mehr in der Liste: Postfach des Kontos.
            option = options.FirstOrDefault(o => o.Kind == "account");
        }

        var explicitReplyTo = string.IsNullOrWhiteSpace(replyTo) ? null : replyTo.Trim();
        if (option is null || option.Kind == "account")
        {
            return (new MailSenderChoice(null, option?.Name ?? await NameAsync(account, null, userId, false, cancellationToken), false,
                explicitReplyTo ?? account.ReplyTo), null);
        }

        return option.SendAs
            ? (new MailSenderChoice(option.Address, option.Name, true, explicitReplyTo), null)
            : (new MailSenderChoice(option.Address, option.Name, false, explicitReplyTo ?? option.Address), null);
    }

    /// <summary>Ist „Senden als“ für diese Adresse beim Versand (noch) erlaubt? Sonst geht die Mail aus dem Postfach des Kontos.</summary>
    public Task<bool> SendAsAllowedAsync(string address, CancellationToken cancellationToken)
    {
        var normalized = address.Trim().ToLowerInvariant();
        return db.Set<MailSenderAddress>().AsNoTracking().AnyAsync(a => a.Address == normalized && a.SendAs, cancellationToken);
    }

    private async Task<string?> OwnAddressAsync(Guid? userId, CancellationToken cancellationToken)
    {
        if (userId is not { } id)
        {
            return null;
        }

        var email = await db.Set<User>().AsNoTracking().Where(u => u.Id == id).Select(u => u.Email).SingleOrDefaultAsync(cancellationToken);
        return CustomerMailSender.IsValidAddress(email) ? email!.Trim().ToLowerInvariant() : null;
    }

    private static bool SameAddress(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    internal static string Clean(string? name) => MailDispatcher.Clean(name);

    private static string Limit(string value, int length) => value.Length > length ? value[..length] : value;
}

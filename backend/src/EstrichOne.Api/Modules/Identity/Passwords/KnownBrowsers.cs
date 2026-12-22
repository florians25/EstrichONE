using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace EstrichOne.Api.Modules.Identity.Passwords;

/// <summary>
/// Merkt sich im Browser, welche Konten sich dort schon erfolgreich angemeldet haben (verschlüsseltes, nicht fälschbares
/// Cookie, höchstens zehn Konten). Es ersetzt keine Anmeldung und schwächt keine Prüfung ab: Fehlt der Eintrag, bekommt die
/// Person nach der Anmeldung nur den Hinweis „Neue Anmeldung“.
/// </summary>
internal static class KnownBrowsers
{
    public const string CookieName = "eo_kb";
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(390);
    private const int MaxAccounts = 10;

    private static IDataProtector Protector(IDataProtectionProvider protection) => protection.CreateProtector("EstrichOne.Identity.KnownBrowsers.v1");

    /// <summary>Konten aus dem Cookie; ein fehlendes, fremdes oder verändertes Cookie ergibt eine leere Liste.</summary>
    public static IReadOnlyList<Guid> Read(IDataProtectionProvider protection, string? cookie)
    {
        if (string.IsNullOrEmpty(cookie) || cookie.Length > 4096)
        {
            return [];
        }

        try
        {
            return [.. Protector(protection).Unprotect(cookie).Split(',').Select(part => Guid.TryParse(part, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty).Take(MaxAccounts)];
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return [];
        }
    }

    /// <summary>Neuer Cookie-Wert mit dem Konto an erster Stelle.</summary>
    public static string Write(IDataProtectionProvider protection, IReadOnlyList<Guid> known, Guid userId) =>
        Protector(protection).Protect(string.Join(',', known.Where(id => id != userId).Prepend(userId).Take(MaxAccounts).Select(id => id.ToString("N"))));
}

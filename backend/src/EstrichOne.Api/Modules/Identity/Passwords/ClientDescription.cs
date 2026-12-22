using EstrichOne.Api.Modules.Identity.Sessions;

namespace EstrichOne.Api.Modules.Identity.Passwords;

/// <summary>Verständliche Bezeichnung eines Clients für Hinweise, z. B. „Firefox unter Windows“ (nie die rohe Browserkennung).</summary>
internal static class ClientDescription
{
    public static string Of(ClientKind kind, string? clientName) => kind switch
    {
        ClientKind.Ios => "Anmeldung in der App für iPhone und iPad",
        ClientKind.Android => "Anmeldung in der Android-App",
        ClientKind.Desktop => "Anmeldung im Windows-Programm",
        ClientKind.Web => Browser(clientName ?? string.Empty),
        _ => "Anmeldung mit einem anderen Programm",
    };

    private static string Browser(string agent)
    {
        bool Has(string text) => agent.Contains(text, StringComparison.OrdinalIgnoreCase);
        var browser = Has("Edg") ? "Edge" : Has("OPR/") ? "Opera" : Has("Firefox") || Has("FxiOS") ? "Firefox"
            : Has("Chrome") || Has("CriOS") ? "Chrome" : Has("iPhone") || Has("iPad") || Has("Macintosh") ? "Safari" : null;
        var system = Has("iPhone") ? "iPhone" : Has("iPad") ? "iPad" : Has("Android") ? "Android" : Has("Windows") ? "Windows"
            : Has("Macintosh") ? "macOS" : Has("Linux") ? "Linux" : null;
        // Die Kennung ist auf 100 Zeichen gekürzt: Ohne erkennbaren Browser nur das System nennen.
        return (browser, system) switch
        {
            (not null, not null) => $"Anmeldung in einem neuen Browser: {browser} unter {system}",
            (null, not null) => $"Anmeldung in einem neuen Browser unter {system}",
            _ => "Anmeldung in einem neuen Browser",
        };
    }
}

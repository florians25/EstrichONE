using EstrichOne.Api.Modules.Calls;
using EstrichOne.Api.Modules.Notices.Exports;
using EstrichOne.Api.Modules.Organization.Exports;

namespace EstrichOne.Api.Portal;

/// <summary>Kopf der Kundenseiten.</summary>
internal sealed record PortalFrame(string Company, bool HasLogo, string Color, bool Embedded, CompanyInfo? Contact, UpcomingPause? Pause = null);

internal static class PortalFrames
{
    public const string DefaultColor = "#0f62fe";

    public static string Nonce() => InquiryPages.Nonce();

    /// <summary>Nicht einbettbar.</summary>
    public static string Policy(string nonce) => InquiryPages.Policy(nonce, null);

    /// <summary>Eingabe ohne Steuerzeichen, Zeilenumbrüche bleiben.</summary>
    public static string Clean(string? text) => InquiryService.Clean(text, true);

    /// <summary>Nachricht des Kunden mit freiwilligem Wunschtermin; der zweite Wert sagt, was nicht stimmt.</summary>
    public static (string Text, string? Problem) Message(HttpContext http, IFormCollection? posted, int maxLength) =>
        InquiryPages.ReadMessage(Clean(posted?["text"]), posted?["wunschtermin"], InquiryPages.Today(http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow()), maxLength);

    public static async Task<PortalFrame> ReadAsync(HttpContext http, string color, CancellationToken cancellationToken)
    {
        var companies = http.RequestServices.GetRequiredService<ICompanyProfiles>();
        return new PortalFrame(await companies.GetDisplayNameAsync(cancellationToken),
            await http.RequestServices.GetRequiredService<IPdfBranding>().HasLogoAsync(cancellationToken), color, http.Request.Query["einbetten"] == "1",
            await companies.GetProfileAsync(cancellationToken),
            http.RequestServices.GetRequiredService<IMaintenanceOutlook>().StartsWithin(TimeSpan.FromHours(1), http.Request.Path));
    }
}

using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EstrichOne.Api.Modules.Bauakten;

public sealed record LocateAddressRequest(
    [property: MaxLength(200)] string? Street = null,
    [property: MaxLength(10)] string? PostalCode = null,
    [property: MaxLength(100)] string? City = null);

public sealed record LocateAddressResponse(double Latitude, double Longitude);

/// <summary>
/// Standort einer beliebigen Anschrift (z. B. des Lagers in den Einstellungen) mit demselben Kartendienst und Zwischenspeicher wie bei den
/// Baustellen. Speichert nichts; die Oberfläche übernimmt die Koordinaten in die Einstellungen.
/// </summary>
internal static class AddressLocateEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/map/locate", LocateAsync).WithTags("Karte").WithName("LocateAddress")
            .WithSummary("Standort einer Anschrift ermitteln (z. B. Lager), ohne zu speichern")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable).RequirePermission(Permissions.SettingsManage);
    }

    private static async Task<Results<Ok<LocateAddressResponse>, ProblemHttpResult>> LocateAsync(LocateAddressRequest request, ISystemSettings systemSettings,
        BauakteGeocoder geocoder, CancellationToken cancellationToken)
    {
        if (!BauakteAddress.IsGeocodable(request.Street, request.PostalCode, request.City))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "Ungültige Angaben", "Für den Standort braucht die Anschrift Straße und PLZ oder Ort.",
                "ADDRESS_INCOMPLETE");
        }

        var settings = (await systemSettings.GetAsync(cancellationToken)).Map;
        if (!settings.GeocodingEnabled)
        {
            return Problem(StatusCodes.Status409Conflict, "Standortermittlung ausgeschaltet",
                "Die automatische Standortermittlung ist in den Einstellungen (Darstellung und Karte) ausgeschaltet.", "GEOCODING_DISABLED");
        }

        var result = await geocoder.LookupAsync(settings, request.Street, request.PostalCode, request.City, cancellationToken);
        return result.Outcome switch
        {
            GeocodeOutcome.Found => TypedResults.Ok(new LocateAddressResponse(result.Latitude!.Value, result.Longitude!.Value)),
            GeocodeOutcome.NotFound => Problem(StatusCodes.Status422UnprocessableEntity, "Ungültige Angaben",
                "Der Kartendienst hat die Anschrift nicht gefunden. Bitte die Anschrift prüfen oder die Koordinaten von Hand eintragen.", "ADDRESS_NOT_FOUND"),
            _ => Problem(StatusCodes.Status503ServiceUnavailable, "Kartendienst nicht erreichbar",
                "Der Standort konnte gerade nicht ermittelt werden. Bitte später erneut versuchen.", "GEOCODER_UNAVAILABLE"),
        };
    }

    private static ProblemHttpResult Problem(int status, string title, string detail, string code) => TypedResults.Problem(statusCode: status, title: title,
        detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });
}

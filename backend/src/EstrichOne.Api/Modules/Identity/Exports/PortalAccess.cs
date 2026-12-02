using Microsoft.AspNetCore.Authorization;

namespace EstrichOne.Api.Modules.Identity.Exports;

/// <summary>Markiert Endpunkte, die Portalkonten (Subunternehmer) aufrufen dürfen.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class AllowPortalUserAttribute : Attribute;

/// <summary>
/// Abschottung der Portalkonten (Subunternehmerportal, docs/subunternehmerportal.md): Für ein angemeldetes Portalkonto
/// beantwortet die API nur Endpunkte mit <see cref="AllowPortalUser{TBuilder}"/> (Portal, eigenes Konto, Abmelden,
/// Geräteanmeldung der App) und öffentliche Endpunkte. Alles andere endet mit 403 <c>PORTAL_ONLY</c>, unabhängig von
/// Rollen und Rechten. So erreicht ein Subunternehmer weder Bauakten, Dateien, Synchronisation, Suche, Karte,
/// Benachrichtigungen noch Stammdaten über die regulären Schnittstellen, auch wenn seinem Konto versehentlich Rechte
/// zugeordnet würden.
/// </summary>
public static class PortalAccess
{
    public const string Code = "PORTAL_ONLY";
    public const string ClaimType = "portal";
    public const string ClaimValue = "subcontractor";

    /// <summary>Richtlinie der Portalendpunkte: nur angemeldete Portalkonten (andere Konten erhalten 403).</summary>
    public const string PolicyName = "PortalUser";

    /// <summary>Endpunkt des Portals: nur für Portalkonten und von der Abschottung ausgenommen.</summary>
    public static TBuilder RequirePortalUser<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.RequireAuthorization(PolicyName).AllowPortalUser();

    public static TBuilder AllowPortalUser<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.WithMetadata(new AllowPortalUserAttribute());

    public static bool IsAllowed(Endpoint? endpoint) =>
        endpoint is null
        || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
        || endpoint.Metadata.GetMetadata<AllowPortalUserAttribute>() is not null;

    /// <summary>Nach Anmeldung und Autorisierung, vor den Modulschaltern.</summary>
    public static IApplicationBuilder UsePortalFence(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.User.FindFirst(ClaimType)?.Value == ClaimValue && !IsAllowed(context.GetEndpoint()))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails =
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Nur im Subunternehmerportal",
                    Detail = "Dieses Konto ist ein Zugang zum Subunternehmerportal und kann nur freigegebene Baustellen sehen.",
                    Extensions = { ["code"] = Code },
                },
            });
            return;
        }

        await next();
    });
}

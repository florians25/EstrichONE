namespace EstrichOne.Api.Modules.Access.Exports;

/// <summary>Standardrolle der Portalkonten (Subunternehmerportal).</summary>
public static class PortalRoles
{
    /// <summary>
    /// Rolle „Subunternehmer“: kennzeichnet Portalkonten in der Benutzerverwaltung. Sie wird nur beim Anlegen eines
    /// Portalzugangs vergeben; Rechte dieser Rolle wirken nicht (Portalkonten haben nie Rechte).
    /// </summary>
    public static readonly Guid SubcontractorRoleId = Guid.Parse("01a00000-0000-7000-8000-000000000005");

    public const string Code = "PORTAL_ROLE";
    public const string Message = "Die Rolle „Subunternehmer“ wird nur über das Subunternehmerportal vergeben, und Portalzugänge erhalten keine weiteren Rollen.";
}

namespace EstrichOne.Api.Modules.Notices.Exports;

/// <summary>Steht eine Wartung oder ein Update bevor? Für Seiten ohne Anmeldung (Webformular, Kundenportal).</summary>
public interface IMaintenanceOutlook
{
    /// <summary>Beginn der nächsten Wartung bzw. des angekündigten Updates innerhalb der Frist; sonst <c>null</c>.</summary>
    DateTimeOffset? StartsWithin(TimeSpan period);
}

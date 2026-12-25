namespace EstrichOne.Api.Modules.Identity.Exports;

/// <summary>Passwörter außerhalb der Benutzerkonten (Kundenportal): dieselben Regeln und dasselbe Verfahren wie bei der Anmeldung im Büro.</summary>
public interface IPasswordHashing
{
    string Hash(string password);

    /// <summary>Rechnet auch ohne gespeichertes Passwort gleich lange, damit die Antwortzeit nichts verrät.</summary>
    bool Verify(string password, string? hash);

    /// <summary>Verständliche Begründung, warum das Passwort nicht genügt, sonst <c>null</c>.</summary>
    string? Problem(string? password, string userName, string? email);
}

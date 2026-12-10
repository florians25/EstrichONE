namespace EstrichOne.Api.Modules.Bauakten.Exports;

/// <summary>
/// Andere Module reagieren auf eine neu angelegte Bauakte (Web, Apps, Synchronisation), ohne dass die Bauakte sie kennen muss,
/// z. B. das Anlageprotokoll der Dokumentation. Aufruf in derselben Transaktion vor dem Speichern; Fehler blockieren das Anlegen nicht.
/// </summary>
public interface IBauakteCreated
{
    /// <summary>Nur vormerken (z. B. Datensatz hinzufügen); gespeichert wird mit der Bauakte. Kein eigenes SaveChanges.</summary>
    Task OnCreatedAsync(Bauakte bauakte, CancellationToken cancellationToken);
}

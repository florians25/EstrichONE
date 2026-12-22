namespace EstrichOne.Api.Modules.Work.Exports;

/// <summary>Aufgaben aus anderen Modulen anlegen (z. B. Automatisierungen), mit Nummer, Verlauf und Benachrichtigung wie von Hand.</summary>
public interface IWorkItemFactory
{
    /// <summary>
    /// Speichert sofort. <paramref name="createdByUserId"/>: Person, in deren Verantwortung die Aufgabe entsteht. Ergebnis <c>null</c>, wenn
    /// das Modul Aufgaben ausgeschaltet ist.
    /// </summary>
    Task<Guid?> CreateTaskAsync(Guid bauakteId, string title, string? description, DateOnly? dueDate, Guid? assigneeUserId, Guid createdByUserId,
        string source, CancellationToken cancellationToken);
}

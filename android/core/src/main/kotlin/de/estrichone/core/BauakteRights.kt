package de.estrichone.core

/**
 * Was die Oberfläche an einer Bauakte anbietet, abgeleitet aus den Rechten der Person (wie BauakteRights auf iOS). Der
 * Server prüft dieselben Rechte selbst (403 bzw. abgelehnte Änderung); die App blendet nur aus, was ohnehin nicht ginge.
 *
 * Der Bauarbeiter (Standardrolle „Baustelle“) hat nur „Bauakten sehen“, „Tagesberichte schreiben“, „Dateien hochladen“,
 * „Material anfordern“ und „Eigene Einsätze sehen“: keine Stammdaten, Notizen, Aufgaben, Prüfungen, Dokumente,
 * Kunden oder Planung.
 */
data class BauakteRights(val permissions: Set<String>) {
    /** Stammdaten, Status, Abschnitte und Baustellenadresse ändern. */
    val editsMasterData: Boolean get() = "bauakten.edit" in permissions || "bauakten.edit_all" in permissions
    /** Neue Baustellen (Bauakten) anlegen. */
    val createsBauakten: Boolean get() = "bauakten.create" in permissions
    /** Tagesbericht (Bautagebuch) schreiben. */
    val writesDiary: Boolean get() = "diary.write" in permissions
    /** Fotos und Videos aufnehmen (auch für den Tagesbericht). */
    val uploadsPhotos: Boolean get() = "files.upload" in permissions
    /** Notizen schreiben. */
    val writesNotes: Boolean get() = "notes.write" in permissions
    /** Aufgaben und Mängel anlegen und erledigen. */
    val editsWork: Boolean get() = "work.edit" in permissions
    /** Prüfungen, Messungen und Abnahmen erfassen. */
    val writesInspections: Boolean get() = "inspections.write" in permissions
    /** Dokumente (Pläne, Protokolle, Lieferscheine) sehen und scannen. */
    val seesDocuments: Boolean get() = "documents.read" in permissions
    /** Kunde der Bauakte sehen. */
    val seesCustomer: Boolean get() = "contacts.read" in permissions
    /** Auch Bauakten ohne Zuteilung sehen und sich selbst eintragen. */
    val seesUnassigned: Boolean get() = "bauakten.read_unassigned" in permissions || "bauakten.read_all" in permissions

    companion object {
        private val everything = setOf("bauakten.create", "bauakten.edit", "diary.write", "files.upload", "notes.write", "work.edit", "inspections.write",
            "documents.read", "contacts.read", "bauakten.read_unassigned")

        /** Rechte noch nicht geladen (erster Start ohne Verbindung): alles anbieten, der Server entscheidet beim Abgleich. */
        fun orUnknown(permissions: Set<String>) = BauakteRights(permissions.ifEmpty { everything })
    }
}

package de.estrichone.core

/**
 * Startseite (Telefon und Tablet): eine Kachel je Bereich der App, damit auch vor Ort beim Kunden alles ohne Suchen erreichbar ist.
 * Es erscheinen nur Bereiche, deren Modul eingeschaltet ist und für die der Nutzer Rechte hat. Keine Zeiterfassung, kein Wetter
 * (wie Web und iOS).
 */
enum class StartTile(val title: String, val detail: String) {
    Bauakten("Baustellen", "Alle Bauakten"),
    Jobs("Meine Einsätze", "Einsätze von heute"),
    Calendar("Kalender", "Termine und Planung"),
    Photo("Fotos", "Baustelle wählen und fotografieren"),
    Diary("Tagesbericht", "Baustelle wählen und schreiben"),
    Material("Material", "Baustelle wählen und erfassen"),
    Chat("Chat", "Nachrichten im Team"),
    Customers("Kunden", "Adressen und Kontakte"),
    Dispatch("Disposition", "Wer fährt heute wohin"),
    Week("Meine Woche", "Einsätze dieser Woche"),
    Inquiries("Anfragen", "Anfragen von Kunden"),
    Tasks("Aufgaben", "Eigene Aufgaben und Mängel"),
    Timesheets("Stundenzettel", "Arbeitszeiten prüfen und freigeben"),
    Absences("Urlaub", "Urlaub und Abwesenheit"),
    Fuel("Tankbelege", "Tankbelege erfassen"),
    NewSite("Neue Baustelle", "Kunde, Adresse und Angaben erfassen"),
    Helpdesk("Helpdesk", "Meldungen an die IT"),
    Settings("Einstellungen", "Profil, Gerät und Sicherheit");

    /** Text für Bedienungshilfen (Titel und Zweck in einem Satz). */
    val accessibilityLabel: String get() = "$title, $detail"

    companion object {
        /** Kacheln in fester Reihenfolge. */
        fun available(modules: AppModules, permissions: Set<String>, chatAvailable: Boolean): List<StartTile> {
            // Bauarbeiter: keine Kunden; ohne geladene Rechte alles anbieten (der Server entscheidet).
            val rights = BauakteRights.orUnknown(permissions)
            return entries.filter { tile ->
                when (tile) {
                    Bauakten, Settings -> true
                    Jobs, Dispatch, Week -> modules.isOn(AppModules.PLANNING)
                    Calendar -> modules.isOn(AppModules.CALENDAR) && ("calendar.read" in permissions || "planning.read" in permissions)
                    Photo -> rights.uploadsPhotos
                    Diary -> modules.isOn(AppModules.DIARY) && rights.writesDiary
                    Material -> MaterialAccess.of(modules, permissions).offersRequest || MaterialOverview.visible(modules, permissions)
                    Chat -> chatAvailable
                    Customers -> rights.seesCustomer
                    Inquiries -> Inquiry.visible(modules, permissions)
                    Tasks -> modules.anyOn(AppModules.TASKS, AppModules.DEFECTS)
                    Timesheets -> TimesheetAccess(modules, permissions).isVisible
                    Absences -> modules.isOn(AppModules.ABSENCE)
                    Fuel -> modules.isOn(AppModules.FUEL) && "fuel.record" in permissions
                    NewSite -> rights.createsBauakten
                    Helpdesk -> modules.isOn(AppModules.HELPDESK)
                }
            }
        }
    }
}

package de.estrichone.core

/**
 * Startfläche (Reiter „Heute“ oben, Telefon und Tablet): große Kacheln für die Hauptbereiche der App, damit auch vor Ort beim
 * Kunden alles ohne Suchen erreichbar ist. Es erscheinen nur Bereiche, deren Modul eingeschaltet ist und für die der Nutzer
 * Rechte hat. Keine Zeiterfassung, kein Wetter (wie iOS).
 */
enum class StartTile(val title: String, val detail: String) {
    Jobs("Meine Einsätze", "Diese Woche"),
    Calendar("Kalender", "Termine und Planung"),
    Bauakten("Baustellen", "Alle Bauakten"),
    Chat("Chat", "Nachrichten im Team"),
    Photo("Fotos erfassen", "Baustelle wählen und fotografieren"),
    Diary("Tagesbericht", "Baustelle wählen und schreiben"),
    Material("Material", "Baustelle wählen und anfordern"),
    Customers("Kunden", "Adressen und Kontakte"),
    NewSite("Neue Baustelle", "Kunde, Adresse und Angaben erfassen");

    /** Text für Bedienungshilfen (Titel und Zweck in einem Satz). */
    val accessibilityLabel: String get() = "$title, $detail"

    companion object {
        /** Kacheln in fester Reihenfolge: Einsätze, Kalender, Baustellen, Chat, danach das Erfassen; zuletzt „Neue Baustelle“ (über die ganze Breite). */
        fun available(modules: AppModules, permissions: Set<String>, chatAvailable: Boolean): List<StartTile> = entries.filter { tile ->
            // Bauarbeiter: keine Kunden; ohne geladene Rechte alles anbieten (der Server entscheidet).
            val rights = BauakteRights.orUnknown(permissions)
            when (tile) {
                StartTile.Jobs -> modules.isOn(AppModules.PLANNING)
                StartTile.Bauakten -> true
                StartTile.Photo -> rights.uploadsPhotos
                StartTile.Customers -> rights.seesCustomer
                StartTile.Diary -> modules.isOn(AppModules.DIARY) && rights.writesDiary
                StartTile.Material -> MaterialAccess.of(modules, permissions).offersRequest
                StartTile.Calendar -> modules.isOn(AppModules.CALENDAR) && ("calendar.read" in permissions || "planning.read" in permissions)
                StartTile.Chat -> chatAvailable
                StartTile.NewSite -> rights.createsBauakten
            }
        }
    }
}

package de.estrichone.core

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

// Datentypen der API v1 (contracts/openapi/v1.json). JSON: camelCase, Aufzählungen als camelCase-Text.

@Serializable
data class ServerInfo(
    val product: String,
    val serverName: String,
    val serverVersion: String,
    val apiVersions: List<String> = emptyList(),
    val minClientVersion: String = "0.0.0",
    val authMethods: List<String> = emptyList(),
    val setupRequired: Boolean = false,
)

@Serializable
data class UserSummary(
    val id: String, val displayName: String, val userName: String, val email: String? = null,
    /** Portalkonto eines Subunternehmers: die App zeigt nur das Subunternehmerportal. Ältere Server senden es nicht. */
    val isPortalUser: Boolean? = null,
) {
    /** Nur das Subunternehmerportal (keine Synchronisation, keine Bauakten, keine Planung). */
    val isPortal: Boolean get() = isPortalUser == true
}

@Serializable
data class TokenResponse(
    val accessToken: String,
    val accessTokenExpiresAt: String,
    val refreshToken: String,
    val refreshTokenExpiresAt: String,
    val user: UserSummary,
    val mustChangePassword: Boolean = false,
)

@Serializable
data class RefreshResponse(val accessToken: String, val accessTokenExpiresAt: String, val refreshToken: String, val refreshTokenExpiresAt: String)

@Serializable
enum class DeviceKind { @SerialName("personal") Personal, @SerialName("pool") Pool }

@Serializable
enum class DeviceStatus { @SerialName("pending") Pending, @SerialName("active") Active, @SerialName("locked") Locked, @SerialName("retired") Retired }

@Serializable
data class DeviceResponse(
    val id: String,
    val name: String,
    val kind: DeviceKind,
    val status: DeviceStatus,
    val model: String? = null,
    val osVersion: String? = null,
    val appVersion: String? = null,
)

@Serializable
enum class BauakteStatus {
    @SerialName("inquiry") Inquiry,
    @SerialName("planned") Planned,
    @SerialName("inProgress") InProgress,
    @SerialName("drying") Drying,
    @SerialName("completed") Completed,
    @SerialName("cancelled") Cancelled;

    val label: String
        get() = when (this) {
            Inquiry -> "Anfrage"
            Planned -> "Geplant"
            InProgress -> "In Ausführung"
            Drying -> "Belegreif / Trocknung"
            Completed -> "Abgeschlossen"
            Cancelled -> "Storniert"
        }
}

/** Gruppe der Phasen in der Auswahl (wie im Web). */
enum class PhaseGroup(val title: String) { Sales("Vor dem Auftrag"), Execution("Ausführung"), Closing("Abschluss"), Special("Sonderstatus") }

/**
 * Phase der Bauakte (feines Statusmodell, docs/bauakte-phasen.md). Der Server führt sie zusätzlich zum groben [BauakteStatus];
 * ältere Server liefern sie nicht, dann gilt [fromStatus]. [status] ist die Abbildung für ältere Clients.
 */
enum class BauaktePhase(val raw: String, val label: String, val group: PhaseGroup, val status: BauakteStatus, val description: String) {
    Inquiry("inquiry", "Anfrage", PhaseGroup.Sales, BauakteStatus.Inquiry, "Anfrage eingegangen, noch kein Angebot."),
    Quoted("quoted", "Angebot erstellt", PhaseGroup.Sales, BauakteStatus.Inquiry, "Angebot beim Kunden, Antwort offen."),
    Ordered("ordered", "Beauftragt", PhaseGroup.Sales, BauakteStatus.Planned, "Auftrag erteilt, noch kein Einsatz geplant."),
    Planned("planned", "Geplant", PhaseGroup.Execution, BauakteStatus.Planned, "Mindestens ein Einsatz ist eingeplant."),
    InProgress("inProgress", "In Ausführung", PhaseGroup.Execution, BauakteStatus.InProgress, "Arbeiten auf der Baustelle laufen."),
    Drying("drying", "Trocknung", PhaseGroup.Execution, BauakteStatus.Drying, "Estrich eingebracht, Trocknung bis zur Belegreife."),
    ReadyForCovering("readyForCovering", "Belegreif", PhaseGroup.Execution, BauakteStatus.Drying, "Belegreif laut CM-Messung."),
    Accepted("accepted", "Abgenommen", PhaseGroup.Closing, BauakteStatus.InProgress, "Abnahmeprotokoll unterschrieben."),
    Invoiced("invoiced", "Abgerechnet", PhaseGroup.Closing, BauakteStatus.InProgress, "Schlussrechnung gestellt."),
    Review("review", "Zur Abschlussprüfung", PhaseGroup.Closing, BauakteStatus.InProgress, "Alle Rechnungen bezahlt, im Büro prüfen und abschließen."),
    Completed("completed", "Abgeschlossen", PhaseGroup.Closing, BauakteStatus.Completed, "Bauakte erledigt."),
    Declined("declined", "Angebot abgelehnt", PhaseGroup.Special, BauakteStatus.Cancelled, "Der Kunde hat das Angebot abgelehnt."),
    Paused("paused", "Pausiert", PhaseGroup.Special, BauakteStatus.Planned, "Vorübergehend angehalten."),
    Cancelled("cancelled", "Storniert", PhaseGroup.Special, BauakteStatus.Cancelled, "Auftrag storniert (mit Grund).");

    /** Altakte: abgeschlossen, storniert oder Angebot abgelehnt. */
    val isClosed: Boolean get() = this == Completed || this == Cancelled || this == Declined

    /** Laufende Baustellen zuerst (Sortierung der Listen). */
    val order: Int
        get() = when (this) {
            InProgress -> 0
            Drying -> 1
            ReadyForCovering -> 2
            Planned -> 3
            Ordered -> 4
            Accepted -> 5
            Invoiced -> 6
            Review -> 7
            Paused -> 8
            Quoted -> 9
            Inquiry -> 10
            Completed -> 11
            Declined -> 12
            Cancelled -> 13
        }

    /**
     * Aktiviert laut Statuskonfiguration (`settings.bauakte.enabledPhases`)? `null` (älterer Server): alle. Pflichtstatus gelten
     * immer als aktiviert.
     */
    fun enabledIn(enabled: Set<String>?): Boolean = enabled == null || raw in enabled || this in REQUIRED

    companion object {
        /** Nicht abschaltbar: Beauftragt, In Ausführung, Abgeschlossen, Storniert (wie auf dem Server). */
        val REQUIRED: Set<BauaktePhase> = setOf(Ordered, InProgress, Completed, Cancelled)

        /** Phase aus dem Server-Wert; unbekannte oder fehlende Werte: `null` (dann gilt der Status). */
        fun of(raw: String?): BauaktePhase? = entries.firstOrNull { it.raw == raw }

        /** Rückfall für ältere Server ohne Phase. */
        fun fromStatus(status: BauakteStatus): BauaktePhase = when (status) {
            BauakteStatus.Inquiry -> Inquiry
            BauakteStatus.Planned -> Planned
            BauakteStatus.InProgress -> InProgress
            BauakteStatus.Drying -> Drying
            BauakteStatus.Completed -> Completed
            BauakteStatus.Cancelled -> Cancelled
        }
    }
}

@Serializable
data class BauakteListItem(
    val id: String,
    val number: String? = null,
    val title: String,
    val status: BauakteStatus,
    val street: String? = null,
    val postalCode: String? = null,
    val city: String? = null,
    val updatedAt: String,
    /** Zugeteilt (zuständig, Beteiligter, eingeplant); ältere Server: `false`. */
    val isAssigned: Boolean = false,
    /** Darf ändern (zugeteilt oder „Alle Bauakten bearbeiten“); ältere Server: `true`. */
    val canEdit: Boolean = true,
    /** Phase als Text; ältere Server liefern sie nicht. */
    @SerialName("phase") val phaseRaw: String? = null,
) {
    val phase: BauaktePhase get() = BauaktePhase.of(phaseRaw) ?: BauaktePhase.fromStatus(status)
}

@Serializable
data class BauaktePage(val items: List<BauakteListItem>, val nextCursor: String? = null)

@Serializable
data class BauakteDetail(
    val id: String,
    val number: String? = null,
    val title: String,
    val status: BauakteStatus,
    val street: String? = null,
    val postalCode: String? = null,
    val city: String? = null,
    val latitude: Double? = null,
    val longitude: Double? = null,
    val description: String? = null,
    val customerId: String? = null,
    val responsibleUserId: String? = null,
    val siteContactName: String? = null,
    val siteContactPhone: String? = null,
    val siteNotes: String? = null,
    val version: Long,
    val isAssigned: Boolean? = null,
    val canEdit: Boolean? = null,
)

@Serializable
data class CreateBauakteRequest(
    val id: String,
    val title: String,
    val street: String? = null,
    val postalCode: String? = null,
    val city: String? = null,
    val description: String? = null,
)

@Serializable
enum class HintSeverity { @SerialName("info") Info, @SerialName("success") Success, @SerialName("warning") Warning, @SerialName("danger") Danger }

@Serializable
data class BauakteHint(val kind: String, val severity: HintSeverity, val text: String)

@Serializable
data class Note(val id: String, val bauakteId: String, val authorUserId: String, val text: String, val isPinned: Boolean = false, val createdAt: String)

@Serializable
enum class WorkItemKind { @SerialName("task") Task, @SerialName("defect") Defect }

@Serializable
enum class WorkItemStatus { @SerialName("open") Open, @SerialName("inProgress") InProgress, @SerialName("done") Done }

@Serializable
data class WorkItem(
    val id: String,
    val bauakteId: String? = null,
    val kind: WorkItemKind,
    val status: WorkItemStatus,
    val title: String,
    val dueDate: String? = null,
)

@Serializable
data class AssignmentPerson(val id: String, val name: String)

@Serializable
data class Assignment(
    val id: String,
    val day: String,
    val startTime: String? = null,
    val endTime: String? = null,
    val activity: String,
    val bauakteId: String,
    val bauakteNumber: String? = null,
    val bauakteTitle: String,
    val bauakteAddress: String? = null,
    val crewName: String? = null,
    val people: List<AssignmentPerson> = emptyList(),
    val notes: String? = null,
    val warnings: List<String> = emptyList(),
)

@Serializable
data class PlanningRange(val from: String, val to: String, val assignments: List<Assignment>)

@Serializable
data class DirectoryUser(val id: String, val displayName: String, val isActive: Boolean = true)

@Serializable
data class TicketSummary(val id: String, val number: String, val title: String, val status: String)

@Serializable
data class TicketDetail(val summary: TicketSummary)

/** Fehlerantwort nach RFC 9457 mit stabilem `code`. */
@Serializable
internal data class Problem(val title: String? = null, val detail: String? = null, val code: String? = null, val traceId: String? = null)

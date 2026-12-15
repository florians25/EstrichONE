/** Fachliche Bezeichnungen und Farbbedeutungen (ohne UI5-Abhängigkeit). */
import type {
	AssignmentKind, BauaktePhase, DeliveryTarget, MaterialRequestStatus, BauakteStatus, CallPriority, CallSource, DeviceStatus, DocumentCategory, InquiryStatus, MaterialCategory, OrderStatus,
	RoomStatus, TicketCategory, TicketPriority, TicketStatus,
} from "./models";

/** Semantische Farbe in UI5-Begriffen: ValueState bzw. Indikationsfarbe. */
export type Tone = "None" | "Information" | "Success" | "Warning" | "Error";

export const bauakteStatus: Record<BauakteStatus, { text: string; tone: Tone; icon: string }> = {
	inquiry: { text: "Anfrage", tone: "None", icon: "sap-icon://inbox" },
	planned: { text: "Geplant", tone: "Information", icon: "sap-icon://appointment-2" },
	inProgress: { text: "In Ausführung", tone: "Information", icon: "sap-icon://process" },
	drying: { text: "Belegreif / Trocknung", tone: "Warning", icon: "sap-icon://temperature" },
	completed: { text: "Abgeschlossen", tone: "Success", icon: "sap-icon://complete" },
	cancelled: { text: "Storniert", tone: "Error", icon: "sap-icon://cancel" },
};
export const flowStatuses: BauakteStatus[] = ["inquiry", "planned", "inProgress", "drying", "completed"];

/** Markerfarben der Karte je Status. */
export const statusMarkerColors: Record<BauakteStatus, string> = {
	inquiry: "#8C8C8C", planned: "#1677FF", inProgress: "#0B2D5B", drying: "#FA8C16", completed: "#52C41A", cancelled: "#BFBFBF",
};

/** Gruppen der Phasen in der Statusauswahl (verständlich auch für neue Mitarbeiter). */
export type PhaseGroup = "sales" | "execution" | "closing" | "special";
export const phaseGroups: { key: PhaseGroup; text: string; description: string }[] = [
	{ key: "sales", text: "Vor dem Auftrag", description: "Anfrage, Angebot und Beauftragung" },
	{ key: "execution", text: "Ausführung", description: "Einsätze auf der Baustelle bis zur Belegreife" },
	{ key: "closing", text: "Abschluss", description: "Abnahme, Rechnung und Abschluss im Büro" },
	{ key: "special", text: "Sonderstatus", description: "Abweichungen vom üblichen Ablauf" },
];

/**
 * Phasen der Bauakte: Bezeichnung, Bedeutung, Farbe (Ton und Kartenfarbe), Symbol und Gruppe. Der Server führt die Phase,
 * ältere Apps lesen weiter den groben Status (docs/bauakte-phasen.md).
 */
export const bauaktePhase: Record<BauaktePhase, { text: string; tone: Tone; icon: string; color: string; group: PhaseGroup; description: string }> = {
	inquiry: { text: "Anfrage", tone: "None", icon: "sap-icon://inbox", color: "#8C8C8C", group: "sales",
		description: "Eine Anfrage ist eingegangen, ein Angebot gibt es noch nicht." },
	quoted: { text: "Angebot erstellt", tone: "Information", icon: "sap-icon://sales-quote", color: "#9254DE", group: "sales",
		description: "Ein Angebot ist erstellt und beim Kunden. Wir warten auf die Antwort." },
	ordered: { text: "Beauftragt", tone: "Information", icon: "sap-icon://sales-order", color: "#2F54EB", group: "sales",
		description: "Der Kunde hat beauftragt (Angebot angenommen oder Auftragsbestätigung). Noch kein Einsatz geplant." },
	planned: { text: "Geplant", tone: "Information", icon: "sap-icon://appointment-2", color: "#1677FF", group: "execution",
		description: "Mindestens ein Einsatz ist eingeplant." },
	inProgress: { text: "In Ausführung", tone: "Information", icon: "sap-icon://process", color: "#0B2D5B", group: "execution",
		description: "Die Arbeiten auf der Baustelle laufen." },
	drying: { text: "Trocknung", tone: "Warning", icon: "sap-icon://temperature", color: "#FA8C16", group: "execution",
		description: "Der Estrich ist eingebracht und trocknet bis zur Belegreife." },
	readyForCovering: { text: "Belegreif", tone: "Success", icon: "sap-icon://measure", color: "#13C2C2", group: "execution",
		description: "Die CM-Messung hat die Belegreife bestätigt. Der Oberbelag kann folgen." },
	accepted: { text: "Abgenommen", tone: "Success", icon: "sap-icon://signature", color: "#389E0D", group: "closing",
		description: "Das Abnahmeprotokoll ist unterschrieben." },
	invoiced: { text: "Abgerechnet", tone: "Success", icon: "sap-icon://receipt", color: "#7CB305", group: "closing",
		description: "Die Schlussrechnung ist gestellt. Wir warten auf die Zahlung." },
	review: { text: "Zur Abschlussprüfung", tone: "Warning", icon: "sap-icon://inspection", color: "#D48806", group: "closing",
		description: "Alle Rechnungen sind bezahlt. Bitte prüfen und abschließen." },
	completed: { text: "Abgeschlossen", tone: "Success", icon: "sap-icon://complete", color: "#52C41A", group: "closing",
		description: "Die Bauakte ist erledigt (immer von Hand)." },
	declined: { text: "Angebot abgelehnt", tone: "Error", icon: "sap-icon://decline", color: "#CF1322", group: "special",
		description: "Der Kunde hat das Angebot abgelehnt. Die Bauakte zählt zu den Altakten." },
	paused: { text: "Pausiert", tone: "Warning", icon: "sap-icon://pause", color: "#AD8B00", group: "special",
		description: "Vorübergehend angehalten, z. B. weil die Baustelle nicht frei ist." },
	cancelled: { text: "Storniert", tone: "Error", icon: "sap-icon://cancel", color: "#BFBFBF", group: "special",
		description: "Der Auftrag ist storniert (mit Grund)." },
};

/** Üblicher Ablauf in Reihenfolge (ohne Sonderstatus). */
export const phaseFlow: BauaktePhase[] = ["inquiry", "quoted", "ordered", "planned", "inProgress", "drying", "readyForCovering", "accepted", "invoiced",
	"review", "completed"];

/** Alle Phasen in Anzeigereihenfolge (Ablauf, dann Sonderstatus). */
export const allPhases: BauaktePhase[] = [...phaseFlow, "declined", "paused", "cancelled"];

/** Pflichtstatus, die sich in der Statuskonfiguration nicht abschalten lassen (wie BauaktePhaseKeys.Required auf dem Server). */
export const requiredPhases: BauaktePhase[] = ["ordered", "inProgress", "completed", "cancelled"];

let enabledSet: Set<BauaktePhase> | null = null;

/**
 * Aktivierte Status (Einstellungen › Status und Statuswechsel), vom Server als settings.bauakte.enabledPhases geliefert.
 * Ohne Angabe (älterer Server) sind alle aktiviert; Pflichtstatus gelten immer als aktiviert.
 */
export function setEnabledPhases(keys: readonly string[] | null | undefined): void {
	enabledSet = keys ? new Set([...keys.filter((k): k is BauaktePhase => (allPhases as string[]).includes(k)), ...requiredPhases]) : null;
}

/** Status aktiviert? */
export function phaseEnabled(phase: BauaktePhase): boolean {
	return !enabledSet || enabledSet.has(phase);
}

/**
 * Status für Auswahl, Reiter und Filter: nur aktivierte, dazu der aktuelle Status einer Bauakte, auch wenn er inzwischen
 * deaktiviert ist (er bleibt erhalten und wird angezeigt).
 */
export function visiblePhases(current?: BauaktePhase | null, phases: BauaktePhase[] = allPhases): BauaktePhase[] {
	return phases.filter((p) => phaseEnabled(p) || p === current);
}

/** Altakten: abgeschlossen, storniert oder Angebot abgelehnt. */
export const closedPhases: BauaktePhase[] = ["completed", "cancelled", "declined"];

/** Phase aus dem groben Status (ältere Server ohne „phase“). */
export const phaseFromStatus: Record<BauakteStatus, BauaktePhase> = {
	inquiry: "inquiry", planned: "planned", inProgress: "inProgress", drying: "drying", completed: "completed", cancelled: "cancelled",
};

/** Phase eines Datensatzes; ohne „phase“ (älterer Server) aus dem Status abgeleitet. */
export function phaseOf(item: { phase?: BauaktePhase | null; status?: BauakteStatus | null } | null | undefined): BauaktePhase {
	return item?.phase ?? (item?.status ? phaseFromStatus[item.status] : "ordered");
}

/**
 * Nächste sinnvolle Phasen von Hand: die folgende Phase im Ablauf (bei Anfrage auch direkt „Beauftragt“), dazu „Pausiert“ bzw.
 * zurück aus „Pausiert“ und „Angebot abgelehnt“. Abschließen und Stornieren haben eigene Knöpfe.
 */
export function nextPhases(phase: BauaktePhase): BauaktePhase[] {
	return defaultNextPhases(phase).map((p) => (phaseEnabled(p) ? p : nextEnabled(p))).filter((p): p is BauaktePhase => !!p && p !== phase)
		.filter((p, i, list) => list.indexOf(p) === i);
}

/** Nächster aktivierter Status im Ablauf ab <code>phase</code> (einschließlich); Sonderstatus ohne Ersatz. */
function nextEnabled(phase: BauaktePhase): BauaktePhase | null {
	const index = phaseFlow.indexOf(phase);
	if (index < 0) return null;
	return phaseFlow.slice(index).find(phaseEnabled) ?? null;
}

function defaultNextPhases(phase: BauaktePhase): BauaktePhase[] {
	switch (phase) {
		case "inquiry": return ["quoted", "ordered", "declined"];
		case "quoted": return ["ordered", "declined"];
		case "declined": return ["ordered"];
		case "paused": return ["planned", "inProgress"];
		case "cancelled": return [];
		case "completed": return [];
		case "review": return ["completed"];
		default: {
			const next = phaseFlow[phaseFlow.indexOf(phase) + 1];
			return [...(next ? [next] : []), "paused"];
		}
	}
}

/** Regeln der automatischen Statuswechsel (Einstellungen › Bauakten). Schlüssel wie auf dem Server (bauakte.autoPhase). */
export interface AutoPhaseRule { key: string; title: string; description: string; target: BauaktePhase; lexware: boolean }
export const autoPhaseRules: AutoPhaseRule[] = [
	{ key: "quoteSent", target: "quoted", lexware: true, title: "Angebot erstellt",
		description: "Ein Angebot wird aus EstrichONE an Lexware Office gesendet oder aus Lexware Office der Bauakte zugeordnet: Anfrage wird „Angebot erstellt“." },
	{ key: "ordered", target: "ordered", lexware: true, title: "Beauftragt",
		description: "Das Angebot ist in Lexware Office angenommen oder eine Auftragsbestätigung ist erstellt bzw. zugeordnet." },
	{ key: "quoteDeclined", target: "declined", lexware: true, title: "Angebot abgelehnt",
		description: "Alle Angebote der Bauakte sind abgelehnt, keines ist offen oder angenommen." },
	{ key: "scheduled", target: "planned", lexware: false, title: "Geplant",
		description: "Der erste Einsatz ist eingeplant: „Beauftragt“ wird „Geplant“." },
	{ key: "scheduledFromInquiry", target: "planned", lexware: false, title: "Geplant auch aus Anfrage",
		description: "Zusatz zur Regel „Geplant“: Auch eine Anfrage oder ein offenes Angebot wird mit dem ersten Einsatz „Geplant“. Nur sinnvoll, wenn Sie vor dem Auftrag keine Termine wie Aufmaß oder Erstbegehung einplanen." },
	{ key: "started", target: "inProgress", lexware: false, title: "In Ausführung",
		description: "Der erste Einsatztag ist erreicht oder jemand schreibt das Bautagebuch." },
	{ key: "siteActivity", target: "inProgress", lexware: false, title: "In Ausführung bei Fotos und Erstbegehung",
		description: "Auch das erste Foto oder die Erstbegehung vor Ort startet die Ausführung. Nicht immer eindeutig, daher zunächst aus." },
	{ key: "screedPlaced", target: "drying", lexware: false, title: "Trocknung",
		description: "In „Räume und Flächen“ sind alle Räume eingebracht." },
	{ key: "readyForCovering", target: "readyForCovering", lexware: false, title: "Belegreif",
		description: "Eine CM-Messung ergibt belegreif oder alle Räume sind belegreif." },
	{ key: "accepted", target: "accepted", lexware: false, title: "Abgenommen",
		description: "Das Abnahmeprotokoll ist unterschrieben (auch mit Vorbehalt)." },
	{ key: "invoiced", target: "invoiced", lexware: true, title: "Abgerechnet",
		description: "Eine Schlussrechnung ist im Verkauf erstellt oder eine Rechnung aus Lexware Office zugeordnet (dann ab „In Ausführung“)." },
	{ key: "paid", target: "review", lexware: true, title: "Zur Abschlussprüfung",
		description: "Alle Rechnungen sind bezahlt (ab „In Ausführung“). Abschließen bleibt Ihre Entscheidung." },
];

export const documentCategories: Record<DocumentCategory, { text: string; icon: string }> = {
	offer: { text: "Angebote", icon: "sap-icon://sales-quote" },
	order: { text: "Aufträge", icon: "sap-icon://sales-order" },
	plan: { text: "Pläne", icon: "sap-icon://draw-rectangle" },
	protocol: { text: "Protokolle", icon: "sap-icon://inspection" },
	acceptance: { text: "Abnahmen", icon: "sap-icon://approvals" },
	invoice: { text: "Rechnungen", icon: "sap-icon://receipt" },
	delivery: { text: "Lieferscheine", icon: "sap-icon://shipping-status" },
	customer: { text: "Kundendokumente", icon: "sap-icon://customer" },
	office: { text: "Büro", icon: "sap-icon://folder-blank" },
	other: { text: "Sonstiges", icon: "sap-icon://document" },
};

export const roomStatus: Record<RoomStatus, { text: string; tone: Tone }> = {
	planned: { text: "Geplant", tone: "Information" }, laid: { text: "Eingebracht", tone: "Warning" }, ready: { text: "Belegreif", tone: "Success" },
};

export const deviceStatus: Record<DeviceStatus, { text: string; tone: Tone }> = {
	pending: { text: "Wartet auf Freigabe", tone: "Warning" }, active: { text: "Freigegeben", tone: "Success" },
	locked: { text: "Gesperrt", tone: "Error" }, retired: { text: "Entfernt", tone: "None" },
};

export const ticketStatus: Record<TicketStatus, { text: string; tone: Tone }> = {
	new: { text: "Neu", tone: "Information" }, inProgress: { text: "In Bearbeitung", tone: "Information" },
	waitingForReporter: { text: "Warten auf Anwenderinfo", tone: "Warning" }, waitingForSupport: { text: "Warten auf Support", tone: "Error" }, resolved: { text: "Gelöst", tone: "Success" }, closed: { text: "Geschlossen", tone: "None" },
};
export const ticketCategories: Record<TicketCategory, string> = {
	signIn: "Anmeldung", sync: "Synchronisation", appError: "App-Fehler", deviceDefect: "Gerät defekt", officeIt: "Drucker/Büro-IT",
	access: "Zugang/Rechte", other: "Sonstiges",
};
export const ticketPriorities: Record<TicketPriority, { text: string; tone: Tone }> = {
	low: { text: "Niedrig", tone: "None" }, normal: { text: "Normal", tone: "Information" }, high: { text: "Hoch", tone: "Warning" },
	urgent: { text: "Dringend", tone: "Error" },
};

const eventTexts: Record<string, string> = {
	created: "hat das Problem gemeldet", status: "hat den Status geändert", assignee: "hat die Zuständigkeit geändert",
	priority: "hat die Priorität geändert", category: "hat die Kategorie geändert",
};
/** Ereignisse speichern die C#-Namen (`InProgress`), die API liefert sonst camelCase. */
const camel = (value: string) => value.charAt(0).toLowerCase() + value.slice(1);

export function describeTicketEvent(kind: string, to: string | null): string {
	const base = eventTexts[kind] ?? kind;
	if (kind === "status" && to) {
		return `${base}: ${ticketStatus[camel(to) as TicketStatus]?.text ?? to}`;
	}
	if (kind === "priority" && to) {
		return `${base}: ${ticketPriorities[camel(to) as TicketPriority]?.text ?? to}`;
	}
	return base;
}

export const inquiryStatus: Record<InquiryStatus, { text: string; tone: Tone }> = {
	open: { text: "Offen", tone: "Information" }, inProgress: { text: "In Bearbeitung", tone: "Warning" },
	converted: { text: "Bauakte erstellt", tone: "Success" }, cancelled: { text: "Abgebrochen", tone: "None" },
};
export const callSources: Record<CallSource, string> = { phone: "Telefon", email: "E-Mail", website: "Website", personal: "Persönlich", other: "Sonstiges" };
export const callPriorities: Record<CallPriority, string> = { low: "Niedrig", normal: "Normal", high: "Hoch" };

export const materialCategories: Record<MaterialCategory, string> = {
	screed: "Estrichmörtel", binder: "Bindemittel", aggregate: "Zuschlag (Sand/Kies)", insulation: "Dämmung", membrane: "Folie / Abdeckung",
	edgeStrip: "Randdämmstreifen", additive: "Zusatzmittel / Fasern", other: "Sonstiges",
};
export const orderStatus: Record<OrderStatus, { text: string; tone: Tone }> = {
	draft: { text: "Entwurf", tone: "None" }, ordered: { text: "Bestellt", tone: "Information" }, confirmed: { text: "Bestätigt", tone: "Information" },
	partiallyDelivered: { text: "Teilweise geliefert", tone: "Warning" }, delivered: { text: "Geliefert", tone: "Success" }, cancelled: { text: "Storniert", tone: "Error" },
};
/** Stand einer angeforderten Position (Materialanforderung). */
export const requestStatus: Record<MaterialRequestStatus, { text: string; tone: Tone }> = {
	requested: { text: "Angefordert", tone: "Information" }, fromStock: { text: "Aus Lager bereitgestellt", tone: "Success" },
	ordered: { text: "Bestellt", tone: "Warning" }, delivered: { text: "Geliefert", tone: "Success" }, done: { text: "Erledigt", tone: "None" },
	rejected: { text: "Abgelehnt", tone: "Error" },
};
/** Lieferziel einer Bestellung. */
export const deliveryTargets: Record<DeliveryTarget, string> = { site: "Baustelle", warehouse: "Lager", other: "Andere Adresse" };
/** Übliche Einheiten im Estrichbau; frei erweiterbar. */
export const units = ["t", "m³", "Sack", "Palette", "m²", "lfm", "Rolle", "Stk", "kg", "l", "Eimer"];
export const deliveryWindows = ["6 bis 7 Uhr", "7 bis 8 Uhr", "8 bis 10 Uhr", "vormittags", "nachmittags", "nach telefonischer Absprache"];

export const assignmentKinds: Record<AssignmentKind, { text: string; color: string; icon: string; activity: string }> = {
	screed: { text: "Estrich / Ausführung", color: "#0B2D5B", icon: "sap-icon://building", activity: "Estrich einbringen" },
	initialInspection: { text: "Erstbegehung", color: "#7C3AED", icon: "sap-icon://inspection", activity: "Erstbegehung" },
	secondInspection: { text: "Zweitbegehung", color: "#9F67FF", icon: "sap-icon://search", activity: "Zweitbegehung" },
	cmMeasurement: { text: "CM-Messung", color: "#0891B2", icon: "sap-icon://lab", activity: "CM-Messung" },
	acceptance: { text: "Abnahme", color: "#16A34A", icon: "sap-icon://approvals", activity: "Abnahme" },
	survey: { text: "Aufmaß", color: "#CA8A04", icon: "sap-icon://measure", activity: "Aufmaß" },
	check: { text: "Kontrolle", color: "#EA580C", icon: "sap-icon://wrench", activity: "Kontrolle" },
	customerAppointment: { text: "Kundentermin", color: "#DB2777", icon: "sap-icon://customer", activity: "Kundentermin" },
	delivery: { text: "Lieferung", color: "#64748B", icon: "sap-icon://shipping-status", activity: "Lieferung" },
	other: { text: "Sonstiges", color: "#94A3B8", icon: "sap-icon://overflow", activity: "" },
};

/** Module, ohne die eine Terminart nicht angeboten wird (Einstellungen › Module). */
const assignmentKindModules: Partial<Record<AssignmentKind, string>> = { initialInspection: "inspections" };

/**
 * Terminarten zur Auswahl (Dialog, Filter, Legende): ohne die Arten abgeschalteter Module, z. B. „Erstbegehung“ ohne das Modul
 * Erstbegehung. <paramref name="keep"/>: die Art eines vorhandenen Termins bleibt wählbar.
 */
export function offeredAssignmentKinds(moduleOn: (key: string) => boolean, keep?: string | null): [AssignmentKind, (typeof assignmentKinds)[AssignmentKind]][] {
	return (Object.entries(assignmentKinds) as [AssignmentKind, (typeof assignmentKinds)[AssignmentKind]][])
		.filter(([key]) => key === keep || !assignmentKindModules[key] || moduleOn(assignmentKindModules[key]!));
}

export const absenceKinds: Record<string, string> = {
	vacation: "Urlaub", sick: "Krank", training: "Schulung", other: "Sonstiges", specialLeave: "Sonderurlaub", school: "Berufsschule",
};

/** Bezeichnung und Farbe einer neutralen Abwesenheit (Art ausgeblendet, Datenschutz). */
export const absentText = "Abwesend";
export const absentColor = "#9E9E9E";

/**
 * Bezeichnung einer Abwesenheit: Ohne Recht „Abwesenheitsgründe sehen“ liefert der Server fremde Abwesenheiten neutral („masked“),
 * dann immer „Abwesend“; sonst die Grundart.
 */
export function absenceLabel(a: { kind: string; masked?: boolean | null }): string {
	return a.masked ? absentText : absenceKinds[a.kind] ?? a.kind;
}

/** CSS-Klasse einer Abwesenheit: neutrale Abwesenheiten grau (eoAbs-masked), sonst je Grundart. */
export function absenceClass(a: { kind: string; masked?: boolean | null }): string {
	return a.masked ? "eoAbs-masked" : `eoAbs-${a.kind}`;
}
export const resourceKinds: Record<string, string> = { vehicle: "Fahrzeug", pump: "Pumpe", machine: "Maschine" };

export const checkTitles: Record<string, string> = {
	substrate: "Untergrund tragfähig, eben und sauber",
	edgeInsulation: "Randdämmstreifen vorhanden",
	heatingPressureTest: "Fußbodenheizung abgedrückt",
	access: "Zufahrt und Pumpenstandort",
	utilities: "Wasser und Strom vorhanden",
};
export const checkResults: Record<string, { text: string; tone: Tone }> = {
	ok: { text: "In Ordnung", tone: "Success" }, notOk: { text: "Mangel", tone: "Warning" }, notApplicable: { text: "Entfällt", tone: "None" },
};
export const binderNames: Record<string, string> = { cement: "Zementestrich (CT)", calciumSulfate: "Calciumsulfatestrich (CA)" };

/** Ergebnis der Erstbegehung in einem Wort, wie im Protokoll. */
export function inspectionResult(i: { notRequired: boolean; checks: Record<string, string> }): { text: string; tone: Tone } {
	if (i.notRequired) {
		return { text: "Nicht notwendig", tone: "None" };
	}
	return Object.values(i.checks).includes("notOk")
		? { text: "Mit Mängeln, Klärung erforderlich", tone: "Warning" }
		: { text: "Bestanden / freigegeben", tone: "Success" };
}

/** Bekannte Ereignisse des Protokolls. */
export const auditTexts: Record<string, string> = {
	"auth.login.succeeded": "Anmeldung", "auth.login.failed": "Anmeldung fehlgeschlagen", "auth.login.locked_out": "Konto vorübergehend gesperrt",
	"auth.login.attack_detected": "Angriff auf Anmeldung erkannt", "auth.logout": "Abmeldung",
	"auth.refresh.reused": "Wiederverwendetes Sitzungs-Token (Sitzung beendet)", "auth.refresh.recovered": "Sitzung nach Verbindungsabbruch fortgesetzt",
	"auth.password.changed": "Passwort geändert", "auth.session.revoked": "Sitzung beendet", "auth.session.revoked_all": "Alle Sitzungen beendet",
	"auth.two_factor.enabled": "Zwei-Faktor-Anmeldung eingeschaltet", "auth.two_factor.disabled": "Zwei-Faktor-Anmeldung ausgeschaltet",
	"auth.two_factor.reset": "Zwei-Faktor-Anmeldung zurückgesetzt", "auth.two_factor.recovery_codes_renewed": "Wiederherstellungscodes erneuert",
	"auth.two_factor.recovery_code_used": "Wiederherstellungscode verwendet",
	"documents.approval_requested": "Freigabe angefordert", "documents.approved": "Dokument freigegeben", "documents.rejected": "Freigabe abgelehnt",
	"documents.approval_cancelled": "Freigabeanfrage zurückgezogen", "catalog.saved": "Stammdaten gespeichert", "catalog.deleted": "Stammdaten gelöscht",
	"valueList.saved": "Werteliste gespeichert", "valueList.deleted": "Werteliste: Eintrag gelöscht", "formSchema.saved": "Formular gespeichert",
	"access.role.saved": "Rolle gespeichert", "access.role.deleted": "Rolle gelöscht", "bauakte.report_printed": "Bauakte als PDF erstellt",
	"users.created": "Benutzer angelegt", "users.updated": "Benutzer geändert", "users.password_reset": "Passwort zurückgesetzt",
	"users.activated": "Benutzer aktiviert", "users.deactivated": "Benutzer deaktiviert", "users.unlocked": "Sperre nach Fehlversuchen aufgehoben", "users.letter_printed": "Zugangsbrief gedruckt",
	"access.user_roles.changed": "Rollen geändert",
	"devices.registered": "Gerät registriert", "devices.attached": "Gerät verknüpft", "devices.enrollment_code_created": "Einrichtungscode erzeugt",
	"devices.enrollment_code_rejected": "Einrichtungscode abgelehnt", "devices.approved": "Gerät freigegeben", "devices.locked": "Gerät gesperrt",
	"devices.unlocked": "Gerät entsperrt", "devices.retired": "Gerät entfernt", "devices.wipe": "Gerät gelöscht (Fernlöschung)",
	"backup.run_requested": "Sicherung angefordert", "backup.settings_changed": "Sicherungseinstellungen geändert",
	"backup.restore_requested": "Wiederherstellung angefordert", "backup.emergency_sheet_downloaded": "Notfallblatt heruntergeladen",
	"backup.target.paired": "Backup-Ziel gekoppelt", "backup.target.removed": "Backup-Ziel entfernt",
	"backup.target.recovery_downloaded": "Notfallzugang des Backup-Ziels heruntergeladen",
	"backup.mirror.created": "Backup-Ziel, das zieht, angelegt", "backup.mirror.paired": "Backup-Ziel, das zieht, gekoppelt",
	"backup.mirror.removed": "Backup-Ziel, das zieht, entfernt", "setup.completed": "Ersteinrichtung abgeschlossen",
	"bauakte.created": "Bauakte angelegt", "bauakte.updated": "Bauakte geändert", "bauakte.deleted": "Bauakte gelöscht",
	"bauakte.status_changed": "Status der Bauakte geändert", "bauakte.note_added": "Notiz hinzugefügt", "bauakte.file_added": "Datei hinzugefügt",
	"bauakte.workitem_created": "Aufgabe oder Mangel angelegt", "bauakte.workitem_done": "Aufgabe oder Mangel erledigt",
	"bauakte.diary_added": "Bautagebuch-Eintrag", "bauakte.inspection_added": "Begehung erfasst", "bauakte.room_added": "Raum hinzugefügt",
	"bauakte.members_changed": "Beteiligte Mitarbeiter geändert", "bauakte.parties_changed": "Projektbeteiligte geändert",
	"bauakte.acceptance_added": "Abnahme erfasst", "bauakte.acceptance_completed": "Abnahme abgeschlossen",
	"bauakte.acceptance_link_sent": "Abnahme-Link an Kunden gesendet", "bauakte.acceptance_customer_approved": "Abnahme vom Kunden bestätigt",
	"bauakte.acceptance_customer_rejected": "Abnahme vom Kunden abgelehnt",
	"bauakte.confirmation_requested": "Bestätigung per E-Mail angefordert", "bauakte.confirmation_resent": "Bestätigung erneut gesendet",
	"bauakte.confirmation_opened": "Bestätigungslink geöffnet", "bauakte.confirmation_confirmed": "Dokument per E-Mail-Link bestätigt",
	"bauakte.confirmation_rejected": "Bestätigung abgelehnt", "bauakte.confirmation_revoked": "Bestätigung widerrufen",
	"bauakte.confirmation_invalidated": "Bestätigung ungültig (Dokument geändert)", "confirmation.link_denied": "Bestätigungslink abgelehnt",
	"confirmation.settings_changed": "Einstellungen der Bestätigungen geändert",
	"archive.paired": "Archivserver gekoppelt", "archive.unpaired": "Archivserver entkoppelt", "archive.rules.changed": "Archivregeln geändert",
	"archive.verified": "Archiv geprüft", "archive.exported": "Export für Betriebsprüfer erstellt", "archive.bauakte_queued": "Bauakte zur Archivierung vorgemerkt",
	"archive.dossier.archive": "Akte archiviert", "archive.dossier.restore": "Akte aus dem Archiv zurückgeholt",
	"archive.dossier.unlocked": "Archivierte Akte entsperrt", "archive.dossier.unlock_failed": "Entsperren einer Akte fehlgeschlagen",
	"chat.conversation_created": "Chat angelegt", "chat.conversation_deleted": "Chat gelöscht", "chat.group_changed": "Chatgruppe geändert",
	"chat.group_left": "Chatgruppe verlassen", "chat.message_deleted": "Chatnachricht gelöscht", "chat.settings_saved": "Chat-Einstellungen gespeichert",
	"chat.data_exported": "Chatdaten exportiert", "chat.data_erased": "Chatdaten gelöscht", "chat.user_blocked": "Chat-Benutzer blockiert",
	"chat.user_unblocked": "Chat-Benutzer freigegeben",
	"company.logo_changed": "Firmenlogo geändert", "company.logo_removed": "Firmenlogo entfernt", "settings.saved": "Systemeinstellungen gespeichert",
	"contacts.mailing": "Serienbrief erstellt", "mail.settings.changed": "E-Mail-Konto geändert", "mail.test": "Testmail gesendet",
	"notices.announcement_created": "Ankündigung angelegt", "notices.announcement_updated": "Ankündigung geändert",
	"notices.announcement_deleted": "Ankündigung gelöscht", "notices.maintenance_set": "Wartung geplant oder gestartet",
	"notices.maintenance_ended": "Wartung beendet", "notifications.sent": "Nachricht gesendet",
	"notifications.settings_saved": "Benachrichtigungseinstellungen gespeichert",
	"files.offload.paired": "Storage gekoppelt", "files.offload.unpaired": "Storage entkoppelt", "files.offload.settings_changed": "Regeln der Auslagerung geändert",
	"files.offload.started": "Dateien ausgelagert", "files.offload.recalled": "Dateien zurückgeholt",
	"files.offload.recovery_requested": "Wiederherstellung vom Storage angefordert", "files.storage_optimization_started": "Nachverdichten gestartet",
	"peer.update.requested": "Fernaktualisierung angefordert", "peer.update.auto_changed": "Automatische Aktualisierung umgestellt",
	"peer.update.succeeded": "Fernaktualisierung erfolgreich", "peer.update.failed": "Fernaktualisierung fehlgeschlagen",
	"peer.update.rolled_back": "Fernaktualisierung zurückgerollt",
	"fuel.receipt_created": "Tankbeleg erfasst", "fuel.receipt_changed": "Tankbeleg geändert", "fuel.receipt_deleted": "Tankbeleg gelöscht",
	"fuel.receipt_check": "Tankbeleg freigegeben", "fuel.receipt_reject": "Tankbeleg abgelehnt", "fuel.receipt_settle": "Tankbeleg erstattet bzw. gebucht",
	"fuel.receipt_reopen": "Tankbeleg wieder geöffnet",
	"lexware.settings_changed": "Lexware Office: Einstellungen geändert", "lexware.contact_linked": "Kunde mit Lexware Office verknüpft",
	"lexware.contact_created": "Kunde in Lexware Office angelegt", "lexware.contact_imported": "Kunde aus Lexware Office übernommen",
	"lexware.contacts_bulk_imported": "Kunden aus Lexware Office gesammelt übernommen",
	"lexware.contact_unlinked": "Verknüpfung mit Lexware Office gelöst", "lexware.contacts_linked_bulk": "Eindeutige Treffer mit Lexware Office verknüpft",
	"lexware.voucher_assigned": "Beleg aus Lexware Office der Bauakte zugeordnet", "lexware.voucher_unassigned": "Zuordnung des Belegs gelöst", "lexware.sync_changed": "Abgleich mit Lexware Office für Kunden umgestellt",
	"lexware.sync_enabled_bulk": "Abgleich mit Lexware Office für mehrere Kunden eingeschaltet",
	"lexware.contact_synced": "Kundendaten mit Lexware Office abgeglichen", "lexware.customers_synced": "Kundenabgleich mit Lexware Office",
	"lexware.customers_reconciled": "Kunden nächtlich mit Lexware Office abgeglichen (Lexware Office hat Vorrang)", "lexware.customers_removed": "In Lexware Office gelöschte Kunden entfernt", "lexware.contact_gone_kept": "In Lexware gelöscht, Kunde wegen Bauakten erhalten", "lexware.customer_deletions_blocked": "Löschungen aus Lexware Office wegen der Sicherheitsgrenze angehalten", "materials.bulk_removed": "Mehrere Artikel gelöscht oder inaktiv gesetzt",
	"lexware.articles_synced": "Artikel mit Lexware Office abgeglichen", "lexware.article_synced": "Artikel nach Lexware Office übertragen",
	"lexware.article_created": "Artikel in Lexware Office angelegt", "lexware.article_imported": "Artikel aus Lexware Office übernommen",
	"lexware.materials_synced": "Materialabgleich mit Lexware Office", "lexware.material_synced": "Material mit Lexware Office abgeglichen",
	"lexware.material_created": "Material in Lexware Office angelegt", "lexware.material_linked": "Material mit Lexware Office verknüpft",
	"lexware.material_unlinked": "Verknüpfung des Materials mit Lexware Office gelöst", "lexware.materials_imported": "Material aus Lexware Office übernommen",
	"lexware.article_linked": "Artikel mit Lexware Office verknüpft", "lexware.quotation_sent": "Angebot als Entwurf an Lexware Office gesendet", "lexware.sales_sent": "Verkaufsbeleg an Lexware Office gesendet",
	"lexware.sales_finalized": "Verkaufsbeleg in Lexware Office festgeschrieben", "lexware.sales_discarded": "Verkaufsbeleg in EstrichONE verworfen",
	"lexware.tax_types_checked": "Lexware Office: erlaubte Steuerarten geprüft", "bauakte.lexware_auto_assigned": "Beleg aus Lexware Office automatisch zugeordnet",
	"lexware.quotation_discarded": "Angebotsentwurf verworfen", "bauakte.review_requested": "Zur Abschlussprüfung gestellt",
	"bauakte.review_dismissed": "Abschlussprüfung zurückgestellt",
	"bauakte.material_requested": "Material angefordert", "bauakte.material_decided": "Materialanforderung disponiert",
	"bauakte.material_ordered": "Angefordertes Material bestellt", "bauakte.material_delivered": "Angefordertes Material geliefert",
	"bauakte.order_created": "Bestellung angelegt", "bauakte.order_sent": "Bestellung per E-Mail gesendet",
	"bauakte.order_status": "Status einer Bestellung geändert", "bauakte.order_received": "Wareneingang erfasst",
	"bauakte.purchase_assigned": "Eingangsbeleg der Bauakte zugeordnet", "bauakte.purchase_unassigned": "Zuordnung des Eingangsbelegs gelöst",
	"bauakte.purchase_uploaded": "Eingangsbeleg hochgeladen", "lexware.purchase_sent": "Eingangsbeleg an Lexware Office übergeben",
};
export const auditGroups = [
	{ key: "auth.", text: "Anmeldung und Sitzungen" }, { key: "bauakte.", text: "Bauakten" }, { key: "users.", text: "Benutzer" },
	{ key: "access.", text: "Rollen und Rechte" }, { key: "devices.", text: "Geräte" }, { key: "backup.", text: "Sicherung" },
	{ key: "archive.", text: "Archiv" }, { key: "files.", text: "Dateien und Speicher" }, { key: "chat.", text: "Chat" },
	{ key: "notifications.", text: "Nachrichten" }, { key: "notices.", text: "Hinweise und Wartung" }, { key: "mail.", text: "E-Mail" },
	{ key: "settings.", text: "Systemeinstellungen" }, { key: "company.", text: "Firmendaten" }, { key: "peer.", text: "Zusatzserver" },
	{ key: "setup.", text: "Einrichtung" }, { key: "documents.", text: "Dokumentfreigaben" }, { key: "catalog.", text: "Stammdaten" },
	{ key: "fuel.", text: "Tankbelege" }, { key: "lexware.", text: "Lexware Office" },
];
/** Bereich (erster Teil des Ereignisses) als Kurztext für die Spalte „Bereich“. */
export const auditAreas: Record<string, string> = {
	auth: "Anmeldung", bauakte: "Bauakte", users: "Benutzer", access: "Rechte", devices: "Geräte", backup: "Sicherung", archive: "Archiv",
	files: "Dateien", chat: "Chat", notifications: "Nachrichten", notices: "Hinweise", mail: "E-Mail", settings: "Einstellungen",
	company: "Firmendaten", peer: "Zusatzserver", setup: "Einrichtung", documents: "Dokumente", catalog: "Stammdaten", valueList: "Stammdaten",
	formSchema: "Stammdaten", contacts: "Kontakte", fuel: "Tankbelege", lexware: "Lexware Office",
};
/** Bezeichnungen der Detailfelder im Protokoll. */
export const auditDetailLabels: Record<string, string> = {
	client: "Zugang", kind: "Art", result: "Ergebnis", signed: "unterschrieben", day: "Tag", notRequired: "nicht erforderlich", count: "Anzahl",
	name: "Name", role: "Rolle", change: "Änderung", to: "neu", from: "bisher", auto: "automatisch", trigger: "Auslöser", crew: "Kolonne",
	members: "Mitglieder", enabled: "aktiv", showPreview: "Vorschau", retentionDays: "Aufbewahrung (Tage)", editWindowMinutes: "Bearbeiten (Minuten)",
	attachmentsEnabled: "Anhänge", workersCanChatEachOther: "Mitarbeiter untereinander", assignee: "an", host: "Server", audience: "Empfänger",
	recipients: "Personen", address: "Adresse", fingerprint: "Fingerabdruck", reason: "Grund", user: "Benutzer", userName: "Anmeldename",
	roles: "Rollen", title: "Titel", version: "Version", autoUpdate: "automatisch", status: "Status", message: "Meldung", files: "Dateien",
	bytes: "Größe", number: "Nummer", email: "E-Mail", device: "Gerät", platform: "Plattform", target: "Ziel",
	generated: "automatisch erzeugt", active: "aktiv", admins: "Administratoren", adminsMayWork: "Administratoren arbeiten weiter",
	announcementOnly: "nur Ankündigung", apns: "Apple Push", attachments: "Anhänge", automatic: "automatisch", bauakte: "Bauakte", by: "durch",
	code: "Code", comment: "Kommentar", conversation: "Unterhaltung", dailyTime: "täglich um", emailed: "per E-Mail", endsAt: "bis",
	expires: "gültig bis", fields: "Felder", fileId: "Datei", hours: "Stunden", incrementalEveryHours: "Zwischensicherung (Stunden)",
	installed: "installiert", ip: "IP-Adresse", keep: "Aufbewahrung", key: "Schlüssel", label: "Bezeichnung", list: "Liste", login: "Anmeldung",
	memberships: "Mitgliedschaften", messages: "Nachrichten", notifyAdmins: "Administratoren benachrichtigen", ok: "in Ordnung", parts: "Teile",
	photos: "Fotos", previous: "bisher", queued: "vorgemerkt", removed: "entfernt", renamed: "umbenannt", requireBackup: "Sicherungskopie nötig",
	scope: "Umfang", sender: "Absender", severity: "Dringlichkeit", source: "Quelle", startsAt: "ab", subject: "Betreff",
	thresholdPercent: "Schwelle (%)", via: "über", webPush: "Web Push", added: "hinzugefügt", amount: "Betrag",
	apiKey: "API-Schlüssel", lexwareSync: "Mit Lexware Office abgleichen", newCustomersSync: "Neue Kunden abgleichen", customer: "Kunde", baseUrl: "Basis-URL", lexwareContact: "Lexware-Kontakt", lexwareNumber: "Kundennummer in Lexware", duplicatesIgnored: "Mögliche Dubletten bestätigt",
	direction: "Richtung", changeSync: "Änderungsabgleich", articleSync: "Artikelabgleich", imported: "übernommen", created: "angelegt",
	statusOnQuotationAccepted: "Regel Angebot angenommen", statusOnInvoicesPaid: "Regel Rechnungen bezahlt", lexwareId: "ID in Lexware Office", adopted: "vorhandenes Angebot übernommen",
};
/** Werte im Protokoll (Aufzählungen des Servers). */
export const auditDetailValues: Record<string, string> = {
	true: "ja", false: "nein", LexwareQuotationAccepted: "Angebot in Lexware Office angenommen", Both: "beide Richtungen", ToLexware: "nur nach Lexware Office", FromLexware: "nur nach EstrichONE", Off: "aus", Photo: "Foto", Video: "Video", Document: "Dokument", Plan: "Plan", Accepted: "abgenommen",
	AcceptedWithReservations: "mit Vorbehalt", Rejected: "abgelehnt", Planned: "geplant", InProgress: "in Ausführung", Completed: "abgeschlossen",
	Invoiced: "abgerechnet", Archived: "archiviert", Inquiry: "Anfrage", Offer: "Angebot", OnHold: "pausiert", Cancelled: "storniert",
	Task: "Aufgabe", Defect: "Mangel", InitialInspection: "Erstbegehung", SecondInspection: "Zweitbegehung", Acceptance: "Abnahme",
	Architect: "Architekt", Client: "Bauherr", SiteManager: "Bauleiter", SiteContact: "Ansprechpartner vor Ort", Planner: "Planer",
	GeneralContractor: "Generalunternehmer", Supplier: "Lieferant", Subcontractor: "Nachunternehmer", Other: "Sonstige",
	Drying: "Trocknung", Refused: "verweigert", roleChanged: "Rolle geändert", updated: "geändert", primary: "Hauptkontakt",
	Pool: "Pool-Gerät", Personal: "persönliches Gerät",
	added: "hinzugefügt", removed: "entfernt", changed: "geändert", group: "Gruppe", direct: "Direktnachricht", Web: "Web", web: "Web",
	ios: "iOS", android: "Android", windows: "Windows",
};
export function auditTone(action: string): Tone {
	if (action.includes("failed") || action.includes("reused") || action.includes("locked")) return "Error";
	if (action.startsWith("users.") || action.startsWith("access.")) return "Warning";
	if (action.startsWith("auth.") || action.startsWith("bauakte.")) return "Information";
	return "None";
}

/** Auswahllisten aus Bezeichnungen. */
export function options<K extends string>(labels: Record<K, string | { text: string }>): { key: K; text: string }[] {
	return (Object.keys(labels) as K[]).map((key) => {
		const label = labels[key];
		return { key, text: typeof label === "string" ? label : label.text };
	});
}

/** Ein Schritt des Statusflusses in der Bauakte. */
export interface PhaseStep {
	key: BauaktePhase; text: string; icon: string; tone: Tone; description: string; state: "done" | "current" | "todo"; last: boolean;
	/** Sonderstatus (Pausiert, Angebot abgelehnt, Storniert): eigener Schritt außerhalb des üblichen Ablaufs. */
	special: boolean;
	/** Beschriftung unter dem Kreis; lange Wörter mit weichem Trennstrich, damit elf Schritte in eine Zeile passen. */
	label: string;
	/** Zustand für Screenreader, z. B. „erledigt“. */
	stateText: string;
}

/** Weiche Trennstellen für die Beschriftung im Statusfluss. */
const stepLabels: Partial<Record<BauaktePhase, string>> = {
	review: "Zur Abschluss\u00ADprüfung", inProgress: "In Aus\u00ADführung", readyForCovering: "Beleg\u00ADreif", completed: "Abge\u00ADschlossen",
	accepted: "Abge\u00ADnommen", invoiced: "Abge\u00ADrechnet", declined: "Angebot abge\u00ADlehnt",
};

/** Phasen, die vor einem abgelehnten Angebot erledigt waren. */
const declinedDone: BauaktePhase[] = ["inquiry", "quoted"];

/**
 * Statusfluss für die Anzeige: üblicher Ablauf mit erledigten, aktuellen und folgenden Schritten. Eine Sonderphase (Pausiert,
 * Angebot abgelehnt, Storniert) erscheint als eigener, hervorgehobener Schritt am Ende; bei „Angebot abgelehnt“ gelten Anfrage
 * und Angebot als erledigt, sonst ist unbekannt, wie weit der Ablauf war.
 */
export function phaseSteps(phase: BauaktePhase): PhaseStep[] {
	// Nur aktivierte Status; der aktuelle bleibt sichtbar, auch wenn er deaktiviert ist.
	const flow = visiblePhases(phase, phaseFlow);
	const index = flow.indexOf(phase);
	const keys: BauaktePhase[] = index >= 0 ? flow : [...flow, phase];
	return keys.map((key, i) => {
		const info = bauaktePhase[key];
		const special = index < 0 && key === phase;
		const state = key === phase ? "current" : (index >= 0 && i < index) || (phase === "declined" && declinedDone.includes(key)) ? "done" : "todo";
		const stateText = special ? "Sonderstatus, aktueller Status" : state === "current" ? "aktueller Status" : state === "done" ? "erledigt" : "noch offen";
		return { key, text: info.text, icon: info.icon, tone: info.tone, description: info.description, state, last: i === keys.length - 1, special,
			label: stepLabels[key] ?? info.text, stateText };
	});
}

/** Beschriftung der Knöpfe „Nächster Schritt“: Handlung statt Zustand, wo es verständlicher ist. */
export function nextPhaseAction(phase: BauaktePhase): string {
	switch (phase) {
		case "paused": return "Pausieren";
		case "completed": return "Abschließen";
		case "declined": return "Angebot abgelehnt";
		default: return bauaktePhase[phase].text;
	}
}

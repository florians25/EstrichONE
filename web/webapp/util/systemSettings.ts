/**
 * Einstellungen der Installation (Einstellungen → System), einmal je Sitzung geladen. Fehlt die Verbindung, gelten
 * die Standards – die Oberfläche bleibt benutzbar.
 */
import { get, put } from "./api";
import type { AppUpdateSettings } from "./appUpdates";

export interface SystemSettings {
	session: { idleHours: number; rememberDays: number; deviceIdleDays: number; requireTwoFactorForAdmins?: boolean };
	map: {
		tileUrl: string; attribution: string; maxZoom: number;
		/** Standort aus der Baustellenadresse (Nominatim-kompatibler Dienst); ältere Server liefern die Felder nicht. */
		geocodingEnabled?: boolean; geocoderUrl?: string; geocoderCountries?: string | null;
		/** Wetter auf der Startseite der Apps; ältere Server liefern das Feld nicht. */
		weatherEnabled?: boolean;
	};
	numbering: { bauaktePattern: string; customerPattern: string };
	bauakte: {
		assignCreator: boolean; warnMissingInspection: boolean; defaultTemplateId: string | null;
		/** Anlageprotokoll nach dem Anlegen erzeugen (Protokolle / Anlage); ältere Server liefern es nicht (dort kein Anlageprotokoll). */
		creationProtocol?: boolean;
		/** Früher „Geplant → In Ausführung“; nur noch Ausgangswert für autoPhase. */
		autoStart: "manual" | "firstAssignmentDay" | "firstSiteActivity" | "both"; autoCompleteAfterAcceptance: boolean; acceptanceLinkDays: number;
		/** Automatische Statuswechsel je Regel (Schlüssel wie autoPhaseRules in labels.ts). */
		autoPhase?: Record<string, boolean> | null;
		/** Deaktivierte Status (Statuskonfiguration); leer: alle aktiviert. Pflichtstatus entfernt der Server. */
		disabledPhases?: string[] | null;
		/** Aktivierte Status in Ablaufreihenfolge (vom Server berechnet; ältere Server liefern es nicht). */
		enabledPhases?: string[];
		/** Auf diesem Server vorerst deaktivierte Status (Serverschalter, z. B. Trocknung und Belegreif); nicht wählbar, nicht gespeichert. */
		unavailablePhases?: string[] | null;
	};
	/** Materialstamm neben Lexware Office wieder einblenden; Bestellungen: Material ausschließlich aus Lexware Office, freie Positionen. */
	materials?: { showMaterialMasterWithLexware: boolean; ordersFromLexwareOnly?: boolean; allowFreeOrderLines?: boolean };
	/** Lager (Hauptlager): wie Firmensitz oder eigene Anschrift; ältere Server liefern es nicht. */
	warehouse?: WarehouseSettings;
	approvals: { defaultDueDays: number; defaultRoleId: string | null; requireCommentOnApprove: boolean };
	notifications: { approvalRequested: boolean; approvalDecided: boolean; helpdeskUpdates: boolean; newUserLetterByEmail: boolean };
	appearance: { defaultTheme: string; density: "compact" | "cozy"; showCompanyLogo: boolean };
	pdf: {
		showCompanyLogo: boolean; showEstrichOneLogo: boolean; accentColor: string; footerText: string | null; photosPerRow: number;
		/** Briefbogen: Absenderzeile, Fußzeilenspalten Kontakt, Steuerdaten und Bankverbindung (leer: Spalte entfällt). */
		showSenderLine?: boolean; showBarcodes?: boolean; fax?: string | null; vatId?: string | null; taxNumber?: string | null;
		registerCourt?: string | null; registerNumber?: string | null; managingDirectors?: string | null;
		bankName?: string | null; iban?: string | null; bic?: string | null;
	};
	/** Abschaltbare Module (Einstellungen › Module); Ändern über PUT settings/modules. */
	modules: Record<string, boolean>;
	media: { photoQuality: number; photoMaxEdge: number; keepOriginalPhotos: boolean; optimizePdfs: boolean };
	/** App-Updates (Verwaltung › App-Updates). */
	appUpdates?: AppUpdateSettings;
	/** Kalender: Einladungen und Zusagen verwenden (Standard aus: Teilnehmer sind nur zugeordnet); ältere Server liefern es nicht. */
	calendar?: { invitationsEnabled: boolean };
	/** Planung: Standard-Tagesarbeitszeit (HH:mm:ss, Vorgabe 06:30 bis 15:00), Pausenregel „law“ (§ 4 ArbZG). */
	planning?: { dayStart: string; dayEnd: string; breakRule?: string };
	/** Archivserver/Backup-Ziele: Ausfall erst nach so vielen Minuten ohne Verbindung melden (0–60, Standard 3). */
	monitoring?: { outageGraceMinutes: number };
}

/** Lager: Abholort der Kommissionierliste, Ziel „Lieferung ins Lager“, Ausgangspunkt auf der Baustellenkarte. */
export interface WarehouseSettings {
	useCompanyAddress: boolean;
	name: string | null;
	street: string | null;
	postalCode: string | null;
	city: string | null;
	phone: string | null;
	contactName: string | null;
	hours: string | null;
	latitude: number | null;
	longitude: number | null;
}

/** Wirksames Lager (GET company/warehouse): eigene Anschrift oder die des Firmensitzes. */
export interface WarehouseLocation {
	name: string;
	atCompanyAddress: boolean;
	street: string | null;
	postalCode: string | null;
	city: string | null;
	phone: string | null;
	contactName: string | null;
	hours: string | null;
	latitude: number | null;
	longitude: number | null;
}

export interface SystemSettingsResponse {
	settings: SystemSettings;
	version: number;
}

export const DEFAULT_TILES = {
	tileUrl: "https://tile.openstreetmap.org/{z}/{x}/{y}.png",
	attribution: '© <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>-Mitwirkende',
	maxZoom: 19,
};

let loaded: Promise<SystemSettingsResponse | null> | null = null;

export function loadSystemSettings(force = false): Promise<SystemSettingsResponse | null> {
	if (force) loaded = null;
	loaded ??= get<SystemSettingsResponse>("settings").catch(() => {
		loaded = null;
		return null;
	});
	return loaded;
}

export async function saveSystemSettings(settings: SystemSettings, version: number): Promise<SystemSettingsResponse> {
	const saved = await put<SystemSettingsResponse>("settings", { settings, version });
	loaded = Promise.resolve(saved);
	return saved;
}

let portalTiles: typeof DEFAULT_TILES | null = null;

/** Kartenkacheln für das Subunternehmerportal (aus dem Portalprofil; die Einstellungen sind dort gesperrt). */
export function setTiles(tiles: typeof DEFAULT_TILES | null): void {
	portalTiles = tiles;
}

export async function mapTiles(): Promise<typeof DEFAULT_TILES> {
	if (portalTiles) return portalTiles;
	return (await loadSystemSettings())?.settings.map ?? DEFAULT_TILES;
}

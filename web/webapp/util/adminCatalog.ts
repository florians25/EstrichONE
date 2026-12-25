/**
 * Verwaltung: alle Verwaltungsbereiche mit Gruppe, Pfad, Recht, Kurzbeschreibung und Suchbegriffen.
 * Eine Quelle für Seitennavigation (Gruppen), Verwaltungsübersicht (/verwaltung, mit Suche) und globale Suche.
 * Ohne UI5-Abhängigkeit (mit Vitest geprüft).
 */

export interface AdminGroup {
	key: string;
	title: string;
	description: string;
}

export interface AdminArea {
	/** Navigationsschlüssel (Text: i18n „nav.<key>“, hier zusätzlich als title). */
	key: string;
	group: string;
	title: string;
	path: string;
	icon: string;
	permission?: string;
	description: string;
	/** Weitere Suchbegriffe (Kleinschreibung egal). */
	keywords?: string;
}

/** Gruppen der Verwaltung in Navigationsreihenfolge (Texte: i18n „nav.<key>“). */
export const adminGroups: AdminGroup[] = [
	{ key: "groupAdminOrg", title: "Organisation", description: "Firmendaten und Vorgaben für alle Benutzer" },
	{ key: "groupAdminMasterData", title: "Stammdaten und Module", description: "Auswahllisten, Formulare, Vorlagen, Status der Bauakte und Module" },
	{ key: "groupAdminUsers", title: "Benutzer & Geräte", description: "Konten, Rollen und Rechte, registrierte Geräte, App-Updates" },
	{ key: "groupHelpdesk", title: "IT-Service/Helpdesk", description: "Tickets der IT, Problem melden, Wissensdatenbank, Einstellungen des Helpdesks, Fehler & Wünsche" },
	{ key: "groupAdminData", title: "Datensicherung & Archiv", description: "Backup Center, Backup-Ziele, revisionssicheres Archiv und Aktenarchiv" },
	{ key: "groupAdminSystem", title: "System & Betrieb", description: "Überwachung, Speicher, Hinweise und Wartung, Protokoll" },
	{ key: "groupAdminIntegrations", title: "Integrationen", description: "E-Mail-Versand, Pushnachrichten, Microsoft Teams und Lexware Office" },
];

export const adminAreas: AdminArea[] = [
	{ key: "company", group: "groupAdminOrg", title: "Systemeinstellungen", path: "/system/firmendaten", icon: "sap-icon://building", permission: "settings.manage",
		description: "Firmendaten und Logo, Nummernkreis, Vorgaben für Bauakten, Freigaben, Anmeldung, Darstellung und PDF-Layout",
		keywords: "firma firmendaten logo briefkopf nummernkreis aktennummer bauakte anlageprotokoll protokoll freigaben anmeldung sitzung zwei-faktor 2fa darstellung theme farbschema quartz horizon karte pdf layout fußzeile" },
	{ key: "masterData", group: "groupAdminMasterData", title: "Stammdaten", path: "/verwaltung/stammdaten", icon: "sap-icon://database", permission: "settings.manage",
		description: "Wertelisten wie Estricharten und Objektarten, Formulare der Bauakte, Wichtigste Angaben, Textbausteine und Vorlagen",
		keywords: "wertelisten auswahllisten estricharten objektarten konstruktionen festigkeitsklassen heizungsarten dämmungen prioritäten dokumentarten formulare felder pflichtfeld erstbegehung basisdaten wichtigste angaben textbausteine vorlagen ordnervorlagen bauakten-vorlagen" },
	{ key: "modules", group: "groupAdminMasterData", title: "Module", path: "/system/firmendaten?bereich=module", icon: "sap-icon://puzzle", permission: "settings.manage",
		description: "Funktionen für alle ein- oder ausschalten, z. B. Erstbegehung, Trocknung und Belegreife, Planung, Material; Daten bleiben erhalten",
		keywords: "module funktionen aktivieren deaktivieren abschalten einschalten planung disposition material bestellungen personal urlaub abwesenheit anrufe anfragen erstbegehung trocknung belegreife belegreif abnahme mängel aufgaben bautagebuch freigaben aktenarchiv helpdesk feedback karte maschinen fahrzeuge chat betriebsrat löschfrist" },
	{ key: "autoPhase", group: "groupAdminMasterData", title: "Status und Statuswechsel", path: "/system/firmendaten?bereich=statuswechsel",
		icon: "sap-icon://process", permission: "settings.manage",
		description: "Status der Bauakte aktivieren oder deaktivieren und welche Ereignisse den Status automatisch weiterschalten (Angebot, Auftrag, Einsatz, Belegreife, Abnahme, Rechnung)",
		keywords: "status phase statuskonfiguration aktivieren deaktivieren automatisch statuswechsel automatik angebot angenommen auftragsbestätigung beauftragt geplant ausführung belegreif abnahme abgerechnet bezahlt abschlussprüfung" },
	{ key: "automations", group: "groupAdminMasterData", title: "Automatisierungen", path: "/verwaltung/automatisierungen", icon: "sap-icon://workflow-tasks", permission: "automations.manage",
		description: "Eigene Regeln: Aufgaben, Hinweise, Statuswechsel und Kundenmails bei Ereignissen oder zu Zeitpunkten, mit Probelauf und Protokoll",
		keywords: "automatisierung automatik regel workflow auslöser erinnerung nachfassen frist wiedervorlage" },
	{ key: "norms", group: "groupAdminMasterData", title: "Normenverzeichnis", path: "/verwaltung/normen", icon: "sap-icon://course-book", permission: "settings.manage",
		description: "Ausgaben der Normen mit Stand (gültig, Entwurf, zurückgezogen) und Abrechnungsregeln für das Aufmaß",
		keywords: "norm din vob atv 18353 18560 18202 ausgabe entwurf aufmaß übermessen aussparung" },
	{ key: "users", group: "groupAdminUsers", title: "Benutzer", path: "/verwaltung/benutzer", icon: "sap-icon://employee", permission: "users.manage",
		description: "Konten anlegen, sperren, Passwort und Zwei-Faktor zurücksetzen, Zugangsbriefe",
		keywords: "konten benutzer passwort zugangsbrief einmalpasswort sperren 2fa" },
	{ key: "roles", group: "groupAdminUsers", title: "Rollen und Rechte", path: "/verwaltung/rollen", icon: "sap-icon://key-user-settings", permission: "users.manage",
		description: "Rollen mit fein abgestuften Rechten, Rechtematrix bearbeiten, eigene Rollen anlegen",
		keywords: "rollen rechte rechtematrix berechtigungen" },
	{ key: "subcontractors", group: "groupAdminUsers", title: "Subunternehmer", path: "/verwaltung/subunternehmer", icon: "sap-icon://customer-and-contacts",
		permission: "subcontractors.manage",
		description: "Subunternehmerportal: Firmen, Zugänge mit Einladung, Freigaben je Bauakte mit Zeitraum, Termine und Rückmeldungen",
		keywords: "subunternehmer nachunternehmer portal zugang einladung freigabe baustelle fliesenleger gewerk extern partner" },
	{ key: "devices", group: "groupAdminUsers", title: "Geräte", path: "/it-center/geraete", icon: "sap-icon://iphone", permission: "devices.read",
		description: "iPhones, iPads, Android-Geräte und Windows-Arbeitsplätze einrichten und sperren",
		keywords: "geräte iphone ipad android windows qr-code einrichten pool" },
	{ key: "appUpdates", group: "groupAdminUsers", title: "App-Updates", path: "/it-center/app-updates", icon: "sap-icon://download", permission: "devices.read",
		description: "iOS- und Android-App aktuell halten: verfügbare Versionen, Mindestversion erzwingen, Geräte mit veralteter App",
		keywords: "app update aktualisieren version apk android ios iphone ipad testflight app store mdm mindestversion veraltet" },
	{ key: "helpdesk", group: "groupHelpdesk", title: "Helpdesk", path: "/it-center/helpdesk", icon: "sap-icon://headset",
		description: "Tickets der Mitarbeiter: Probleme melden, beantworten, erledigen",
		keywords: "tickets support hilfe problem" },
	{ key: "helpdeskSettings", group: "groupHelpdesk", title: "Helpdesk-Einstellungen", path: "/it-center/helpdesk-einstellungen", icon: "sap-icon://wrench",
		permission: "helpdesk.agent", description: "Reaktions- und Lösungsziele, Geschäftszeiten, Gruppen, Unterkategorien, Zuweisungsregeln und Textbausteine",
		keywords: "sla ziele geschäftszeiten gruppen unterkategorien regeln zuweisung textbausteine helpdesk" },
	{ key: "knowledge", group: "groupHelpdesk", title: "Wissensdatenbank", path: "/wissen", icon: "sap-icon://course-book",
		description: "Anleitungen und bekannte Lösungen der IT, auch als Vorschlag beim Melden",
		keywords: "wissen anleitung hilfe faq lösung artikel" },
	{ key: "feedbackAdmin", group: "groupHelpdesk", title: "Fehler & Wünsche", path: "/it-center/meldungen", icon: "sap-icon://quality-issue",
		permission: "feedback.manage", description: "Fehlermeldungen und Funktionswünsche der Benutzer: prüfen, einplanen, beantworten",
		keywords: "feedback fehler bug wunsch funktionswunsch idee meldung verbesserung" },
	{ key: "backup", group: "groupAdminData", title: "Sicherung", path: "/system/sicherung", icon: "sap-icon://upload-to-cloud", permission: "backup.manage",
		description: "Backup Center: tägliche Vollsicherung, Zeitplan, Aufbewahrung, Wiederherstellung und Notfallblatt",
		keywords: "backup center sicherung wiederherstellen restore notfallblatt zeitplan aufbewahrung" },
	{ key: "backupTargets", group: "groupAdminData", title: "Backup-Ziele", path: "/system/backup-ziele", icon: "sap-icon://it-host", permission: "backup.manage",
		description: "Zusätzliche Sicherung auf NAS, PC oder Raspberry Pi; nur anhängend, Schutz vor Verschlüsselungstrojanern",
		keywords: "backup-ziel nas kombiserver koppeln offsite" },
	{ key: "archive", group: "groupAdminData", title: "Archiv", path: "/system/archiv", icon: "sap-icon://inbox", permission: "settings.manage",
		description: "Revisionssichere Aufbewahrung (GoBD): Archivserver, Fristen je Dokumentart, Nachweise",
		keywords: "archiv gobd worm aufbewahrung fristen archivserver" },
	{ key: "dossiers", group: "groupAdminData", title: "Aktenarchiv", path: "/system/aktenarchiv", icon: "sap-icon://folder-blank", permission: "settings.manage",
		description: "Komplett ausgelagerte Bauakten: liegen dauerhaft auf dem Archivserver, beim Abruf 5 Tage lesbar",
		keywords: "aktenarchiv bauakte archivieren abrufen auslagern" },
	{ key: "monitoring", group: "groupAdminSystem", title: "Überwachung", path: "/system/ueberwachung", icon: "sap-icon://line-chart", permission: "backup.manage",
		description: "Zustand von Server, Datenbank, Backup- und Archivserver auf einen Blick",
		keywords: "überwachung monitoring zustand server cpu speicherplatz" },
	{ key: "storage", group: "groupAdminSystem", title: "Speicher", path: "/system/firmendaten?bereich=speicher", icon: "sap-icon://it-system", permission: "settings.manage",
		description: "Fotos und Dokumente speicherschonend ablegen, Belegung, Nachverdichten",
		keywords: "speicher belegung fotos jpeg qualität pdf verdichten platz" },
	{ key: "offload", group: "groupAdminSystem", title: "Speicher-Auslagerung", path: "/system/auslagerung", icon: "sap-icon://upload-to-cloud",
		permission: "settings.manage", description: "Wird der Platz knapp, Originale verschlüsselt auf den Storage (Kombiserver) auslagern, Rückholen, Belegung",
		keywords: "auslagerung auslagern storage kombiserver speicher knapp platz schwelle zurückholen originale" },
	{ key: "notices", group: "groupAdminSystem", title: "Hinweise & Wartung", path: "/system/hinweise", icon: "sap-icon://message-warning", permission: "settings.manage",
		description: "Ankündigungen an alle Benutzer und Wartungsmodus dieser Instanz",
		keywords: "hinweise ankündigung banner wartung wartungsmodus" },
	{ key: "audit", group: "groupAdminSystem", title: "Protokoll", path: "/system/protokoll", icon: "sap-icon://activities", permission: "audit.read",
		description: "Protokoll aller Änderungen (wer, wann, was); Einträge sind unveränderbar",
		keywords: "protokoll audit log ereignisse nachvollziehen" },
	{ key: "mailLog", group: "groupAdminSystem", title: "Versandprotokoll", path: "/system/versandprotokoll", icon: "sap-icon://outbox", permission: "settings.manage",
		description: "Alle E-Mails mit Empfänger, Stand und Fehlerursache; erneut senden, abbrechen, löschen",
		keywords: "versandprotokoll e-mail mail gesendet fehlgeschlagen warteschlange postausgang zugestellt" },
	{ key: "mail", group: "groupAdminIntegrations", title: "E-Mail", path: "/system/e-mail", icon: "sap-icon://email", permission: "settings.manage",
		description: "E-Mail-Konto (SMTP) für Benachrichtigungen und Zugangsbriefe, Signatur und Vorlagen",
		keywords: "e-mail mail smtp vorlagen signatur testmail" },
	{ key: "push", group: "groupAdminIntegrations", title: "Pushnachrichten", path: "/system/firmendaten?bereich=benachrichtigungen", icon: "sap-icon://bell",
		permission: "settings.manage", description: "Welche Benachrichtigungen per E-Mail gehen, Web Push und Apple Push (APNs)",
		keywords: "push benachrichtigungen apns web push ios" },
	{ key: "teamsSettings", group: "groupAdminIntegrations", title: "Microsoft Teams", path: "/system/microsoft-teams", icon: "sap-icon://collaborate",
		permission: "settings.integrations",
		description: "Unterhaltungen in Teams: App-Registrierung (Entra ID), Konten zuordnen, Kanal oder Gruppenchat je Bauakte, Karten bei Ereignissen, Chat-Modus",
		keywords: "teams microsoft 365 office entra azure ad app-registrierung graph kanal gruppenchat webhook workflows chat-modus chat archiv" },
	{ key: "lexwareSettings", group: "groupAdminIntegrations", title: "Lexware Office", path: "/system/lexware-office", icon: "sap-icon://receipt",
		permission: "lexware.settings",
		description: "Rechnungen und Angebote aus Lexware Office anzeigen: API-Schlüssel, Verbindung testen, Kunden abgleichen mit Dublettenprüfung",
		keywords: "lexware office lexoffice rechnung rechnungen angebot angebote e-rechnung xrechnung zugferd api schlüssel buchhaltung kunden abgleich dubletten" },
];

/** Systemeinstellungen-Reiter, die in der Navigation als eigener Eintrag erscheinen (Query „bereich“). */
export const companyTabKeys: Record<string, string> = { module: "modules", speicher: "storage", benachrichtigungen: "push" };

const fold = (value: string) => value.toLocaleLowerCase("de-DE").normalize("NFD").replace(/[̀-ͯ]/g, "").replace(/ß/g, "ss");

/** Treffer für die Suche: alle Wörter müssen in Titel, Beschreibung, Gruppe oder Suchbegriffen vorkommen. */
export function matchesArea(area: AdminArea, query: string): boolean {
	const words = fold(query).split(/\s+/).filter(Boolean);
	if (!words.length) return true;
	const group = adminGroups.find((g) => g.key === area.group)?.title ?? "";
	const text = fold([area.title, area.description, group, area.keywords ?? ""].join(" "));
	return words.every((w) => text.includes(w));
}

/** Sichtbare Bereiche (Rechte) gruppiert, gefiltert nach Suchtext. */
export function adminSections(has: (permission: string) => boolean, query = "", reachable: (path: string) => boolean = () => true)
	: (AdminGroup & { areas: AdminArea[] })[] {
	return adminGroups
		.map((g) => ({ ...g, areas: adminAreas.filter((a) => a.group === g.key && (!a.permission || has(a.permission)) && reachable(a.path) && matchesArea(a, query)) }))
		.filter((g) => g.areas.length > 0);
}

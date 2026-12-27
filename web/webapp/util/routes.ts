/** Seiten der Anwendung mit Pfad, View, Recht und Navigationseintrag. */
import type { RouteDef } from "./router";
import { adminAreas } from "./adminCatalog";
import { timesheetsAny } from "./timesheets";

/** Rechte, mit denen der Verkauf sichtbar ist (ansehen bzw. erfassen einer Belegart). */
export const purchasesRead = ["purchases.read", "purchases.edit"];
/** Kalender: „Kalender nutzen“ oder (ältere Rollen) „Planung sehen“. */
export const calendarRead = ["calendar.read", "planning.read"];
/** Alle Bauakten (auch ohne Zuteilung): Karte und alte Bauakten. Bauarbeiter sehen nur zugeteilte Bauakten. */
export const bauaktenUnassigned = ["bauakten.read_unassigned", "bauakten.read_all"];
export const salesRead = ["quotations.read", "quotations.prepare", "orderconfirmations.read", "salesinvoices.read", "creditnotes.read"];

export const routes: RouteDef[] = [
	{ name: "login", pattern: "/anmelden", view: "auth.Login", public: true, title: "login.title" },
	{ name: "setup", pattern: "/einrichtung", view: "auth.Setup", public: true, title: "setup.title" },
	{ name: "setupAlias", pattern: "/einrichten", view: "auth.Setup", public: true, title: "setup.title" },
	{ name: "acceptancePublic", pattern: "/abnahme/:token", view: "public.Acceptance", public: true, title: "acceptance.title" },
	// Bestätigung per E-Mail-Link (ohne Anmeldung); der Server prüft den Link bei jedem Aufruf.
	{ name: "confirmationPublic", pattern: "/bestaetigen/:token", view: "public.Confirmation", public: true, title: "confirmation.title" },
	{ name: "orderPrint", pattern: "/bestellungen/:id/druck", view: "materials.OrderPrint", bare: true, permission: "materials.read", title: "orders.print" },
	{ name: "report", pattern: "/bauakten/:id/bericht", view: "bauakte.Report", bare: true, permission: "bauakten.read", title: "report.title" },
	// Subunternehmerportal: eigener Einstieg ohne Programmrahmen, nur für Portalkonten (Server prüft jede Anfrage).
	{ name: "portalLogin", pattern: "/portal/anmelden", view: "portal.Login", public: true, title: "portal.title" },
	{ name: "portalPassword", pattern: "/portal/passwort", view: "portal.Password", bare: true, portal: true, title: "portal.title" },
	{ name: "portal", pattern: "/portal", view: "portal.Sites", bare: true, portal: true, title: "portal.title" },
	{ name: "portalSite", pattern: "/portal/baustellen/:id", view: "portal.Site", bare: true, portal: true, title: "portal.title" },
	{ name: "start", pattern: "/start", view: "Start", nav: "start", title: "nav.start" },
	{ name: "inbox", pattern: "/benachrichtigungen", view: "Inbox", nav: "inbox", title: "nav.inbox" },
	{ name: "chat", pattern: "/chat", view: "Chat", permission: "chat.use", nav: "chat", title: "nav.chat" },
	{ name: "chatConversation", pattern: "/chat/:id", view: "Chat", permission: "chat.use", nav: "chat", title: "nav.chat" },
	{ name: "messages", pattern: "/verwaltung/nachrichten", view: "admin.Messages", permission: "notifications.send", nav: "messages", title: "nav.messages" },
	{ name: "password", pattern: "/konto/passwort", view: "auth.ChangePassword", title: "password.title" },
	{ name: "security", pattern: "/konto/sicherheit", view: "auth.Security", title: "security.title" },
	{ name: "today", pattern: "/tagesuebersicht", view: "Today", permission: "bauakten.read", nav: "today", title: "nav.today" },
	{ name: "voucherSuggestions", pattern: "/belegvorschlaege", view: "office.VoucherSuggestions", permission: "lexware.suggestions", nav: "voucherSuggestions", title: "nav.voucherSuggestions" },
	{ name: "siteMap", pattern: "/bauakten/karte", view: "SiteMap", anyPermission: bauaktenUnassigned, nav: "siteMap", title: "nav.siteMap" },
	{ name: "bauakten", pattern: "/bauakten", view: "bauakte.Fcl", permission: "bauakten.read", nav: "bauakten", title: "nav.bauakten" },
	{ name: "bauakte", pattern: "/bauakten/:id", view: "bauakte.Fcl", permission: "bauakten.read", nav: "bauakten", title: "nav.bauakten" },
	{ name: "bauakteItem", pattern: "/bauakten/:id/:section/:item", view: "bauakte.Fcl", permission: "bauakten.read", nav: "bauakten", title: "nav.bauakten" },
	{ name: "documents", pattern: "/dokumente", view: "Documents", permission: "documents.read", nav: "documents", title: "nav.documents" },
	{ name: "fuelReceipts", pattern: "/tankbelege", view: "office.FuelReceipts", permission: "fuel.record", nav: "fuelReceipts", title: "nav.fuelReceipts" },
	{ name: "calls", pattern: "/anrufe", view: "office.Calls", permission: "contacts.read", nav: "calls", title: "nav.calls" },
	{ name: "inquiries", pattern: "/anfragen", view: "office.Inquiries", permission: "contacts.read", nav: "inquiries", title: "nav.inquiries" },
	{ name: "inquiryForms", pattern: "/anfragen/formulare", view: "office.InquiryForms", permission: "contacts.read", nav: "inquiries", title: "nav.inquiryForms" },
	{ name: "inquiryForm", pattern: "/anfragen/formulare/:id", view: "office.InquiryForm", permission: "settings.manage", nav: "inquiries", title: "nav.inquiryForms" },
	{ name: "inquiry", pattern: "/anfragen/:id", view: "office.Inquiry", permission: "contacts.read", nav: "inquiries", title: "nav.inquiries" },
	{ name: "orders", pattern: "/bestellungen", view: "materials.Orders", permission: "materials.read", nav: "orders", title: "nav.orders" },
	{ name: "order", pattern: "/bestellungen/:id", view: "materials.Order", permission: "materials.read", nav: "orders", title: "nav.orders" },
	{ name: "requests", pattern: "/materialanforderungen", view: "materials.Requests", permission: "materials.read", nav: "requests", title: "nav.requests" },
	{ name: "materials", pattern: "/material", view: "materials.Materials", permission: "materials.read", nav: "materials", title: "nav.materials" },
	{ name: "articles", pattern: "/artikel", view: "materials.Articles", permission: "materials.read", nav: "articles", title: "nav.articles" },
	{ name: "article", pattern: "/artikel/:id", view: "materials.Article", permission: "materials.read", nav: "articles", title: "nav.articles" },
	{ name: "sales", pattern: "/verkauf", view: "sales.Sales", anyPermission: salesRead, nav: "sales", title: "nav.sales" },
	{ name: "salesVoucher", pattern: "/verkauf/:id", view: "sales.Voucher", anyPermission: salesRead, nav: "sales", title: "nav.salesVoucher" },
	// Frühere Adresse der Angebote (Beta): öffnet denselben Beleg im Belegeditor.
	{ name: "purchases", pattern: "/eingangsbelege", view: "purchases.Purchases", anyPermission: purchasesRead, nav: "purchases", title: "nav.purchases" },
	{ name: "purchaseDocument", pattern: "/eingangsbelege/:id", view: "purchases.Document", anyPermission: purchasesRead, nav: "purchases", title: "nav.purchaseDocument" },
	{ name: "quotation", pattern: "/angebote/:id", view: "sales.Voucher", anyPermission: salesRead, nav: "sales", title: "nav.salesVoucher" },
	{ name: "suppliers", pattern: "/lieferanten", view: "materials.Suppliers", permission: "materials.read", nav: "suppliers", title: "nav.suppliers" },
	{ name: "mailings", pattern: "/kundenmailings", view: "office.Mailings", permission: "mailings.manage", nav: "mailings", title: "nav.mailings" },
	{ name: "customers", pattern: "/kunden", view: "Customers", permission: "contacts.read", nav: "customers", title: "nav.customers" },
	{ name: "customer", pattern: "/kunden/:id", view: "Customer", permission: "contacts.read", nav: "customers", title: "nav.customers" },
	{ name: "cockpit", pattern: "/planung/cockpit", view: "planning.Cockpit", permission: "planning.read", nav: "cockpit", title: "nav.cockpit" },
	{ name: "planning", pattern: "/planung", view: "planning.Planning", permission: "planning.read", nav: "planning", title: "nav.planning" },
	{ name: "calendar", pattern: "/kalender", view: "planning.Calendar", anyPermission: calendarRead, nav: "calendar", title: "nav.calendar" },
	// Frühere Adresse des Terminkalenders (Lesezeichen): auf /kalender umleiten.
	{ name: "calendarLegacy", pattern: "/planung/kalender", view: "planning.Calendar", anyPermission: calendarRead, title: "nav.calendar",
		redirect: (query) => `/kalender${query.toString() ? `?${query.toString()}` : ""}` },
	// „Wer fährt wohin“ gibt es nur noch in der App (API bleibt); Links aus Pushnachrichten führen ins Cockpit.
	{ name: "dispatch", pattern: "/planung/wer-faehrt-wohin", view: "planning.Cockpit", permission: "planning.read", nav: "cockpit", title: "nav.cockpit",
		redirect: (query) => `/planung/cockpit${query.get("tag") ? `?ansicht=day&datum=${encodeURIComponent(query.get("tag")!)}` : ""}` },
	{ name: "vacation", pattern: "/personal/urlaub", view: "staff.Vacation", permission: "absence.request", nav: "vacation", title: "nav.vacation" },
	{ name: "timesheets", pattern: "/stundenzettel", view: "staff.Timesheets", anyPermission: timesheetsAny, nav: "timesheets", title: "nav.timesheets" },
	{ name: "timesheet", pattern: "/stundenzettel/:id", view: "staff.Timesheet", anyPermission: timesheetsAny, nav: "timesheets", title: "nav.timesheets" },
	{ name: "staff", pattern: "/personal", view: "staff.Staff", permission: "hr.read", nav: "staff", title: "nav.staff" },
	{ name: "employee", pattern: "/personal/:id", view: "staff.Employee", permission: "hr.read", nav: "staff", title: "nav.staff" },
	{ name: "dayPlan", pattern: "/planung/tageseinteilung", view: "planning.Planning", permission: "planning.read", nav: "planning", title: "nav.planning" },
	{ name: "workPlan", pattern: "/planung/arbeitsplan", view: "planning.WorkPlan", permission: "planning.read", nav: "workPlan", title: "nav.workPlan" },
	{ name: "crews", pattern: "/planung/kolonnen", view: "planning.Resources", permission: "planning.read", nav: "crews", title: "nav.crews" },
	{ name: "devices2", pattern: "/planung/geraete", view: "planning.Resources", permission: "planning.read", nav: "vehicles", title: "nav.vehicles" },
	{ name: "resources", pattern: "/planung/ressourcen", view: "planning.Resources", permission: "planning.read", nav: "crews", title: "nav.crews" },
	{ name: "adminHub", pattern: "/verwaltung", view: "admin.Overview", nav: "adminHub", title: "nav.adminHub" },
	{ name: "masterData", pattern: "/verwaltung/stammdaten", view: "admin.MasterData", anyPermission: bauaktenUnassigned, nav: "masterData", title: "nav.masterData" },
	{ name: "roles", pattern: "/verwaltung/rollen", view: "admin.Roles", permission: "users.manage", nav: "roles", title: "nav.roles" },
	{ name: "subcontractors", pattern: "/verwaltung/subunternehmer", view: "admin.Subcontractors", permission: "subcontractors.manage", nav: "subcontractors",
		title: "nav.subcontractors" },
	{ name: "subcontractor", pattern: "/verwaltung/subunternehmer/:id", view: "admin.Subcontractor", permission: "subcontractors.manage", nav: "subcontractors",
		title: "nav.subcontractors" },
	{ name: "users", pattern: "/verwaltung/benutzer", view: "admin.Users", permission: "users.manage", nav: "users", title: "nav.users" },
	{ name: "devices", pattern: "/it-center/geraete", view: "admin.Devices", permission: "devices.read", nav: "devices", title: "nav.devices" },
	{ name: "appUpdates", pattern: "/it-center/app-updates", view: "admin.AppUpdates", permission: "devices.read", nav: "appUpdates", title: "nav.appUpdates" },
	{ name: "helpdeskSettings", pattern: "/it-center/helpdesk-einstellungen", view: "admin.HelpdeskSettings", permission: "helpdesk.agent", nav: "helpdeskSettings",
		title: "nav.helpdeskSettings" },
	{ name: "knowledge", pattern: "/wissen", view: "Knowledge", nav: "knowledge", title: "nav.knowledge" },
	{ name: "knowledgeArticle", pattern: "/wissen/:id", view: "Knowledge", nav: "knowledge", title: "nav.knowledge" },
	{ name: "helpdesk", pattern: "/it-center/helpdesk", view: "admin.Helpdesk", nav: "helpdesk", title: "nav.helpdesk" },
	{ name: "ticket", pattern: "/it-center/helpdesk/:id", view: "admin.Helpdesk", nav: "helpdesk", title: "nav.helpdesk" },
	{ name: "feedbackAdmin", pattern: "/it-center/meldungen", view: "Feedback", permission: "feedback.manage", nav: "feedbackAdmin", title: "nav.feedbackAdmin" },
	{ name: "feedbackAdminItem", pattern: "/it-center/meldungen/:id", view: "Feedback", permission: "feedback.manage", nav: "feedbackAdmin", title: "nav.feedbackAdmin" },
	{ name: "myFeedback", pattern: "/meine-meldungen", view: "Feedback", nav: "myFeedback", title: "nav.myFeedback" },
	{ name: "myFeedbackItem", pattern: "/meine-meldungen/:id", view: "Feedback", nav: "myFeedback", title: "nav.myFeedback" },
	{ name: "backup", pattern: "/system/sicherung", view: "admin.Backup", permission: "backup.manage", nav: "backup", title: "nav.backup" },
	{ name: "backupTargets", pattern: "/system/backup-ziele", view: "admin.BackupTargets", permission: "backup.manage", nav: "backupTargets", title: "nav.backupTargets" },
	{ name: "archive", pattern: "/system/archiv", view: "admin.Archive", permission: "settings.manage", nav: "archive", title: "nav.archive" },
	{ name: "offload", pattern: "/system/auslagerung", view: "admin.Offload", permission: "settings.manage", nav: "offload", title: "nav.offload" },
	{ name: "mailLog", pattern: "/system/versandprotokoll", view: "admin.MailLog", permission: "settings.manage", nav: "mailLog", title: "nav.mailLog" },
	{ name: "mail", pattern: "/system/e-mail", view: "admin.Mail", permission: "settings.manage", nav: "mail", title: "nav.mail" },
	{ name: "teamsSettings", pattern: "/system/microsoft-teams", view: "admin.Teams", permission: "settings.integrations", nav: "teamsSettings", title: "nav.teamsSettings" },
	{ name: "lexwareSettings", pattern: "/system/lexware-office", view: "admin.Lexware", permission: "lexware.settings", nav: "lexwareSettings", title: "nav.lexwareSettings" },
	{ name: "dossiers", pattern: "/system/aktenarchiv", view: "admin.Dossiers", anyPermission: bauaktenUnassigned, nav: "dossiers", title: "nav.dossiers" },
	{ name: "monitoring", pattern: "/system/ueberwachung", view: "admin.Monitoring", permission: "backup.manage", nav: "monitoring", title: "nav.monitoring" },
	{ name: "automations", pattern: "/verwaltung/automatisierungen", view: "admin.Automations", permission: "automations.manage", nav: "automations", title: "nav.automations" },
	{ name: "norms", pattern: "/verwaltung/normen", view: "admin.Norms", permission: "settings.manage", nav: "norms", title: "nav.norms" },
	{ name: "notices", pattern: "/system/hinweise", view: "admin.Notices", permission: "settings.manage", nav: "notices", title: "nav.notices" },
	{ name: "company", pattern: "/system/firmendaten", view: "admin.Company", permission: "settings.manage", nav: "company", title: "nav.company" },
	{ name: "audit", pattern: "/system/protokoll", view: "admin.Audit", permission: "audit.read", nav: "audit", title: "nav.audit" },
];

export interface NavEntry {
	key: string;
	path?: string;
	icon?: string;
	permission?: string;
	/** Sichtbar, wenn mindestens eines dieser Rechte vorliegt. */
	anyPermission?: string[];
	children?: NavEntry[];
}

/** Bereiche der Verwaltung (ohne IT-Service/Helpdesk, das eine eigene Gruppe unten hat). */
const adminOnly = adminAreas.filter((a) => a.group !== "groupHelpdesk");
const adminPermissions = [...new Set(adminOnly.map((a) => a.permission).filter((p): p is string => !!p))];
const helpdeskArea = (key: string): NavEntry => {
	const a = adminAreas.find((x) => x.key === key)!;
	return { key: a.key, path: a.path, icon: a.icon, permission: a.permission };
};

/**
 * Seitennavigation oben (Texte: i18n „nav.<key>“, Tooltips: „nav.<key>.tip“): Übersicht und Chat, darunter die Fachgruppen
 * mit höchstens sieben Einträgen. Hilfe und Verwaltung stehen unten fest (fixedNavigation).
 */
export const navigation: NavEntry[] = [
	{ key: "start", path: "/start", icon: "sap-icon://home" },
	{ key: "chat", path: "/chat", icon: "sap-icon://discussion-2", permission: "chat.use" },
	{ key: "calendar", path: "/kalender", icon: "sap-icon://calendar", anyPermission: calendarRead },
	// Microsoft Teams: öffnet Teams (Team „Baustellen“) in neuem Fenster; sichtbar im Chat-Modus „Teams“ oder „beides“.
	{ key: "teams", icon: "sap-icon://collaborate" },
	{
		key: "groupOrders", children: [
			{ key: "today", path: "/tagesuebersicht", icon: "sap-icon://date-time", permission: "bauakten.read" },
			{ key: "bauakten", path: "/bauakten", icon: "sap-icon://folder-full", permission: "bauakten.read" },
			{ key: "documents", path: "/dokumente", icon: "sap-icon://documents", permission: "documents.read" },
			{ key: "inquiries", path: "/anfragen", icon: "sap-icon://inbox", permission: "contacts.read" },
			{ key: "voucherSuggestions", path: "/belegvorschlaege", icon: "sap-icon://validate", permission: "lexware.suggestions" },
			{ key: "siteMap", path: "/bauakten/karte", icon: "sap-icon://map-2", anyPermission: bauaktenUnassigned },
			{ key: "oldFiles", path: "/bauakten?status=old", icon: "sap-icon://attachment-zip-file", anyPermission: bauaktenUnassigned },
		],
	},
	// Planung: alles unter /planung, auch die Ressourcen (Kolonnen, Geräte & Fahrzeuge).
	{
		key: "groupPlanning", children: [
			{ key: "cockpit", path: "/planung/cockpit", icon: "sap-icon://manager-insight", permission: "planning.read" },
			{ key: "planning", path: "/planung", icon: "sap-icon://gantt-bars", permission: "planning.read" },
			{ key: "workPlan", path: "/planung/arbeitsplan", icon: "sap-icon://list", permission: "planning.read" },
			{ key: "crews", path: "/planung/kolonnen", icon: "sap-icon://group", permission: "planning.read" },
			{ key: "vehicles", path: "/planung/geraete", icon: "sap-icon://shipping-status", permission: "planning.read" },
		],
	},
	{
		key: "groupMaterial", children: [
			{ key: "requests", path: "/materialanforderungen", icon: "sap-icon://request", permission: "materials.read" },
			{ key: "orders", path: "/bestellungen", icon: "sap-icon://cart", permission: "materials.read" },
			{ key: "materials", path: "/material", icon: "sap-icon://product", permission: "materials.read" },
			{ key: "suppliers", path: "/lieferanten", icon: "sap-icon://supplier", permission: "materials.read" },
			{ key: "articles", path: "/artikel", icon: "sap-icon://tag", permission: "materials.read" },
		],
	},
	{
		key: "groupOffice", children: [
			{ key: "customers", path: "/kunden", icon: "sap-icon://customer", permission: "contacts.read" },
			{ key: "mailings", path: "/kundenmailings", icon: "sap-icon://email", permission: "mailings.manage" },
			{ key: "sales", path: "/verkauf", icon: "sap-icon://sales-document", anyPermission: salesRead },
			{ key: "purchases", path: "/eingangsbelege", icon: "sap-icon://expense-report", anyPermission: purchasesRead },
			{ key: "calls", path: "/anrufe", icon: "sap-icon://call", permission: "contacts.read" },
			{ key: "fuelReceipts", path: "/tankbelege", icon: "sap-icon://receipt", permission: "fuel.record" },
			{ key: "messages", path: "/verwaltung/nachrichten", icon: "sap-icon://paper-plane", permission: "notifications.send" },
		],
	},
	{
		key: "groupHr", children: [
			{ key: "staff", path: "/personal", icon: "sap-icon://employee-lookup", permission: "hr.read" },
			{ key: "vacationPlan", path: "/personal/urlaub?reiter=plan", icon: "sap-icon://appointment-2", permission: "hr.read" },
			{ key: "vacationRequests", path: "/personal/urlaub?reiter=antraege", icon: "sap-icon://approvals", permission: "absence.approve" },
			{ key: "sickNotes", path: "/personal/urlaub?reiter=krank", icon: "sap-icon://stethoscope", permission: "hr.manage" },
			{ key: "hrReminders", path: "/personal/urlaub?reiter=fristen", icon: "sap-icon://lateness", permission: "hr.read" },
			{ key: "timesheets", path: "/stundenzettel", icon: "sap-icon://time-account", anyPermission: timesheetsAny },
			{ key: "vacation", path: "/personal/urlaub", icon: "sap-icon://general-leave-request", permission: "absence.request" },
		],
	},
];

/**
 * Feste Einträge unten (SAP Fiori: Hilfe und Verwaltung am Fuß der Seitennavigation).
 * IT-Service/Helpdesk: Tickets, Problem melden, Wissen, Fehler & Wünsche (eigene und – mit feedback.manage – alle),
 * Einstellungen des Helpdesks (nur Bearbeitung). Verwaltung: eine Übersichtsseite mit Suche über alle Verwaltungsbereiche.
 */
export const fixedNavigation: NavEntry[] = [
	{
		key: "groupHelpdesk", icon: "sap-icon://sys-help", children: [
			helpdeskArea("helpdesk"),
			{ key: "helpdeskNew", path: "/it-center/helpdesk?neu=1", icon: "sap-icon://add-activity" },
			helpdeskArea("knowledge"),
			{ key: "myFeedback", path: "/meine-meldungen", icon: "sap-icon://feedback" },
			helpdeskArea("feedbackAdmin"),
			helpdeskArea("helpdeskSettings"),
		],
	},
	{ key: "adminHub", path: "/verwaltung", icon: "sap-icon://action-settings", anyPermission: adminPermissions },
];

/** Alle Einträge mit Ziel (oben und unten), z. B. für die Auswahl in der Navigation. */
export const navTargets = (): NavEntry[] => [...navigation, ...fixedNavigation].flatMap((e) => e.children ? [e, ...e.children] : [e]);

/** Verwaltungsseiten markieren in der Navigation „Verwaltung“ (sie stehen gesammelt auf der Übersichtsseite). */
const adminKeys = new Set(["adminHub", ...adminOnly.map((a) => a.key)]);
export const isAdminKey = (key: string): boolean => adminKeys.has(key);

/** Personal (HR): Reiter der Urlaubsseite als eigene Navigationseinträge markieren. */
const vacationTabs: Record<string, string> = { plan: "vacationPlan", antraege: "vacationRequests", krank: "sickNotes", fristen: "hrReminders" };

/** Schlüssel des Navigationseintrags zu einer Seite (Reiter und Verwaltungsseiten auf ihren Eintrag abgebildet). */
export function navKeyFor(nav: string | undefined, query: URLSearchParams): string {
	if (nav === "crews" && query.get("reiter") === "geraete") return "vehicles";
	if (nav && isAdminKey(nav)) return "adminHub";
	if (nav === "vacation") return vacationTabs[query.get("reiter") ?? ""] ?? "vacation";
	if (nav === "bauakten" && query.get("status") === "old") return "oldFiles";
	if (nav === "helpdesk" && query.get("neu")) return "helpdeskNew";
	return nav ?? "";
}

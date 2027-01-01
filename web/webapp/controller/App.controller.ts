import BaseController from "./BaseController";
import XMLView from "sap/ui/core/mvc/XMLView";
import type View from "sap/ui/core/mvc/View";
import type App from "sap/m/App";
import type NavContainer from "sap/m/NavContainer";
import type Page from "sap/m/Page";
import type ToolPage from "sap/tnt/ToolPage";
import type NavigationList from "sap/tnt/NavigationList";
import EventBus from "sap/ui/core/EventBus";
import NavigationListItem from "sap/tnt/NavigationListItem";
import BusyIndicator from "sap/ui/core/BusyIndicator";
import NavigationListGroup from "sap/tnt/NavigationListGroup";
import type { SideNavigation$ItemSelectEvent } from "sap/tnt/SideNavigation";
import type { SearchField$SearchEvent } from "sap/m/SearchField";
import type SearchField from "sap/m/SearchField";
import type Event from "sap/ui/base/Event";
import SuggestionItem from "sap/m/SuggestionItem";
import type { ShellBar$AvatarPressedEvent, ShellBar$NotificationsPressedEvent } from "sap/f/ShellBar";
import Theming from "sap/ui/core/Theming";
import Device from "sap/ui/Device";
import Menu from "sap/m/Menu";
import MenuItem from "sap/m/MenuItem";
import ResponsivePopover from "sap/m/ResponsivePopover";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import type UI5Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get, onPasswordChangeRequired, onSessionEnded, outagePage } from "../util/api";
import { relogin } from "../util/relogin";
import { loadSystemSettings } from "../util/systemSettings";
import { effectiveChoice, hasOwnChoice, resolve, setCompanyDefault } from "../util/theme";
import { date, initials } from "../util/format";
import { currentRoute, setRouter } from "../util/navigation";
import { PathRouter, type RouteMatch } from "../util/router";
import { fixedNavigation, isAdminKey, navKeyFor, navigation, navTargets, routes, type NavEntry } from "../util/routes";
import { adminAreas, adminGroups, matchesArea } from "../util/adminCatalog";
import { notices } from "../util/notices";
import { updateHints } from "../util/updateHints";
import { chatStatus } from "../util/chat";
import { chatPresentation, teamsHome } from "../util/teams";
import { pickTeamsChat } from "../util/teamsChat";
import { session } from "../util/session";
import { info as themeInfo, logos } from "../util/theme";
import { openSettings } from "../util/settings";
import { openQuickCall } from "../util/quickCall";
import { openBauakteWizard } from "../util/bauakteWizard";
import { openFeedbackWizard } from "../util/feedbackWizard";
import InstanceManager from "sap/m/InstanceManager";
import type { CallResponse, DeviceResponse, TicketSummary, WorkItemDto } from "../util/models";
import { isoDay } from "../util/days";
import Button from "sap/m/Button";
import Breadcrumbs from "sap/m/Breadcrumbs";
import Link from "sap/m/Link";
import type DynamicPageTitle from "sap/f/DynamicPageTitle";
import Toolbar from "sap/m/Toolbar";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import Title from "sap/m/Title";
import GroupHeaderListItem from "sap/m/GroupHeaderListItem";
import NotificationListItem from "sap/m/NotificationListItem";
import { CATEGORY_ICONS, inbox, markAllRead, markRead, refreshWebPush, relativeTime, type NotificationItem } from "../util/notifications";
import { openNotificationPreferences } from "../util/notificationPreferences";
import { startInputHints } from "../util/inputHints";
import { checkWhatsNew, openWhatsNew, resetWhatsNew } from "../util/whatsNew";
import { recentAkten } from "../util/recentAkten";

interface Notice {
	title: string;
	description: string;
	icon: string;
	path: string;
	priority: "High" | "Medium" | "Low" | "None";
}

/**
 * Programmrahmen: ShellBar, Seitennavigation, Inhaltsbereich und Statuszeile; Anmeldeseiten ohne Rahmen.
 * Der Pfad-Router legt die Seiten (XML-Views) beim ersten Aufruf an und meldet ihnen jeden Aufruf.
 * @namespace estrichone.controller
 */
export default class AppController extends BaseController {
	private router!: PathRouter;
	private readonly views = new Map<string, Promise<View>>();
	private sequence = 0;
	private noticeTimer: ReturnType<typeof setInterval> | undefined;
	/** Offene Vorgänge je Menüeintrag (Zahl hinter dem Text). */
	private readonly navCounts: Record<string, number> = { inquiries: 0, voucherSuggestions: 0 };
	private chatTimer: ReturnType<typeof setInterval> | undefined;

	onInit(): void {
		this.el<NavigationList>("navigationList").addEventDelegate({ onAfterRendering: () => this.markCounts() });
		EventBus.getInstance().subscribe("estrichone", "callsChanged", () => void this.loadCounts());
		EventBus.getInstance().subscribe("estrichone", "suggestionsChanged", () => void this.loadCounts());
		this.local({
			logo: logos(Theming.getTheme()).shell,
			loginLogo: logos(Theming.getTheme()).horizontal,
			initials: "",
			navKey: "",
			today: new Date().toLocaleDateString("de-DE", { weekday: "short", day: "2-digit", month: "2-digit", year: "numeric" }),
			online: true,
			notifications: { count: "", items: [] as Notice[], inbox: [] as NotificationItem[], unread: 0 },
			chatUnread: 0,
		});
		Theming.attachApplied(() => {
			this.model().setProperty("/logo", logos(Theming.getTheme()).shell);
			this.model().setProperty("/loginLogo", logos(Theming.getTheme()).horizontal);
			const theme = themeInfo(Theming.getTheme());
			document.body.classList.toggle("eoCarbonDark", theme.dark === true);
			// Kopfleiste in Markenblau wie in den Apps; Themes mit hohem Kontrast behalten ihre eigenen Farben.
			document.body.classList.toggle("eoBrandHeader", !theme.contrast);
			document.body.classList.toggle("eoBrandHeaderDark", !theme.contrast && theme.dark === true);
		});
		startInputHints();
		this.offerRecent();
		this.v().setModel(notices.model, "notices");
		this.v().setModel(updateHints.model, "updates");
		notices.start();
		session.model.attachPropertyChange(() => this.refreshShell());
		onSessionEnded(async (reason) => {
			// Während der Arbeit: Anmeldedialog über der Seite, die Anfrage wird danach wiederholt.
			if (reason === "expired" && session.data.user && (await relogin())) {
				return true;
			}
			const portal = session.isPortalUser;
			session.clear();
			this.resetPages();
			this.nav(`${portal ? "/portal/anmelden" : "/anmelden"}?grund=${reason === "disabled" ? "gesperrt" : "abgelaufen"}`, true);
			return false;
		});
		// Einmalpasswort (z. B. nach dem Zurücksetzen durch die Administration): zuerst ein eigenes Passwort festlegen.
		onPasswordChangeRequired(() => {
			if (!session.data.user || session.data.mustChangePassword) return;
			session.model.setProperty("/mustChangePassword", true);
			this.nav(session.isPortalUser ? "/portal/passwort" : "/konto/passwort", true);
		});
		document.addEventListener("estrichone-logo", () => void this.loadAppearance());
		// Helpdesk: Ticket gelesen oder beantwortet – Zähler sofort aktualisieren.
		document.addEventListener("estrichone-notices", () => { if (session.data.user) void this.loadNotices(); });
		// Module oder Rechte geändert (Einstellungen): Navigation sofort anpassen.
		document.addEventListener("estrichone-permissions", () => this.refreshShell());
		document.addEventListener("estrichone-chat", () => void this.loadChat());
		document.addEventListener("estrichone-query", () => {
			const current = currentRoute();
			if (current) this.model().setProperty("/navKey", navKeyFor(current.route.nav, current.query));
		});
		// Tastenkürzel Alt+N: neue Bauakte (nur angemeldet, mit Recht und ohne offenen Dialog). event.code, damit es auch auf macOS greift.
		document.addEventListener("keydown", (event) => {
			if (!event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || event.code !== "KeyN" || event.repeat) return;
			if (!session.data.user || !session.has("bauakten.create") || InstanceManager.hasOpenDialog() || InstanceManager.hasOpenPopover()) return;
			event.preventDefault();
			this.onNewBauakte();
		});
		// Schmale Fenster (Suchfeld mittig, wenig Platz): „Neue Bauakte“ nur als Symbol, Beschriftung bleibt im Tooltip.
		const compact = window.matchMedia("(min-width: 1100px) and (max-width: 1279px)");
		const applyCompact = () => {
			const button = this.el<Button>("newBauakteButton");
			button.setText(compact.matches ? "" : this.t("shell.newBauakte"));
		};
		compact.addEventListener("change", applyCompact);
		applyCompact();
		// Unter 1024 px (Tablet hochkant): Seitennavigation nur mit
		// Symbolen, damit Inhalte wie Formulare, Tabellen, Plantafel oder Chat Platz haben. Über ☰ jederzeit ausklappbar.
		const narrow = window.matchMedia("(max-width: 1023px)");
		this.model().setProperty("/sideExpanded", !Device.system.phone && !narrow.matches);
		narrow.addEventListener("change", (event) => this.model().setProperty("/sideExpanded", !Device.system.phone && !event.matches));
		// Service Worker: neue Pushnachricht (Glocke sofort aktualisieren) bzw. Klick auf eine Benachrichtigung.
		navigator.serviceWorker?.addEventListener("message", (event: MessageEvent<{ type?: string; url?: string }>) => {
			if (event.data?.type === "estrichone-notification" && session.data.user) { void this.loadNotices(); void this.loadChat(); }
			if (event.data?.type === "estrichone-open" && event.data.url) this.nav(event.data.url);
		});
		window.addEventListener("online", () => this.model().setProperty("/online", true));
		window.addEventListener("offline", () => this.model().setProperty("/online", false));
		// Nur die aktuelle Seite bleibt im DOM (Seiten bleiben im Speicher erhalten): eindeutige Beschriftungen,
		// keine verdeckten Doppelungen für Screenreader und Tests.
		for (const id of ["authNav", "bareNav", "content"]) {
			const container = this.el<NavContainer>(id);
			container.attachAfterNavigate(() => {
				const current = container.getCurrentPage();
				for (const page of container.getPages()) {
					if (page !== current) container.removePage(page);
				}
			});
		}
		this.router = new PathRouter(routes, (match) => void this.handle(match));
		setRouter(this.router);
		void session.loadServer();
		this.router.start();
	}

	onExit(): void {
		clearInterval(this.noticeTimer);
		clearInterval(this.chatTimer);
	}

	private el<T>(id: string): T {
		return this.v().byId(id) as unknown as T;
	}

	/** Navigation, Avatar und Hinweise an Benutzer und Rechte anpassen. */
	private logoUser = "-";

	/**
	 * Darstellungsvorgaben der Installation (Theme, Dichte). Das Firmenlogo erscheint bewusst nicht in der Kopfzeile –
	 * dort steht nur das EstrichONE-Logo; das Firmenlogo nutzen PDFs und Briefe.
	 */
	private async loadAppearance(): Promise<void> {
		if (!session.data.user) return;
		const settings = await loadSystemSettings();
		// Vorgabe der Installation, solange auf diesem Gerät nichts Eigenes gewählt ist.
		const own = hasOwnChoice();
		const appearance = settings?.settings.appearance;
		// „system“ (ab Werk): Quartz hell oder dunkel nach dem Betriebssystem; „system-horizon“ dasselbe mit Horizon.
		setCompanyDefault(appearance?.defaultTheme);
		const theme = resolve(effectiveChoice());
		if (appearance && !own.theme && Theming.getTheme() !== theme) {
			Theming.setTheme(theme);
		}
		if (appearance && !own.density) {
			document.body.classList.toggle("sapUiSizeCompact", appearance.density === "compact");
			document.body.classList.toggle("sapUiSizeCozy", appearance.density === "cozy");
		}
	}

	private refreshShell(): void {
		notices.sessionChanged();
		updateHints.sessionChanged();
		if (this.logoUser !== (session.data.user?.id ?? "")) {
			this.logoUser = session.data.user?.id ?? "";
			void this.loadAppearance();
		}
		const data = session.data;
		this.model().setProperty("/initials", initials(data.user?.displayName));
		const list = this.el<NavigationList>("navigationList");
		const fixed = this.el<NavigationList>("fixedNavigation");
		const signature = Object.keys(data.permissions).sort().join(",") + JSON.stringify(data.modules ?? {}) + JSON.stringify(data.teams?.chatMode ?? "");
		if (list.data("signature") === signature) return;
		list.data("signature", signature);
		list.destroyItems();
		fixed.destroyItems();
		// Abgeschaltete Module (Einstellungen › Module) verschwinden aus der Navigation, auch wenn das Recht vorliegt.
		// Microsoft Teams: Eintrag nur im Chat-Modus „Teams“ oder „beides“.
		const presentation = chatPresentation(data.teams);
		const visible = (e: NavEntry) => (!e.permission || session.has(e.permission)) && (!e.anyPermission || e.anyPermission.some((p) => session.has(p)))
			&& (!e.path || session.pathEnabled(e.path)) && (e.key !== "teams" || presentation.showTeams);
		for (const entry of navigation) {
			if (entry.children) {
				const children = entry.children.filter(visible);
				if (children.length === 0) continue;
				const group = new NavigationListGroup({ text: this.t(`nav.${entry.key}`), expanded: true });
				for (const child of children) group.addItem(this.navItem(child));
				list.addItem(group);
			} else if (visible(entry)) {
				list.addItem(this.navItem(entry));
			}
		}
		// Unten fest: IT-Service/Helpdesk (aufklappbar, Unterpunkte) und Verwaltung.
		for (const entry of fixedNavigation) {
			if (entry.children) {
				const children = entry.children.filter(visible);
				if (children.length === 0) continue;
				const parent = this.navItem(entry);
				// Nicht auswählbar: ein Klick klappt die Unterpunkte nur auf bzw. zu (sap.tnt).
				parent.setSelectable(false);
				parent.setExpanded(false);
				for (const child of children) parent.addItem(this.navItem(child));
				fixed.addItem(parent);
			} else if (visible(entry)) {
				fixed.addItem(this.navItem(entry));
			}
		}
		this.markNav();
	}

	private navItem(entry: NavEntry): NavigationListItem {
		// Modus „Microsoft Teams“: der eingebaute Chat ist nur noch ein Archiv (lesen, exportieren).
		const text = entry.key === "chat" && session.data.teams?.chatReadOnly ? this.t("nav.chatArchive") : this.t(`nav.${entry.key}`);
		const tip = this.bundle().hasText(`navTip.${entry.key}`) ? this.t(`navTip.${entry.key}`) : undefined;
		return new NavigationListItem({ key: entry.key, text, icon: entry.icon, tooltip: tip });
	}

	/**
	 * Verwaltungsseiten: Brotkrumen „Verwaltung › Seite“ über dem Titel (SAP Fiori), damit klar ist, wo die Seite liegt und
	 * wie es zurück zur Übersicht geht. Einmal je View; der Link läuft über den Pfad-Router.
	 */
	private adminBreadcrumbs(view: View, title?: string): void {
		const heading = view.findAggregatedObjects(true, (c) => c.isA("sap.f.DynamicPageTitle"))[0] as DynamicPageTitle | undefined;
		if (!heading || heading.getBreadcrumbs()) return;
		heading.setBreadcrumbs(new Breadcrumbs({
			links: [new Link({ text: this.t("nav.adminHub"), href: "/verwaltung", tooltip: this.t("navTip.adminHub") })],
			currentLocationText: title ? this.t(title) : "",
		}));
	}

	/** Aktiven Eintrag markieren; liegt er in einer zugeklappten Gruppe unten (Helpdesk), diese aufklappen. */
	private markNav(): void {
		const key = String(this.model().getProperty("/navKey") ?? "");
		for (const item of this.el<NavigationList>("fixedNavigation").getItems() as NavigationListItem[]) {
			if (item.getItems().some((child) => (child as NavigationListItem).getKey() === key)) item.setExpanded(true);
		}
	}

	/** Microsoft Teams in neuem Fenster (Team „Baustellen“, sonst Teams allgemein); die Auswahl bleibt bei der aktuellen Seite. */
	private openTeams(): void {
		window.open(teamsHome(session.data.teams), "_blank", "noopener");
		this.el<NavigationList>("navigationList").setSelectedKey(String(this.model().getProperty("/navKey") ?? ""));
	}

	/** Kopfzeile „Microsoft Teams“: Teams öffnen, Chat starten, Chat-Archiv (im Modus „Teams“ der Weg zu allen Unterhaltungen). */
	onTeams(event: Event): void {
		const source = event.getSource() as Control;
		const items = [
			new MenuItem({ text: "Microsoft Teams öffnen", icon: "sap-icon://collaborate", key: "open" }),
			...(session.data.teams?.canStartChats ? [new MenuItem({ text: "Chat in Teams starten …", icon: "sap-icon://discussion", key: "chat" })] : []),
			...(session.data.permissions["chat.use"] && session.data.teams?.chatReadOnly
				? [new MenuItem({ text: "Chat-Archiv (nur lesen)", icon: "sap-icon://inbox", startsSection: true, key: "archive" })] : []),
		];
		if (items.length === 1) {
			this.openTeams();
			return;
		}
		const menu = new Menu({
			items,
			itemSelected: (e) => {
				const key = (e.getParameter("item") as MenuItem).getKey();
				if (key === "open") this.openTeams();
				if (key === "chat") void pickTeamsChat();
				if (key === "archive") this.nav("/chat");
			},
			closed: () => setTimeout(() => menu.destroy(), 0),
		});
		this.getView()?.addDependent(menu);
		menu.openBy(source, false);
	}

	onNavigate(event: SideNavigation$ItemSelectEvent): void {
		const item = event.getParameter("item") as NavigationListItem;
		const key = item.getKey();
		if (key === "teams") {
			this.openTeams();
			return;
		}
		const entry = navTargets().find((e) => e.key === key);
		if (entry?.path) {
			this.nav(entry.path);
			if (this.getOwnerComponent()?.getModel("device")?.getProperty("/system/phone")) {
				this.el<ToolPage>("toolPage").setSideExpanded(false);
			}
		}
	}

	onToggleSide(): void {
		const page = this.el<ToolPage>("toolPage");
		page.setSideExpanded(!page.getSideExpanded());
	}

	onHome(): void {
		this.nav("/start");
	}

	onSearch(event: SearchField$SearchEvent): void {
		const item = event.getParameter("suggestionItem") as SuggestionItem | undefined;
		if (item?.getKey()) {
			this.nav(item.getKey());
			(event.getSource() as SearchField).setValue("");
			return;
		}
		const value = String(event.getParameter("query") ?? "").trim();
		if (event.getParameter("clearButtonPressed")) return;
		this.nav(value ? `/bauakten?search=${encodeURIComponent(value)}&status=all` : "/bauakten");
	}

	private suggestSeq = 0;

	/** Globale Suche: Bauakten (auch Altakten), Kunden und Dokumente als Vorschläge. */
	async onSuggest(event: Event): Promise<void> {
		const field = event.getSource() as SearchField;
		const value = String(event.getParameter("suggestValue" as never) ?? "").trim();
		const seq = ++this.suggestSeq;
		if (value.length < 2) {
			field.destroySuggestionItems();
			if (!value) await this.suggestRecent(field, seq);
			return;
		}
		const has = (p: string) => session.has(p);
		const [akten, kunden, docs] = await Promise.all([
			has("bauakten.read") ? get<{ items: { id: string; number: string | null; title: string; city: string | null; status: string }[] }>("bauakten", { search: value, limit: 5, status: "all" }).catch(() => ({ items: [] })) : { items: [] },
			has("contacts.read") ? get<{ items?: { id: string; name: string; city: string | null }[] } | { id: string; name: string; city: string | null }[]>("contacts", { search: value, limit: 5 }).catch(() => []) : [],
			has("bauakten.read") ? get<{ items: { file: { id: string; bauakteId: string | null; originalName: string }; bauakteNumber: string | null }[] }>("documents", { search: value, limit: 5 }).catch(() => ({ items: [] })) : { items: [] },
		]);
		if (seq !== this.suggestSeq) return;
		field.destroySuggestionItems();
		const add = (text: string, description: string, icon: string, key: string) =>
			field.addSuggestionItem(new SuggestionItem({ text, description, icon, key }));
		// Verwaltungsbereiche (z. B. „Backup“, „Logo“, „Push“) direkt anspringen.
		for (const area of adminAreas.filter((x) => (!x.permission || has(x.permission)) && session.pathEnabled(x.path) && matchesArea(x, value)).slice(0, 3)) {
			add(area.title, `Verwaltung, ${adminGroups.find((g) => g.key === area.group)?.title ?? ""}`, area.icon, area.path);
		}
		for (const a of akten.items) add(`${a.number ?? "neu"}, ${a.title}`, `Bauakte${a.city ? `, ${a.city}` : ""}`, "sap-icon://folder-full", `/bauakten/${a.id}`);
		const contacts = Array.isArray(kunden) ? kunden : kunden.items ?? [];
		for (const c of contacts.slice(0, 5)) add(c.name, `Kunde${c.city ? `, ${c.city}` : ""}`, "sap-icon://customer", `/kunden/${c.id}`);
		for (const d of docs.items) if (d.file.bauakteId) add(d.file.originalName, `Dokument, ${d.bauakteNumber ?? ""}`, "sap-icon://document", `/bauakten/${d.file.bauakteId}/datei/${d.file.id}?abschnitt=dokumente`);
		field.suggest();
	}

	/** Leeres Suchfeld: die zuletzt geöffneten Bauakten anbieten. */
	private async suggestRecent(field: SearchField, seq: number): Promise<void> {
		const ids = session.has("bauakten.read") ? recentAkten.list(session.data.user?.id) : [];
		const akten = await Promise.all(ids.map((id) => get<{ id: string; number: string | null; title: string; city: string | null }>(`bauakten/${id}`).catch(() => null)));
		// Inzwischen getippt oder das Feld verlassen: nichts mehr aufklappen.
		if (seq !== this.suggestSeq || field.getValue() || !field.getDomRef()?.contains(document.activeElement)) return;
		field.destroySuggestionItems();
		for (const a of akten) {
			if (a) field.addSuggestionItem(new SuggestionItem({ text: `${a.number ?? "neu"}, ${a.title}`, description: `Zuletzt geöffnet${a.city ? `, ${a.city}` : ""}`,
				icon: "sap-icon://history", key: `/bauakten/${a.id}` }));
		}
		field.suggest();
	}

	/** Klick ins leere Suchfeld zeigt „Zuletzt geöffnet“. */
	private offerRecent(): void {
		const field = this.el<SearchField>("globalSearch");
		field.attachBrowserEvent("click", () => {
			if (!field.getValue() && field.getDomRef()?.contains(document.activeElement)) void this.suggestRecent(field, ++this.suggestSeq);
		});
	}

	onNewBauakte(): void {
		void openBauakteWizard({ status: "planned" }).then((created) => {
			if (created) this.nav(`/bauakten/${created.id}${created.startInspection ? "?erstbegehung=1" : ""}`);
		});
	}

	/** Geführtes Formular „Fehler melden / Funktion wünschen“ über der aktuellen Seite. */
	onFeedback(): void {
		void openFeedbackWizard({ onShowMine: (created) => this.nav(`/meine-meldungen/${created.summary.id}`) });
	}

	onQuickCall(): void {
		openQuickCall();
	}

	onAvatar(event: ShellBar$AvatarPressedEvent): void {
		const menu = new Menu({
			title: session.data.user?.displayName ?? "",
			// Gruppiert: Mein Konto · Hilfe und Rückmeldung · Abmelden.
			items: [
				new MenuItem({ text: this.t("settings.title"), icon: "sap-icon://action-settings", tooltip: this.t("shell.settingsTip"), press: () => openSettings() }),
				new MenuItem({ text: this.t("inbox.preferences"), icon: "sap-icon://bell", press: () => openNotificationPreferences() }),
				new MenuItem({ text: this.t("password.title"), icon: "sap-icon://key", press: () => this.nav("/konto/passwort") }),
				new MenuItem({ text: this.t("security.title"), icon: "sap-icon://shield", press: () => this.nav("/konto/sicherheit") }),
				new MenuItem({ text: this.t("shell.whatsNew"), icon: "sap-icon://hint", startsSection: true, press: () => void openWhatsNew() }),
				new MenuItem({ text: this.t("nav.helpdeskNew"), icon: "sap-icon://add-activity", tooltip: this.t("navTip.helpdeskNew"),
					press: () => this.nav("/it-center/helpdesk?neu=1"), visible: session.pathEnabled("/it-center/helpdesk") }),
				new MenuItem({ text: this.t("shell.feedback"), icon: "sap-icon://quality-issue", press: () => this.onFeedback(), visible: session.moduleOn("feedback") }),
				new MenuItem({ text: this.t("shell.myFeedback"), icon: "sap-icon://feedback", press: () => this.nav("/meine-meldungen"), visible: session.moduleOn("feedback") }),
				new MenuItem({ text: this.t("shell.signOut"), icon: "sap-icon://log", startsSection: true, press: () => void this.signOut() }),
			],
			// Erst nach der Auswahl aufräumen (das Ereignis kommt nach dem Schließen).
			closed: () => setTimeout(() => menu.destroy(), 500),
		});
		this.v().addDependent(menu);
		menu.openBy(event.getParameter("avatar") as Control, false);
	}

	private async signOut(): Promise<void> {
		await session.signOut().catch(() => undefined);
		resetWhatsNew();
		this.resetPages();
		this.nav("/anmelden");
	}

	/** Seiten des vorigen Benutzers verwerfen (Daten und Rechte gehören zur Sitzung). */
	private resetPages(): void {
		clearInterval(this.noticeTimer);
		this.noticeTimer = undefined;
		const content = this.el<NavContainer>("content");
		for (const [, view] of this.views) {
			void view.then((v) => {
				content.removePage(v);
				v.destroy();
			});
		}
		this.views.clear();
	}

	private async loadView(name: string): Promise<View> {
		let view = this.views.get(name);
		if (!view) {
			view = this.getOwnerComponent()!.runAsOwner(() => XMLView.create({ viewName: `estrichone.view.${name}` })) as Promise<View>;
			this.views.set(name, view);
		}
		return view;
	}

	/**
	 * Seitenwechsel: Dauert das Laden (Ansicht und erste Daten) länger als 300 ms, erscheint die Ladeanimation.
	 * Sie verschwindet, sobald der zuletzt angeforderte Wechsel fertig ist (spätestens nach 20 s).
	 */
	private async handle(match: RouteMatch | null): Promise<void> {
		const ticket = ++this.sequence;
		BusyIndicator.show(300);
		const safety = setTimeout(() => BusyIndicator.hide(), 20_000);
		try {
			await this.show(match, ticket);
		} finally {
			clearTimeout(safety);
			if (ticket === this.sequence) BusyIndicator.hide();
		}
	}

	private async show(match: RouteMatch | null, ticket: number): Promise<void> {
		if (!session.data.ready) {
			await session.restore();
			// Server beim Start nicht erreichbar: eigenständige Störungsseite, die selbst prüft und hierher zurückkehrt.
			if (session.unreachableAtStart) {
				window.location.replace(outagePage(window.location.pathname + window.location.search));
				return;
			}
		}
		const user = session.data.user;
		if (!match) {
			if (!user || window.location.pathname === "/") {
				this.nav(user ? "/start" : "/anmelden", true);
				return;
			}
			// Unbekannte Adresse (alter Link, Tippfehler): „Seite nicht gefunden“ mit Weg zurück, die Adresse bleibt stehen.
			match = { route: { name: "notFound", pattern: "", view: "StatusPage", title: "nav.notFound" }, params: { kind: "notFound" },
				query: new URLSearchParams(window.location.search), path: window.location.pathname };
		}
		let { route } = match;
		if (route.redirect) {
			this.nav(route.redirect(match.query), true);
			return;
		}
		if (!route.public) {
			if (!user) {
				// Portal: eigene Anmeldeseite mit Firmenlogo.
				this.nav(`${route.portal ? "/portal/anmelden" : "/anmelden"}?ziel=${encodeURIComponent(match.path + window.location.search)}`, true);
				return;
			}
			if (session.data.mustChangePassword && route.name !== "password" && route.name !== "portalPassword") {
				this.nav(session.isPortalUser ? "/portal/passwort" : "/konto/passwort", true);
				return;
			}
		}
		// Subunternehmerportal: Portalkonten sehen nur das Portal (und den Passwortwechsel, ohne Programmrahmen).
		if (!route.public && session.isPortalUser) {
			if (!route.portal) {
				this.nav(session.data.mustChangePassword ? "/portal/passwort" : "/portal", true);
				return;
			}
			route = { ...route, bare: true };
		} else if (route.portal && !route.public) {
			this.nav("/start", true);
			return;
		}
		if (!route.public && !session.isPortalUser) {
			// Seite eines abgeschalteten Moduls (Einstellungen › Module), z. B. über ein Lesezeichen: klare Hinweisseite statt Fehlern.
			const disabledModule = session.disabledModuleOf(match.path + window.location.search);
			if (disabledModule) {
				match = { ...match, route: { ...route, view: "ModuleDisabled", bare: false, title: "nav.moduleDisabled" }, params: { ...match.params, module: disabledModule } };
				route = match.route;
			} else if ((route.permission && !session.has(route.permission)) || (route.anyPermission && !route.anyPermission.some((p) => session.has(p)))) {
				// Keine Berechtigung für diese Seite (Lesezeichen, geteilter Link): klare Hinweisseite statt stiller Umleitung.
				match = { ...match, route: { ...route, view: "StatusPage", bare: false, title: "nav.forbidden" }, params: { ...match.params, kind: "forbidden" } };
				route = match.route;
			}
			this.refreshShell();
			// Bis zum Pflichtwechsel gibt der Server nichts heraus: keine Verzeichnis-/Hinweisabfragen.
			if (!session.data.mustChangePassword) {
				void session.people();
				this.startNotices();
			}
			// Aus einer Pushnachricht geöffnet: als gelesen markieren.
			const nid = match.query.get("nid");
			if (nid) {
				void markRead(nid).then(() => this.loadNotices()).catch(() => undefined);
				const query = new URLSearchParams(window.location.search);
				query.delete("nid");
				window.history.replaceState(window.history.state, "", window.location.pathname + (query.size ? `?${query.toString()}` : ""));
			}
		}
		// Seiten für Kunden und Subunternehmer im Carbon-Design (css/carbon.css), das Programm bleibt im Horizon-Design.
		const portalPage = route.name.startsWith("portal") || route.view.startsWith("public.");
		document.body.classList.toggle("eoCarbon", portalPage);
		this.model().setProperty("/portalPage", portalPage);
		const root = this.el<App>("root");
		const containerId = route.public ? "authNav" : route.bare ? "bareNav" : "content";
		const container = this.el<NavContainer>(containerId);
		const page = route.public ? this.el<Page>("authPage") : route.bare ? this.el<Page>("barePage") : this.el<ToolPage>("toolPage");
		const view = await this.loadView(route.view);
		if (ticket !== this.sequence) return;
		if (!container.getPages().includes(view)) {
			container.addPage(view);
		}
		container.to(view, "show");
		root.to(page.getId(), "show");
		for (const other of ["authNav", "bareNav", "content"].filter((id) => id !== containerId)) {
			this.el<NavContainer>(other).removeAllPages();
		}
		this.model().setProperty("/navKey", navKeyFor(route.nav, match.query));
		this.markNav();
		if (route.nav && isAdminKey(route.nav) && route.nav !== "adminHub") this.adminBreadcrumbs(view, route.title);
		document.title = route.title ? `${this.t(route.title)} (EstrichONE)` : "EstrichONE";
		const controller = view.getController() as BaseController | undefined;
		try {
			await controller?.onRouteMatched?.(match);
		} catch (error) {
			this.showError(error);
		}
	}

	// Hinweise in der ShellBar: fällige Wiedervorlagen, offene Tickets, Geräte zur Freigabe, überfällige Aufgaben.

	private startNotices(): void {
		if (this.noticeTimer) return;
		void refreshWebPush();
		void this.loadNotices();
		void this.loadChat();
		void this.loadCounts();
		// Nach der Anmeldung bzw. nach einem Server-Update einmal „Was gibt's Neues“.
		void checkWhatsNew(session.userId ?? undefined);
		this.noticeTimer = setInterval(() => void this.loadNotices(), 120_000);
		this.chatTimer = setInterval(() => { void this.loadChat(); void this.loadCounts(); }, 30_000);
	}

	/** Zahlen am Menü: neue Anfragen und solche, deren Kunde auf Antwort wartet, sowie Belegvorschläge zur Prüfung. */
	private async loadCounts(): Promise<void> {
		await Promise.all([
			this.loadCount("inquiries", "/anfragen", "contacts.read", "inquiries/open-count"),
			this.loadCount("voucherSuggestions", "/belegvorschlaege", "lexware.suggestions", "lexware/suggestions/count"),
		]);
		this.markCounts();
	}

	private async loadCount(key: string, path: string, permission: string, source: string): Promise<void> {
		const show = !!session.data.user && session.has(permission) && session.pathEnabled(path);
		this.navCounts[key] = show ? (await get<{ count: number }>(source).catch(() => ({ count: this.navCounts[key] }))).count : 0;
	}

	private markCounts(): void {
		const items = (this.el<NavigationList>("navigationList").getItems() as unknown as NavigationListItem[]).flatMap((i) => [i, ...(i.getItems() as NavigationListItem[])]);
		for (const [key, n] of Object.entries(this.navCounts)) this.markCount(items.find((i) => i.getKey?.() === key), n);
	}

	private markCount(item: NavigationListItem | undefined, n: number): void {
		const dom = item?.getDomRef() as HTMLElement | null | undefined;
		if (!item || !dom) return;
		const target = (dom.querySelector("a") ?? dom) as HTMLElement;
		// Eigenes Element statt ::after: Dort zeichnet UI5 den Fokusrahmen.
		target.querySelector(".eoNavCount")?.remove();
		if (n) {
			const count = document.createElement("span");
			count.className = "eoNavCount";
			count.textContent = n > 99 ? "99+" : String(n);
			target.append(count);
		}
		target.setAttribute("aria-label", n ? `${item.getText()}, ${n} offen` : item.getText());
	}

	/** Ungelesene Chatnachrichten (Badge an der Sprechblase in der Kopfzeile). */
	private async loadChat(): Promise<void> {
		if (!session.data.user || !session.has("chat.use")) {
			this.model().setProperty("/chatUnread", 0);
			return;
		}
		const status = await chatStatus().catch(() => null);
		this.model().setProperty("/chatUnread", status?.unreadCount ?? 0);
	}

	onChat(): void {
		this.nav("/chat");
	}

	private async loadNotices(): Promise<void> {
		const items: Notice[] = [];
		const today = isoDay(new Date());
		const tasks: Promise<void>[] = [];
		// Postfach: Ereignisse und Nachrichten aus dem Büro. Hinweise zu denselben Objekten werden nicht doppelt gezeigt.
		const box = await inbox({ limit: 8 }).catch(() => ({ items: [] as NotificationItem[], unreadCount: 0 }));
		const covered = new Set(box.items.filter((n) => !n.readAt && n.objectId).map((n) => n.objectId));
		if (session.has("contacts.read") && session.moduleOn("calls")) {
			tasks.push(get<CallResponse[]>("calls", { due: true }).then((calls) => {
				for (const c of calls.slice(0, 10)) {
					items.push({ title: `${this.t("notice.followUp")}: ${[c.callerName, c.company ?? c.customerName].filter(Boolean).join(", ") || "–"}`,
						description: c.subject ?? c.notes?.slice(0, 80) ?? "", icon: "sap-icon://call", path: "/anrufe", priority: "Medium" });
				}
			}));
		}
		// Neue Antworten in eigenen bzw. zu bearbeitenden Tickets (für alle Benutzer).
		const unreadIds = new Set<string>();
		const unreadTask = (session.moduleOn("helpdesk") ? get<{ count: number; items: { id: string; number: string; title: string }[] }>("tickets/unread")
			: Promise.resolve({ count: 0, items: [] })).then((unread) => {
			for (const t of unread.items.slice(0, 10)) {
				unreadIds.add(t.id);
				if (covered.has(t.id)) continue;
				items.push({ title: `${t.number}: ${t.title}`, description: this.t("notice.ticketReply"), icon: "sap-icon://comment",
					path: `/it-center/helpdesk/${t.id}`, priority: "Medium" });
			}
		}).catch(() => undefined);
		tasks.push(unreadTask);
		if (session.has("helpdesk.agent")) {
			tasks.push(unreadTask.then(() => get<TicketSummary[]>("tickets", { filter: "open" })).then((tickets) => {
				for (const t of tickets.filter((x) => (x.status === "new" || x.reporterBlocked) && !unreadIds.has(x.id)).slice(0, 10)) {
					items.push({ title: `${t.number}: ${t.title}`, description: t.reporterBlocked ? this.t("notice.blocked") : this.t("notice.newTicket"),
						icon: "sap-icon://headset", path: `/it-center/helpdesk/${t.id}`, priority: t.reporterBlocked ? "High" : "Medium" });
				}
			}));
		}
		if (session.has("devices.manage")) {
			tasks.push(get<DeviceResponse[]>("devices").then((devices) => {
				const pending = devices.filter((d) => d.status === "pending");
				if (pending.length) {
					items.push({ title: this.t("notice.devices", [pending.length]), description: pending.map((d) => d.name).join(", "),
						icon: "sap-icon://iphone", path: "/it-center/geraete", priority: "Medium" });
				}
			}));
		}
		if (session.has("work.read")) {
			tasks.push(get<WorkItemDto[]>("work-items/mine").then((work) => {
				for (const w of work.filter((x) => x.status !== "done" && x.dueDate && x.dueDate < today && !covered.has(x.id)).slice(0, 10)) {
					items.push({ title: `${this.t("notice.overdue")}: ${w.title}`, description: w.dueDate ? `fällig seit ${date(w.dueDate)}` : "", icon: "sap-icon://alert",
						path: w.bauakteId ? `/bauakten/${w.bauakteId}?abschnitt=aufgaben` : "/tagesuebersicht", priority: "High" });
				}
			}));
		}
		await Promise.allSettled(tasks);
		const total = box.unreadCount + items.length;
		this.model().setProperty("/notifications", { count: total ? String(total > 99 ? "99+" : total) : "", items, inbox: box.items, unread: box.unreadCount });
		if ("setAppBadge" in navigator) void (navigator as Navigator & { setAppBadge(n: number): Promise<void> }).setAppBadge(box.unreadCount).catch(() => undefined);
	}

	/** Glocke: Postfach (neueste 8) und Hinweise; Aktionen „Alle gelesen“, „Alle anzeigen“, „Nachricht senden“, Einstellungen. */
	onNotifications(event: ShellBar$NotificationsPressedEvent): void {
		const data = this.model().getProperty("/notifications") as { items: Notice[]; inbox: NotificationItem[]; unread: number };
		const list = new List({ noDataText: this.t("notice.none"), showSeparators: "Inner" });
		list.addStyleClass("eoNotificationList");
		const open = (path: string | null) => {
			popover.close();
			if (path) this.nav(path);
		};
		list.addItem(new GroupHeaderListItem({ title: data.unread ? this.t("inbox.unread", [data.unread]) : this.t("inbox.title") }));
		if (!data.inbox.length) {
			list.addItem(new StandardListItem({ title: this.t("inbox.empty"), type: "Inactive" }));
		}
		for (const n of data.inbox) {
			list.addItem(new NotificationListItem({
				title: n.title, description: n.body ?? "", datetime: relativeTime(n.createdAt), unread: !n.readAt,
				priority: n.urgency === "high" ? "High" : "None", authorName: n.senderName ?? "", authorPicture: CATEGORY_ICONS[n.category],
				showCloseButton: false, truncate: true, showButtons: false,
				press: () => {
					if (!n.readAt) void markRead(n.id).then(() => this.loadNotices()).catch(() => undefined);
					open(n.link ?? "/benachrichtigungen");
				},
			}));
		}
		if (data.items.length) {
			list.addItem(new GroupHeaderListItem({ title: this.t("notice.title") }));
			for (const n of data.items) {
				list.addItem(new StandardListItem({
					title: n.title, description: n.description, icon: n.icon, type: "Navigation", wrapping: true,
					highlight: n.priority === "High" ? "Error" : n.priority === "Medium" ? "Warning" : "None",
					press: () => open(n.path),
				}));
			}
		}
		const header = new Toolbar({
			content: [new Title({ text: this.t("inbox.popoverTitle"), level: "H2" }), new ToolbarSpacer(),
				new Button({ text: this.t("inbox.markAll"), type: "Transparent", enabled: data.unread > 0, press: async () => {
					await markAllRead().catch((error: unknown) => this.showError(error));
					popover.close();
					void this.loadNotices();
				} }),
				new Button({ icon: "sap-icon://action-settings", type: "Transparent", tooltip: this.t("inbox.preferences"), press: () => {
					popover.close();
					openNotificationPreferences();
				} }),
			],
		});
		const footer = new Toolbar({
			content: [
				new Button({ text: this.t("inbox.showAll"), type: "Transparent", press: () => open("/benachrichtigungen") }),
				new ToolbarSpacer(),
				...(session.has("notifications.send")
					? [new Button({ text: this.t("inbox.send"), icon: "sap-icon://paper-plane", type: "Transparent", press: () => open("/verwaltung/nachrichten?neu=1") })]
					: []),
			],
		});
		const popover: ResponsivePopover = new ResponsivePopover({
			customHeader: header, contentWidth: "28rem", contentHeight: "auto", placement: "Bottom", content: [list], footer,
			afterClose: () => popover.destroy(),
		});
		popover.addStyleClass("eoNotificationPopover");
		this.v().addDependent(popover);
		popover.openBy(event.getParameter("button") as Control);
	}

	/** Hinweis „Sicherheitsupdate verfügbar“ ausblenden (Sicherheitsupdates nur für diese Sitzung). */
	onUpdateHintClose(): void {
		updateHints.dismiss();
	}

	onNoticeClose(event: UI5Event): void {
		const key = (event.getSource() as Control).getBindingContext("notices")?.getProperty("key") as string | undefined;
		if (key) notices.dismiss(key);
	}

	onNoticeDetails(event: UI5Event): void {
		const key = (event.getSource() as Control).getBindingContext("notices")?.getProperty("key") as string | undefined;
		if (key) notices.details(key);
	}

	onNoticeToggle(): void {
		notices.toggleExpanded();
	}

	onMaintenanceAdmin(): void {
		notices.adminLogin();
	}

	/** Hinweis „EstrichONE wurde aktualisiert“ auf der Anmeldeseite schließen. */
	onUpdateDoneClose(): void {
		notices.dismissUpdateDone();
	}

	onMaintenanceRecheck(): void {
		void notices.recheck();
	}

	/** Kundenportal gesperrt: Seite neu laden. */
	onReload(): void {
		window.location.reload();
	}

	onOutageRetry(): void {
		void notices.retryOutage();
	}
}

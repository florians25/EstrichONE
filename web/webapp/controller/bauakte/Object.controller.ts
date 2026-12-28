import Element from "sap/ui/core/Element";
import { bauakteStamp } from "../../util/bauakteStamp";
import BaseController from "../BaseController";
import type View from "sap/ui/core/mvc/View";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type ObjectPageLayout from "sap/uxap/ObjectPageLayout";
import type ObjectPageSection from "sap/uxap/ObjectPageSection";
import type MenuItem from "sap/m/MenuItem";
import EventBus from "sap/ui/core/EventBus";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Input from "sap/m/Input";
import Label from "sap/m/Label";
import Text from "sap/m/Text";
import MessageStrip from "sap/m/MessageStrip";
import MessageBox from "sap/m/MessageBox";
import Menu from "sap/m/Menu";
import MenuItemControl from "sap/m/MenuItem";
import ResponsivePopover from "sap/m/ResponsivePopover";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import VBox from "sap/m/VBox";
import { ValueState } from "sap/ui/core/library";
import { del, get, post, problemMessage, put } from "../../util/api";
import { akte } from "../../util/akteStore";
import { akteAccess } from "../../util/akteAccess";
import { saveBauakte, type BauakteChanges } from "../../util/bauakte";
import { isoDay, parseDay } from "../../util/days";
import { address, area, cmNumber, date } from "../../util/format";
import { openForm } from "../../util/forms";
import { openMaterialRequest } from "../../util/materialRequestDialog";
import { archiveAfterCompletion, askComplete } from "../../util/completeDialog";
import { assignmentKinds, bauaktePhase, phaseOf, phaseSteps, visiblePhases } from "../../util/labels";
import { openPhaseDialog } from "../../util/phaseDialog";
import type {
	BauakteDetail, BauakteHint, BauakteMember, BauaktePhase, ContactResponse, DirectoryUser,
} from "../../util/models";
import type { RouteMatch } from "../../util/router";
import { session } from "../../util/session";
import { bauakteGroup, chatStatus, createBauakteGroup, type ChatBauakteGroup } from "../../util/chat";
import {
	createAkteTeamsChat, deleteAkteTeams, linkAkteTeams, loadAkteTeams, openTeamsLink, unlinkAkteTeams,
} from "../../util/teamsAkte";
import type { BauakteTeams } from "../../util/teams";
import { openActivityDialog } from "../../util/activityDialog";
import { runAcceptance } from "../../util/acceptanceFlow";
import { openInitialInspectionWizard } from "../../util/inspectionWizard";
import { askWaiveInitialInspection } from "../../util/inspectionWaiverDialog";
import { openArchiveProof } from "../../util/archiveProof";
import { openCustomerMail } from "../../util/customerMail";
import { akteContextOf } from "../../util/akteHeader";
import { catalog, textBlocks, type BauakteTemplate, type TextBlock } from "../../util/catalog";
import { priorities, projectView } from "../../util/project";
import { REMARKS_LABEL, REMARKS_MAX, SITE_NOTES_LABEL, SITE_NOTES_MAX, SITE_NOTES_PLACEHOLDER } from "../../util/freeText";
import { bauakteSchema, fieldsOf, keyFacts, keyFieldKeys, photoKey, viewGroups, type FormSchema } from "../../util/formSchema";
import { SITE_CONDITION_FIELDS, siteConditions } from "../../util/siteConditions";
import { freeTextBlocks, type FreeTextBlock } from "../../util/freeText";
import { openMapDialog } from "../../util/mapDialog";
import { dossierStrip } from "../../util/dossier";
import { lexwareVisible } from "../../util/lexware";
import { recentAkten } from "../../util/recentAkten";
import { shortPersonName } from "../../util/personName";
import { tabVariables } from "../../util/akteTabs";
import { openRoute, routeTo } from "../../util/route";

/** Abschnitte der Objektseite: Schlüssel (Adresse ?abschnitt=…) → eingebettete View. */
const sections: Record<string, string> = {
	uebersicht: "secOverview", dokumente: "secDocuments", fotos: "secPhotos", dokumentation: "secDocumentation", bautagebuch: "secDiary", raeume: "secRooms",
	aufgaben: "secWork", material: "secMaterial", einsaetze: "secAssignments", kontakte: "secContacts", notizen: "secNotes",
	aufmass: "secMeasurements", plaene: "secPlans", rechnungen: "secInvoices", kundenportal: "secCustomerPortal", subunternehmer: "secSubcontractors",
};

/** Reiter „Lexware Office“ (Adresse ?abschnitt=rechnungen, auch ?abschnitt=lexware). */
const LEXWARE_KEY = "rechnungen";
const sectionAliases: Record<string, string> = { lexware: LEXWARE_KEY, tagebuch: "bautagebuch" };

export interface SectionController {
	show(bauakteId: string): Promise<void> | void;
}

const hintTypes: Record<string, string> = { info: "Information", success: "Success", warning: "Warning", danger: "Error" };

/**
 * Hinweise, die der Kopf schon an anderer Stelle zeigt (Erstbegehung, Belegreife, Status, Offen, Nächster Einsatz); alle übrigen
 * stehen gesammelt unter „Hinweise“, damit der Kopf ruhig bleibt.
 */
const headCoveredHints = new Set(["initial_inspection_missing", "cm_ready", "cm_not_ready", "declined", "paused", "defects_open", "work_overdue",
	"assignment_today", "assignment_next"]);
const hintOrder: Record<string, number> = { danger: 0, warning: 1, info: 2, success: 3 };
const hintIcons: Record<string, string> = {
	danger: "sap-icon://error", warning: "sap-icon://alert", info: "sap-icon://information", success: "sap-icon://sys-enter-2",
};

/**
 * Bauakte als Objektseite (sap.uxap): dynamischer Kopf mit Status-Workflow, Kennzahlen, Mini-Karte und Hinweisen;
 * Abschnitte als eigene Views, die beim Öffnen laden.
 * @namespace estrichone.controller.bauakte
 */
export default class ObjectController extends BaseController {
	private id = "";
	private section = "uebersicht";

	onInit(): void {
		this.local({ busy: false, listShown: false, bauakte: null, customer: null, members: [], hints: [], markers: [], kpi: {}, head: {} }, "akte");
		const bus = EventBus.getInstance();
		bus.subscribe("bauakte", "updated", (_c: string, _e: string, data: object) => {
			const updated = (data as { bauakte: BauakteDetail }).bauakte;
			if (updated.id === this.id) {
				this.apply(updated);
				void this.loadSide();
			}
		});
		bus.subscribe("bauakte", "changed", (_c: string, _e: string, data: object) => {
			if ((data as { id: string }).id === this.id) {
				void this.loadHints();
				void this.loadKpis();
			}
		});
		// Serverseitige Folgen (z. B. Status nach Abnahme): Akte neu laden.
		bus.subscribe("bauakte", "reload", (_c: string, _e: string, data: object) => {
			if ((data as { id: string }).id === this.id) void this.onReload();
		});
	}

	private m() {
		return this.model("akte");
	}

	private cur(): BauakteDetail {
		return this.m().getProperty("/bauakte") as BauakteDetail;
	}

	async show(match: RouteMatch): Promise<void> {
		const id = match.params.id;
		const asked = match.query.get("abschnitt") ?? (match.route.name === "bauakteItem" ? match.params.section : null);
		const wanted = asked ? sectionAliases[asked] ?? asked : null;
		this.m().setProperty("/listShown", match.query.get("liste") === "1");
		let section = wanted && sections[wanted] ? wanted : wanted === "datei" ? this.section : "uebersicht";
		// Lexware Office nur mit Modul und Leserecht (sonst wäre der Reiter unsichtbar ausgewählt).
		if (section === LEXWARE_KEY && !lexwareVisible(session.data.modules ?? {}, session.data.permissions ?? {})) section = "uebersicht";
		if (id !== this.id) {
			this.id = id;
			this.section = section;
			akte.clear(id);
			this.m().setData({ busy: true, listShown: match.query.get("liste") === "1", bauakte: null, customer: null, members: [], hints: [], markers: [], kpi: {}, head: {} });
			try {
				this.apply(await get<BauakteDetail>(`bauakten/${id}`));
			} catch (error) {
				this.m().setProperty("/busy", false);
				this.showError(error, this.t("akte.notFound"));
				this.nav("/bauakten", true);
				return;
			}
			this.m().setProperty("/busy", false);
			void this.loadSide();
			void this.loadHints();
			void this.loadKpis();
		}
		this.select(section);
		// Ältere Adressen (Fenster bzw. ?abschnitt=lexware) und gesperrte Reiter: Adresse auf den tatsächlich gezeigten Reiter setzen.
		if (asked && asked !== "datei" && asked !== section && match.query.has("abschnitt")) this.setQuery({ abschnitt: section === "uebersicht" ? null : section });
		if (match.query.get("erstbegehung") === "1") {
			// Aus dem Anlage-Assistenten: nahtlos in die Erstbegehung der neuen Akte.
			this.nav(`/bauakten/${id}?abschnitt=dokumentation`, true);
			EventBus.getInstance().publish("bauakte", "docuTab", { id, tab: "erstbegehung" });
			void this.startInspection(id);
		}
	}

	private async startInspection(id: string): Promise<void> {
		const files = await akte.files(id).catch(() => []);
		if (await openInitialInspectionWizard({ bauakteId: id, photos: files.filter((f) => f.kind === "photo"), corrects: null })) {
			this.toast("Erstbegehung gespeichert");
			akte.invalidate(id, "inspections", "work", "files");
			EventBus.getInstance().publish("bauakte", "reload", { id });
		}
	}

	private page(): ObjectPageLayout {
		return this.v().byId("objectPage") as ObjectPageLayout;
	}

	private select(key: string): void {
		this.section = key;
		const target = this.v().byId(key) as ObjectPageSection;
		if (this.page().getSelectedSection() !== target.getId()) {
			this.page().setSelectedSection(target);
		}
		void this.activate(key);
	}

	private async activate(key: string): Promise<void> {
		const view = this.v().byId(sections[key]) as View;
		await view.loaded();
		const controller = view.getController() as unknown as SectionController;
		try {
			await controller.show(this.id);
		} catch (error) {
			this.showError(error);
		}
	}

	onSectionNavigate(event: Event): void {
		const section = (event as unknown as { getParameter(n: string): ObjectPageSection }).getParameter("section");
		const key = Object.keys(sections).find((k) => this.v().byId(k) === section) ?? "uebersicht";
		this.setQuery({ abschnitt: key });
		this.section = key;
		void this.activate(key);
	}

	/** Freitexte als Textblöcke (Übersicht); aufgeklappte Blöcke bleiben beim Aktualisieren offen. */
	private applyFreeTexts(b: BauakteDetail, schema: FormSchema | null): void {
		const m = this.m();
		const previous = (m.getProperty("/freeTexts") as FreeTextBlock[] | undefined) ?? [];
		const same = m.getProperty("/freeTextsFor") === b.id;
		m.setProperty("/freeTextsFor", b.id);
		m.setProperty("/freeTexts", freeTextBlocks(schema, b).map((x) => ({
			...x, expanded: same && previous.some((p) => p.key === x.key && p.expanded),
		})));
	}

	/** Bauakte übernehmen und abgeleitete Kopfangaben berechnen. */
	private apply(b: BauakteDetail): void {
		const m = this.m();
		m.setProperty("/bauakte", b);
		recentAkten.add(session.data.user?.id, b.id);
		// Phase (ältere Server: aus dem Status), Statusfluss.
		const phase = phaseOf(b);
		m.setProperty("/phase", phase);
		m.setProperty("/flow", phaseSteps(phase));
		this.applyAccess();
		const place = address(b);
		const known = place !== "–";
		m.setProperty("/routeUrl", (b.latitude !== null && b.longitude !== null) || known
			? routeTo({ latitude: b.latitude, longitude: b.longitude, address: known ? place : null }, b.latitude !== null && b.longitude !== null
				? `https://www.openstreetmap.org/directions?to=${b.latitude}%2C${b.longitude}`
				: `https://www.openstreetmap.org/search?query=${encodeURIComponent(place)}`)
			: "");
		m.setProperty("/placeText", place);
		m.setProperty("/projectView", projectView(b.project));
		// Priorität nur, wenn hoch oder dringend; Merkmale wie Estrichart oder Dicke stehen in den Basisdaten.
		const priority = b.project?.priority;
		m.setProperty("/head/priority", priority === "high" || priority === "urgent" ? priorities[priority].text : "");
		// Wunschtermin des Kunden im Kopf und bei den Terminen; Baustellenbedingungen als eigener Block in der Übersicht.
		m.setProperty("/head/desiredDate", b.project?.desiredDate ? date(b.project.desiredDate) : "");
		m.setProperty("/siteConditions", siteConditions(b.project));
		m.setProperty("/siteConditionsFilled", siteConditions(b.project).length > 0);
		this.applyFreeTexts(b, null);
		void bauakteSchema().then((schema) => {
			if (!schema || this.cur()?.id !== b.id) return;
			// Wichtigste Angaben oben (Verwaltung › Stammdaten), alle übrigen unter „Alle Basisdaten“.
			m.setProperty("/keyFacts", keyFacts(schema, b));
			// Leere Felder entfallen (keine Spalten voller Striche); Termine stehen in der Übersicht unter „Termine“.
			m.setProperty("/projectGroups", viewGroups(schema, b, { skipTextareas: true, skipEmpty: true,
				skipKeys: [...keyFieldKeys(schema), ...SITE_CONDITION_FIELDS, "desiredDate", "plannedStart", "plannedEnd"] }));
			m.setProperty("/siteConditions", siteConditions(b.project, (key) => schema.lists.residualSand?.find((o) => o.key === key)?.label));
			// Fotos zu Feldern der Basisdaten (Mischplatz): Vorschaubilder unter „Alle Basisdaten“.
			m.setProperty("/fieldPhotos", fieldsOf(schema).flatMap((f) => {
				const key = photoKey(f);
				if (!key) return [];
				const ids = ((b.project as Record<string, unknown> | null)?.[key] as string[] | null | undefined) ?? [];
				return [{ key, label: f.key === "mixingSite" ? "Fotos zum Mischplatz" : `Fotos: ${f.label}`, field: f.label,
					photos: ids.map((id, i) => ({ id, url: `/api/v1/files/${id}/content?variant=thumb`, alt: `${f.label}, Foto ${i + 1}` })) }];
			}));
			this.applyFreeTexts(b, schema);
		});
		m.setProperty("/subtitle", "");
		if (b.templateKey) {
			void catalog<BauakteTemplate>("bauakteTemplate").then((list) => {
				const t = list.find((x) => x.id === b.templateKey);
				if (t && this.cur()?.id === b.id) m.setProperty("/subtitle", `Vorlage: ${t.name}`);
			}).catch(() => undefined);
		}
		m.setProperty("/periodText", b.plannedStart || b.plannedEnd ? `${date(b.plannedStart)} bis ${date(b.plannedEnd)}` : "–");
		m.setProperty("/markers", b.latitude !== null && b.longitude !== null
			? [{ id: b.id, latitude: b.latitude, longitude: b.longitude, color: bauaktePhase[phaseOf(b)].color, label: b.title }] : []);
		this.updateContactFacts();
		document.title = `${b.number ?? ""} ${b.title} (EstrichONE)`.trim();
		void this.loadChatGroup(b.id);
		if (this.m().getProperty("/teamsFor") !== b.id) void loadAkteTeams(this.m(), b.id, session.data.teams?.available === true);
	}

	/** Baustellen-Chat: nur bei eingeschaltetem Chat und Recht; Link in die Gruppe bzw. Anlegen. */
	private async loadChatGroup(bauakteId: string): Promise<void> {
		const m = this.m();
		if (m.getProperty("/chatGroupFor") === bauakteId) return;
		m.setProperty("/chatGroupFor", bauakteId);
		m.setProperty("/chatGroup", null);
		const status = await chatStatus().catch(() => null);
		// Modus „Microsoft Teams“: statt Baustellen-Chat „In Teams öffnen“ (Archiv bleibt unter Chat-Archiv lesbar).
		if (!status?.canUse || session.data.teams?.chatReadOnly) return;
		const group = await bauakteGroup(bauakteId).catch(() => null);
		if (m.getProperty("/chatGroupFor") === bauakteId) m.setProperty("/chatGroup", group);
	}

	/** Microsoft Teams: Untermenü „Teamchat“ im Menü „Aktionen“ (öffnen, anlegen, verknüpfen, löschen, lösen). */
	onTeamsMenu(event: Event): void {
		const item = event.getSource() as unknown as MenuItem;
		void this.onTeamsMenuKey(item.getKey());
	}

	/** Chat-Symbol im Kopf im Modus „Microsoft Teams“: verknüpften Chat öffnen, sonst anlegen. */
	onTeamsChat(): void {
		void this.onTeamsMenuKey(this.m().getProperty("/teams/link") ? "open" : "create");
	}

	private async onTeamsMenuKey(key: string): Promise<void> {
		const m = this.m();
		const id = this.cur()?.id;
		if (!id) return;
		try {
			if (key === "open") openTeamsLink((m.getProperty("/teams") as BauakteTeams | null)?.link);
			if (key === "create") await createAkteTeamsChat(m, id);
			if (key === "link") await linkAkteTeams(m, id);
			if (key === "delete") {
				const result = await deleteAkteTeams(m, id);
				if (result) this.toast(result === "deleted" ? "Teams-Chat gelöscht" : "Verknüpfung gelöst");
			}
			if (key === "unlink" && await this.confirm("Verknüpfung mit Teams lösen? Chat bzw. Kanal und alle Nachrichten bleiben in Teams erhalten.",
				{ action: "Lösen", danger: true })) {
				await unlinkAkteTeams(m, id);
				this.toast("Verknüpfung gelöst");
			}
		} catch (error) {
			this.showError(error, "Microsoft Teams");
		}
	}

	async onChatGroup(): Promise<void> {
		const m = this.m();
		const group = m.getProperty("/chatGroup") as ChatBauakteGroup | null;
		if (!group) return;
		if (group.conversationId && group.member) {
			this.nav(`/chat/${group.conversationId}`);
			return;
		}
		if (!group.canCreate) {
			MessageBox.information("Die Baustellen-Gruppe gibt es schon, Sie sind aber kein Mitglied. Bitte an die Bauleitung wenden.");
			return;
		}
		try {
			const created = await createBauakteGroup(group.bauakteId);
			this.nav(`/chat/${created.id}`);
		} catch (error) {
			this.showError(error);
		}
	}

	private updateContactFacts(): void {
		const m = this.m();
		const b = this.cur();
		const customer = m.getProperty("/customer") as ContactResponse | null;
		m.setProperty("/phone", b?.siteContactPhone ?? customer?.phone ?? "");
		m.setProperty("/mail", b?.siteContactEmail ?? customer?.email ?? "");
		const members = (m.getProperty("/members") as BauakteMember[]) ?? [];
		const responsible = session.name(b?.responsibleUserId);
		m.setProperty("/responsibleName", responsible);
		m.setProperty("/createdDate", b ? new Intl.DateTimeFormat("de-DE", { dateStyle: "medium" }).format(new Date(b.createdAt)) : "");
		const stamp = b ? bauakteStamp(b, (id) => session.name(id)) : null;
		m.setProperty("/stamp", stamp);
		m.setProperty("/assignedText", members.length === 0 ? session.shortName(b?.responsibleUserId) : members.length === 1 ? shortPersonName(members[0].displayName) : `${session.shortName(b?.responsibleUserId)} +${members.length - 1}`);
		this.applyAccess();
	}

	/** Bearbeiten nur, wenn zugeteilt (oder „Alle Bauakten bearbeiten“); sonst „Nur ansehen“ mit Eintragen-Knopf. */
	private applyAccess(): void {
		const m = this.m();
		const access = akteAccess(this.cur(), (m.getProperty("/members") as BauakteMember[]) ?? [], session.userId, session.has("bauakten.edit"));
		m.setProperty("/writable", access.writable);
		m.setProperty("/readOnly", access.readOnly);
		m.setProperty("/canEdit", access.canEdit);
		m.setProperty("/canAssignMe", access.canJoin);
		m.setProperty("/canLeave", access.canLeave);
	}

	/** „Mich als Beteiligten eintragen“ (wie in der App): danach darf man die Bauakte bearbeiten. */
	async onAssignMe(): Promise<void> {
		const b = this.cur();
		try {
			await post(`bauakten/${b.id}/members/me`);
			this.toast(this.t("akte.joined"));
			await this.refreshAccess();
		} catch (error) {
			this.showError(error);
		}
	}

	/** „Als Beteiligter austragen“: Bauakte bleibt sichtbar, ist danach (ohne andere Zuteilung) nur noch zum Ansehen. */
	async onLeave(): Promise<void> {
		const b = this.cur();
		if (!await this.confirm(this.t("akte.leaveConfirm"), { action: this.t("akte.leave") })) return;
		try {
			await del(`bauakten/${b.id}/members/me`);
			this.toast(this.t("akte.left"));
			await this.refreshAccess();
		} catch (error) {
			this.showError(error);
		}
	}

	/** Nach Ein- oder Austragen: Bearbeitbarkeit neu laden, Abschnitte aktualisieren. */
	private async refreshAccess(): Promise<void> {
		const id = this.cur().id;
		this.apply(await get<BauakteDetail>(`bauakten/${id}`));
		await this.loadSide();
		EventBus.getInstance().publish("bauakte", "reload", { id });
	}

	/** Kopf „Offen“: zu Aufgaben & Mängel. */
	onToWork(): void {
		this.select("aufgaben");
		this.setQuery({ abschnitt: "aufgaben" });
	}

	/** Material anfordern: eigenes Fenster, ohne den Abschnitt zu wechseln. */
	onOrderMaterial(): void {
		const b = this.cur();
		void openMaterialRequest({ bauakteId: b.id, title: [b.number, b.title].filter(Boolean).join(" ") });
	}

	/** Letzte Aktivitäten im eigenen Fenster (Wer/Wann/Was, alt → neu). */
	async onActivities(): Promise<void> {
		const b = this.cur();
		try {
			const entries = await akte.history(b.id);
			openActivityDialog(entries, akteContextOf(this.m().getData() as Parameters<typeof akteContextOf>[0]));
		} catch (error) {
			this.showError(error);
		}
	}

	private async loadSide(): Promise<void> {
		const b = this.cur();
		await session.people();
		const [members, customer] = await Promise.all([
			get<BauakteMember[]>(`bauakten/${b.id}/members`).catch(() => [] as BauakteMember[]),
			b.customerId && session.has("contacts.read") ? get<ContactResponse>(`contacts/${b.customerId}`).catch(() => null) : Promise.resolve(null),
		]);
		this.m().setProperty("/members", members);
		this.m().setProperty("/customer", customer);
		void this.showDossier(b.id);
		this.updateContactFacts();
		EventBus.getInstance().publish("bauakte", "side", { id: b.id });
	}

	/** Am Hinweis „Erstbegehung fehlt“: als nicht erforderlich vermerken. */
	async onWaiveInitialInspection(): Promise<void> {
		if (await askWaiveInitialInspection(this.id)) this.toast("Vermerkt: Keine Erstbegehung erforderlich");
	}

	/** „Erstbegehung: Offen“ im Kopf: Menü mit „Erstbegehung erfassen …“ und „Nicht erforderlich …“ (je nach Recht). */
	onInspectionMenu(event: Event): void {
		const writable = this.m().getProperty("/writable") !== false;
		const canCapture = session.has("inspections.write") && writable;
		const canWaive = session.has("bauakten.edit") && writable;
		const id = this.id;
		const menu = new Menu({
			title: "Erstbegehung",
			items: [
				new MenuItemControl({ key: "capture", text: "Erstbegehung erfassen …", icon: "sap-icon://inspection", enabled: canCapture }),
				new MenuItemControl({ key: "waive", text: "Nicht erforderlich …", icon: "sap-icon://decline", enabled: canWaive }),
				new MenuItemControl({ key: "tab", text: "Zum Reiter Erstbegehung", icon: "sap-icon://navigation-right-arrow", startsSection: true }),
			],
			itemSelected: (selected) => {
				const key = (selected.getParameter("item") as MenuItemControl | undefined)?.getKey();
				if (key === "capture") void this.startInspection(id);
				else if (key === "waive") void this.onWaiveInitialInspection();
				else if (key === "tab") {
					this.select("dokumentation");
					EventBus.getInstance().publish("bauakte", "docuTab", { id, tab: "erstbegehung" });
				}
			},
			closed: () => setTimeout(() => menu.destroy(), 0),
		});
		this.getView()?.addDependent(menu);
		menu.openBy(event.getSource() as Control, false);
	}

	/** „Hinweise“ im Kopf: alle Hinweise als ruhige Liste. */
	onHints(event: Event): void {
		const items = (this.m().getProperty("/hints") as { text: string; type: string; icon: string }[] | undefined) ?? [];
		const popover = new ResponsivePopover({
			title: "Hinweise", placement: "Bottom", contentWidth: "24rem",
			content: [new List({ showSeparators: "Inner", items: items.map((h) => new StandardListItem({ title: h.text, icon: h.icon, wrapping: true })) })],
			afterClose: () => popover.destroy(),
		});
		this.getView()?.addDependent(popover);
		popover.openBy(event.getSource() as Control);
	}

	private async loadHints(): Promise<void> {
		const hints = await get<BauakteHint[]>(`bauakten/${this.id}/hints`).catch(() => [] as BauakteHint[]);
		const rest = hints.filter((h) => !headCoveredHints.has(h.kind))
			.sort((a, b) => (hintOrder[a.severity] ?? 9) - (hintOrder[b.severity] ?? 9))
			.map((h) => ({ text: h.text.replace(/\.$/, ""), type: hintTypes[h.severity] ?? "Information", icon: hintIcons[h.severity] ?? hintIcons.info }));
		this.m().setProperty("/hints", rest);
		this.m().setProperty("/head/hintText", rest.length === 0 ? "" : rest.length === 1 ? rest[0].text : `${rest[0].text} und ${rest.length - 1} weitere`);
		this.m().setProperty("/head/hintTooltip", rest.map((h) => h.text).join("\n"));
		const missing = hints.some((h) => h.kind === "initial_inspection_missing");
		this.m().setProperty("/inspectionMissing", missing);
		if (!session.has("documents.read")) {
			this.m().setProperty("/approvalsText", "");
			return;
		}
		void get<{ items: unknown[] }>("documents", { bauakteId: this.id, approval: "pending" })
			.then((r) => this.m().setProperty("/approvalsText", r.items.length ? `${r.items.length} ausstehend` : ""))
			.catch(() => this.m().setProperty("/approvalsText", ""));
	}

	/** Kennzahlen im Kopf: Fläche, offene Aufgaben/Mängel, Dateien, Belegreife, nächster Einsatz. */
	private async loadKpis(): Promise<void> {
		const id = this.id;
		const today = isoDay(new Date());
		const kpi: Record<string, unknown> = { area: "–", openWork: "–", defects: 0, overdue: 0, filesText: "–", nextText: "nicht eingeplant" };
		const [rooms, work, files, inspections, planning] = await Promise.allSettled([
			akte.rooms(id), session.has("work.read") ? akte.work(id) : Promise.resolve([]), akte.files(id), akte.inspections(id),
			session.has("planning.read") ? akte.planning(id) : Promise.resolve(null),
		]);
		if (id !== this.id) return;
		// Fläche aus den Basisdaten (Gesamtfläche); nur wenn dort nichts steht, Summe der Räume.
		const baseArea = (this.m().getProperty("/bauakte") as BauakteDetail | undefined)?.project?.totalArea;
		if (baseArea != null && Number.isFinite(baseArea) && baseArea > 0) kpi.area = area(baseArea).replace(" m²", "");
		if (rooms.status === "fulfilled") {
			if (kpi.area === "–" && rooms.value.totalAreaSquareMeters > 0) kpi.area = area(rooms.value.totalAreaSquareMeters).replace(" m²", "");
			kpi.screeds = [...new Set(rooms.value.rooms.map((r) => r.screedTypeName).filter(Boolean))].join(", ");
		}
		if (work.status === "fulfilled" && session.has("work.read")) {
			const open = work.value.filter((w) => w.status !== "done");
			kpi.openWork = String(open.length);
			kpi.defects = open.filter((w) => w.kind === "defect").length;
			kpi.defectsText = `${kpi.defects} ${kpi.defects === 1 ? "Mangel" : "Mängel"}`;
			kpi.overdue = open.filter((w) => w.dueDate && w.dueDate < today).length;
			// Kopf: offene Aufgaben und Mängel als Angabe mit Status (keine Kennzahlkachel).
			kpi.openText = open.length === 0 ? "Nichts offen"
				: [`${open.length} offen`, kpi.defects ? (kpi.defects as number) === 1 ? "1 Mangel" : `${kpi.defects as number} Mängel` : "",
					kpi.overdue ? `${kpi.overdue as number} überfällig` : ""].filter(Boolean).join(", ");
			kpi.openState = (kpi.overdue as number) > 0 ? "Error" : (kpi.defects as number) > 0 ? "Warning" : "None";
		}
		if (files.status === "fulfilled") {
			const photos = files.value.filter((f) => f.kind === "photo").length;
			const docs = files.value.filter((f) => f.kind === "document").length;
			kpi.filesText = `${photos} Fotos, ${docs} Dokumente`;
			kpi.photos = photos;
			kpi.docs = docs;
		}
		if (inspections.status === "fulfilled") {
			const cm = inspections.value.filter((i) => i.kind === "cmMeasurement").sort((a, b) => b.performedAt.localeCompare(a.performedAt))[0];
			if (cm) {
				kpi.readyText = `${cm.isReadyForCovering ? "Belegreif" : "Noch nicht belegreif"} (${cmNumber(cm.measuredCmPercent)} CM-%)`;
				kpi.readyState = cm.isReadyForCovering ? "Success" : "Warning";
			}
		}
		if (planning.status === "fulfilled" && planning.value) {
			const next = planning.value.assignments.filter((a) => a.day >= today)
				.sort((a, b) => (a.day + (a.startTime ?? "")).localeCompare(b.day + (b.startTime ?? "")))[0];
			if (next) {
				kpi.nextText = `${parseDay(next.day).toLocaleDateString("de-DE", { weekday: "short", day: "2-digit", month: "2-digit" })} ${next.startTime?.slice(0, 5) ?? ""}, ${assignmentKinds[next.kind]?.text ?? next.activity}${next.crewName ? `, ${next.crewName}` : ""}`;
			}
		}
		this.m().setProperty("/kpi", kpi);
		const upcoming = planning.status === "fulfilled" && planning.value ? planning.value.assignments.filter((a) => a.day >= today).length : 0;
		this.showTabs({
			dokumente: session.has("documents.read") ? kpi.docs as number | undefined : 0, fotos: files.status === "fulfilled" ? files.value.filter((f) => f.kind !== "document").length : 0,
			aufgaben: work.status === "fulfilled" ? work.value.filter((w) => w.status !== "done").length : 0, einsaetze: upcoming,
			raeume: rooms.status === "fulfilled" ? rooms.value.rooms.length : 0,
		});
	}

	/** Reiterleiste: Gruppen und Zähler (util/akteTabs.ts); sichtbar heißt nach Modulen und Rechten sichtbar. */
	private showTabs(counts: Record<string, number | undefined> = {}): void {
		const visible = Object.keys(sections).filter((key) => (this.v().byId(key) as ObjectPageSection).getVisible());
		const element = this.page().getDomRef() as HTMLElement | null;
		if (!element) return;
		let changed = false;
		for (const [name, value] of Object.entries(tabVariables(visible, counts))) {
			changed ||= element.style.getPropertyValue(name) !== value;
			element.style.setProperty(name, value);
		}
		// Zähler verbreitern die Reiter: Leiste neu ausmessen, damit „+n“ stimmt
		if (changed) Element.getElementById(`${this.page().getId()}-anchBar`)?.invalidate();
	}

	// Aktionen im Kopf

	private async save(changes: BauakteChanges, success: string): Promise<boolean> {
		this.m().setProperty("/busy", true);
		try {
			await saveBauakte(this.cur(), changes);
			akte.invalidate(this.id);
			this.toast(success);
			return true;
		} catch (error) {
			this.showError(error);
			return false;
		} finally {
			this.m().setProperty("/busy", false);
		}
	}

	/** Statusauswahl: alle Phasen in Gruppen; Abschließen und Stornieren laufen über ihre Dialoge. */
	async onStatusDialog(): Promise<void> {
		const phase = await openPhaseDialog(phaseOf(this.cur()), () => this.nav("/system/firmendaten?bereich=statuswechsel"));
		if (phase) await this.changePhase(phase);
	}

	private async changePhase(phase: BauaktePhase): Promise<void> {
		if (phase === phaseOf(this.cur())) return;
		if (phase === "completed") return this.complete();
		if (phase === "cancelled") return this.onCancel();
		await this.save({ phase }, `Status: ${bauaktePhase[phase].text}`);
	}

	/** Abschlussdialog: „Abschließen“ bzw. – mit eingerichtetem Archivserver – „Abschließen & Archivieren“. */
	private async complete(): Promise<void> {
		const choice = await askComplete({ question: this.t("akte.completeConfirm"), complete: this.t("akte.complete") });
		if (!choice) return;
		const b = this.cur();
		if (!await this.save({ phase: "completed" }, this.t("akte.completed"))) return;
		if (choice === "completeAndArchive") await archiveAfterCompletion(b.id, b.title);
	}

	/** „Prüfung zurückstellen“: zurück auf „Abgerechnet“ (wird bei geändertem Zahlstatus erneut zur Prüfung gestellt). */
	async onDismissReview(): Promise<void> {
		const done = await this.run(() => post<BauakteDetail>(`bauakten/${this.id}/review/dismiss`), "Prüfung zurückgestellt");
		if (done) {
			akte.invalidate(this.id);
			this.apply(done);
		}
	}

	onReactivate(): void {
		void this.save({ phase: "ordered", cancellationReason: null }, this.t("akte.reactivated"));
	}

	async onCancel(): Promise<void> {
		await openForm({
			title: this.t("akte.cancelTitle"), submitText: this.t("akte.cancelSubmit"), danger: true,
			intro: this.t("akte.cancelIntro"),
			fields: [{ key: "reason", label: this.t("akte.cancelReason"), type: "textarea", required: true, maxLength: 500, placeholder: "z. B. Kunde hat abgesagt" }],
			submit: async (v) => {
				await saveBauakte(this.cur(), { phase: "cancelled", cancellationReason: String(v.reason) });
				akte.invalidate(this.id);
				this.toast(this.t("akte.cancelled"));
			},
		});
	}

	async onEdit(): Promise<void> {
		const b = this.cur();
		const people = (await session.people()).filter((p) => p.isActive);
		const customer = this.m().getProperty("/customer") as ContactResponse | null;
		await openForm({
			title: this.t("akte.editTitle"), large: true,
			initial: { ...b, phase: phaseOf(b) },
			fields: [
				{ key: "base", label: "Basisdaten", type: "section" },
				{ key: "title", label: "Bauvorhaben", required: true, maxLength: 200 },
				{ key: "phase", label: "Status", type: "select", required: true,
					options: visiblePhases(phaseOf(b)).filter((p) => p !== "cancelled" || phaseOf(b) === "cancelled").map((p) => ({ key: p, text: bauaktePhase[p].text })) },
				{ key: "customerId", label: "Kunde", type: "customer", displayText: customer?.name },
				{ key: "responsibleUserId", label: "Zuständig", type: "select", options: people.map((p: DirectoryUser) => ({ key: p.id, text: p.displayName })) },
				{ key: "plannedStart", label: "Ausführung ab", type: "date" },
				{ key: "plannedEnd", label: "Ausführung bis", type: "date",
					validate: (v, all) => (v && all.plannedStart && String(v) < String(all.plannedStart) ? "Das Ende liegt vor dem Beginn." : null) },
				{ key: "site", label: "Baustelle", type: "section" },
				{ key: "street", label: "Straße", maxLength: 200 },
				{ key: "postalCode", label: "PLZ", maxLength: 10 },
				{ key: "city", label: "Ort", maxLength: 100 },
				{ key: "siteNotes", label: SITE_NOTES_LABEL, type: "textarea", rows: 5, maxLength: SITE_NOTES_MAX, placeholder: SITE_NOTES_PLACEHOLDER },
				{ key: "description", label: REMARKS_LABEL, type: "textarea", rows: 8, maxLength: REMARKS_MAX },
			],
			submit: async (v) => {
				const text = (key: string) => (v[key] ? String(v[key]) : null);
				await saveBauakte(b, {
					title: String(v.title), phase: (phaseOf(b) === "cancelled" ? "cancelled" : v.phase) as BauaktePhase, customerId: text("customerId"),
					responsibleUserId: text("responsibleUserId"), plannedStart: text("plannedStart"), plannedEnd: text("plannedEnd"),
					street: text("street"), postalCode: text("postalCode"), city: text("city"), siteNotes: text("siteNotes"), description: text("description"),
				});
				akte.invalidate(this.id);
				this.toast(this.t("common.saved"));
			},
		});
	}

	async onAssign(): Promise<void> {
		const b = this.cur();
		const people = (await session.people()).filter((p) => p.isActive).map((p) => ({ key: p.id, text: p.displayName }));
		const members = (this.m().getProperty("/members") as BauakteMember[]).filter((x) => x.role === "member").map((x) => x.userId);
		await openForm({
			title: this.t("akte.assignTitle"), submitText: this.t("akte.assignSubmit"),
			initial: { responsibleUserId: b.responsibleUserId, memberUserIds: members },
			fields: [
				{ key: "responsibleUserId", label: "Zuständig (Bauleitung)", type: "select", options: people },
				{ key: "memberUserIds", label: "Zugewiesene Mitarbeiter", type: "multi", options: people,
					help: "Zugewiesene Mitarbeiter sehen die Bauakte auch ohne das Recht „alle Bauakten sehen“, z. B. in der App." },
			],
			submit: async (v) => {
				const responsible = (v.responsibleUserId as string | null) ?? null;
				if (responsible !== b.responsibleUserId) {
					await saveBauakte(b, { responsibleUserId: responsible });
				}
				await put(`bauakten/${b.id}/members`, { userIds: ((v.memberUserIds as string[]) ?? []).filter((u) => u !== responsible) });
				this.toast(this.t("akte.assigned.saved"));
				akte.invalidate(this.id);
				await this.loadSide();
			},
		});
	}

	/** Löschen mit Passwortbestätigung; falsches Passwort bleibt im Dialog sichtbar. */
	onDelete(): void {
		const password = new Input(this.createId("deletePassword"), { type: "Password", width: "100%" });
		const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
		const confirm = new Button({
			text: this.t("akte.deleteSubmit"), type: "Reject", enabled: false,
			press: async () => {
				dialog.setBusy(true);
				try {
					await post(`bauakten/${this.id}/delete`, { password: password.getValue() });
					dialog.close();
					this.toast(this.t("akte.deleted"));
					this.id = "";
					this.nav("/bauakten", true);
				} catch (e) {
					error.setText(problemMessage(e));
					error.setVisible(true);
					password.setValueState(ValueState.Error);
				} finally {
					dialog.setBusy(false);
				}
			},
		});
		password.attachLiveChange(() => confirm.setEnabled(!!password.getValue()));
		const dialog = new Dialog({
			title: this.t("akte.deleteTitle"), type: "Message", state: "Warning", contentWidth: "28rem",
			content: [new VBox({ items: [
				new Text({ text: this.t("akte.deleteText", [this.cur().title]) }),
				new Label({ text: this.t("akte.deletePassword"), labelFor: password }).addStyleClass("sapUiSmallMarginTop"), password, error,
			] })],
			beginButton: confirm,
			endButton: new Button({ text: this.t("common.cancel"), press: () => dialog.close() }),
			initialFocus: password,
			afterClose: () => dialog.destroy(),
		});
		dialog.open();
	}

	/** Serverseitiges PDF (Deckblatt, Räume, Tagebuch, Prüfungen, Mängel, Fotodokumentation). */
	/** Server-PDF herunterladen; Berichte legt der Server zusätzlich in der Bauakte ab (Protokolle / Berichte). */
	private download(path: string, stored: boolean): void {
		const a = document.createElement("a");
		a.href = `/api/v1/${path}`;
		a.download = "";
		a.click();
		this.toast(stored ? "PDF wird erstellt und unter „Protokolle / Berichte“ abgelegt …" : "PDF wird erstellt …");
		if (stored) setTimeout(() => akte.invalidate(this.id, "files"), 4000);
	}

	onPdf(): void {
		this.download(`bauakten/${this.id}/report.pdf`, true);
	}

	onReport(): void {
		this.download(`bauakten/${this.id}/report.pdf?parts=uebersicht,raeume,tagebuch,pruefungen,maengel&maxPhotos=0`, true);
	}

	/** E-Mail an Kunden und Beteiligte mit Protokollen und Dokumenten der Bauakte als Anhang. */
	onCustomerMail(): void {
		const id = this.id;
		void openCustomerMail({ scope: { kind: "bauakte", id }, onSent: () => setTimeout(() => akte.invalidate(id), 1500) });
	}

	onArchiveProof(): void {
		const b = this.cur();
		void openArchiveProof({ bauakteId: b.id, title: `${b.number ?? ""} ${b.title}`.trim() });
	}

	/** Digitales Abnahmeprotokoll (Assistent). */
	async onAcceptance(): Promise<void> {
		await runAcceptance(this.cur().id, this.m().getData() as Parameters<typeof runAcceptance>[1]);
	}

	onAcceptanceSheet(): void {
		this.download(`bauakten/${this.id}/acceptance-form.pdf`, false);
	}

	onSheet(): void {
		this.download(`bauakten/${this.id}/report.pdf?parts=uebersicht,raeume&maxPhotos=0`, true);
	}

	onRoute(): void {
		openRoute(this.m().getProperty("/routeUrl") as string);
	}

	onMail(): void {
		window.location.href = `mailto:${this.m().getProperty("/mail")}?subject=${encodeURIComponent(`${this.cur().number ?? ""} ${this.cur().title}`.trim())}`;
	}

	async onReload(): Promise<void> {
		const id = this.id;
		akte.clear(id);
		this.apply(await get<BauakteDetail>(`bauakten/${id}`));
		void this.loadSide();
		void this.loadHints();
		void this.loadKpis();
		void this.activate(this.section);
	}

	onToggleList(): void {
		const shown = this.m().getProperty("/listShown") as boolean;
		this.nav(`/bauakten/${this.id}${shown ? "" : "?liste=1"}${this.section !== "uebersicht" ? `${shown ? "?" : "&"}abschnitt=${this.section}` : ""}`, true);
	}

	onClose(): void {
		this.nav("/bauakten");
	}

	/** Baustelle auf der Karte im Dialog (die Karte gehört nicht in den Kopf). */
	onShowMap(): void {
		openMapDialog(this.m().getProperty("/placeText") as string, this.m().getProperty("/markers") as unknown[], this.m().getProperty("/routeUrl") as string);
	}

	/** Erstbegehungsprotokoll (neueste Erstbegehung) als PDF in neuem Tab. */
	async onInspectionPdf(): Promise<void> {
		const url = `/api/v1/bauakten/${this.id}/initial-inspection.pdf`;
		const head = await fetch(url, { method: "GET", credentials: "same-origin" }).catch(() => null);
		if (!head || head.status === 404) {
			this.toast("Für diese Bauakte ist noch keine Erstbegehung erfasst.");
			return;
		}
		window.open(URL.createObjectURL(await head.blob()), "_blank", "noopener");
	}

	/** Schreiben an den Kunden nach DIN 5008 aus Textbausteinen (B10); PDF landet unter Kundendokumente/Schreiben. */
	async onLetter(): Promise<void> {
		const blocks = await textBlocks("general").catch(() => [] as TextBlock[]);
		const customer = this.m().getProperty("/customer") as ContactResponse | null;
		const result = await openForm<{ fileId: string; emailed: boolean; emailTo: string | null }>({
			title: "Schreiben an den Kunden", width: "44rem",
			intro: "Platzhalter: {Kunde}, {Bauvorhaben}, {Nummer}, {Baustelle}, {Beginn}. Absätze mit einer Leerzeile trennen.",
			initial: { salutation: "Sehr geehrte Damen und Herren,", sendEmail: false, emailTo: customer?.email ?? "" },
			fields: [
				{ key: "block", label: "Textbaustein einfügen", type: "select", placeholder: "–", options: blocks.filter((b) => b.isActive).map((b) => ({ key: b.id, text: b.name })),
					onChange: (v, form) => {
						const b = blocks.find((x) => x.id === v);
						if (!b) return;
						const body = String(form.get("body") ?? "").trim();
						form.set("body", body ? `${body}\n\n${b.content.text}` : b.content.text);
						if (!String(form.get("subject") ?? "").trim()) form.set("subject", b.name);
					} },
				{ key: "subject", label: "Betreff", required: true, maxLength: 200, placeholder: "z. B. Terminbestätigung Estricharbeiten {Bauvorhaben}" },
				{ key: "salutation", label: "Anrede", maxLength: 200 },
				{ key: "body", label: "Text", type: "textarea", rows: 10, required: true, maxLength: 20000 },
				{ key: "sendEmail", label: "Zusätzlich per E-Mail senden (PDF im Anhang)", type: "switch" },
				{ key: "emailTo", label: "E-Mail an", type: "email", maxLength: 320 },
			],
			submit: (v) => post(`bauakten/${this.id}/letters`, {
				subject: v.subject, body: v.body, salutation: v.salutation || null, sendEmail: !!v.sendEmail, emailTo: v.emailTo || null,
			}),
		});
		if (!result) return;
		this.toast(result.emailed ? `Schreiben abgelegt und an ${result.emailTo} gesendet` : "Schreiben unter Kundendokumente/Schreiben abgelegt");
		window.open(`/api/v1/files/${result.fileId}/content`, "_blank", "noopener");
		akte.invalidate?.(this.id);
		EventBus.getInstance().publish("bauakte", "changed", { id: this.id });
	}

	/** Aktenarchiv: Zustand ausgelagerter Akten mit „Akte abrufen“ / „Entsperren“ im Kopf. */
	private async showDossier(id: string): Promise<void> {
		const box = this.byId("dossierBox") as VBox;
		const strip = await dossierStrip(id, () => void this.onReload());
		if (id !== this.id) { strip?.destroy(); return; }
		box.destroyItems();
		if (strip) box.addItem(strip);
	}
}

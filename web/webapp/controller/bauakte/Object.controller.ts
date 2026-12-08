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
import { archiveAfterCompletion, askComplete } from "../../util/completeDialog";
import { assignmentKinds, bauaktePhase, nextPhaseAction, nextPhases, phaseOf, phaseSteps, visiblePhases } from "../../util/labels";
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
import { akteContextOf } from "../../util/akteHeader";
import { catalog, textBlocks, type BauakteTemplate, type TextBlock } from "../../util/catalog";
import { priorities, projectView } from "../../util/project";
import { REMARKS_LABEL, REMARKS_MAX, SITE_NOTES_LABEL, SITE_NOTES_MAX, SITE_NOTES_PLACEHOLDER } from "../../util/freeText";
import { bauakteSchema, fieldsOf, keyFacts, keyFieldKeys, photoKey, viewGroups, type FormSchema } from "../../util/formSchema";
import { freeTextBlocks, type FreeTextBlock } from "../../util/freeText";
import { openMapDialog } from "../../util/mapDialog";
import { dossierStrip } from "../../util/dossier";
import { bauakteLexwareButton, lexwareVisible, type BauakteLexware } from "../../util/lexware";
import { largeDialogSize } from "../../util/dialogSize";

/** Abschnitte der Objektseite: Schlüssel (Adresse ?abschnitt=…) → eingebettete View. */
const sections: Record<string, string> = {
	uebersicht: "secOverview", dokumente: "secDocuments", fotos: "secPhotos", dokumentation: "secDocumentation", raeume: "secRooms",
	aufgaben: "secWork", material: "secMaterial", einsaetze: "secAssignments", kontakte: "secContacts", notizen: "secNotes",
	subunternehmer: "secSubcontractors",
};

/** Frühere Abschnittsadresse von Lexware Office: öffnet heute das Fenster „Lexware Office“ über der Übersicht. */
const LEXWARE_KEY = "rechnungen";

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
		this.local({ busy: false, listShown: false, bauakte: null, customer: null, members: [], hints: [], markers: [], kpi: {}, head: {}, lexware: bauakteLexwareButton(null) }, "akte");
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
		// Seitenwechsel aus dem Fenster „Lexware Office“ heraus (Belegeditor, Kunde): Fenster schließen, Adresse nicht zurücksetzen.
		bus.subscribe("bauakte", "lexwareClose", () => this.closeLexware(true));
		// Zurück im Browser, während das Fenster offen ist: Fenster schließen, wenn die Adresse es nicht mehr nennt.
		window.addEventListener("popstate", () => {
			const here = window.location.pathname.startsWith(`/bauakten/${this.id}`);
			if (!here || new URLSearchParams(window.location.search).get("abschnitt") !== LEXWARE_KEY) this.closeLexware(true);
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
		const wanted = match.query.get("abschnitt") ?? (match.route.name === "bauakteItem" ? match.params.section : null);
		this.m().setProperty("/listShown", match.query.get("liste") === "1");
		const section = wanted && sections[wanted] ? wanted : wanted === "datei" ? this.section : "uebersicht";
		// Lexware Office (frühere Adresse ?abschnitt=rechnungen): eigenes Fenster über der Übersicht, nur mit Modul und Leserecht.
		const wantsLexware = wanted === LEXWARE_KEY && lexwareVisible(session.data.modules ?? {}, session.data.permissions ?? {});
		if (!wantsLexware || id !== this.id) this.closeLexware(true);
		if (id !== this.id) {
			this.id = id;
			this.section = section;
			akte.clear(id);
			this.m().setData({ busy: true, listShown: match.query.get("liste") === "1", bauakte: null, customer: null, members: [], hints: [], markers: [], kpi: {}, head: {},
				lexware: bauakteLexwareButton(null) });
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
			void this.loadLexware(id);
			void this.loadHints();
			void this.loadKpis();
		}
		this.select(section);
		if (wantsLexware) void this.openLexware();
		else if (wanted === LEXWARE_KEY) this.setQuery({ abschnitt: null });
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

	private lexwareDialog(): Dialog {
		return this.v().byId("lexwareDialog") as Dialog;
	}

	/** Schaltfläche „Lexware“: Fenster mit Kontakt, Rechnungsplan, Belegen und Eingangsbelegen; die Adresse nennt es (Deep-Link). */
	onLexware(): void {
		this.setQuery({ abschnitt: LEXWARE_KEY });
		void this.openLexware();
	}

	private async openLexware(): Promise<void> {
		const dialog = this.lexwareDialog();
		if (!dialog.isOpen()) {
			this.lexwareLeaving = false;
			dialog.setContentWidth(largeDialogSize(Math.min(window.innerWidth, 1400)).contentWidth);
			dialog.open();
		}
		const view = this.v().byId("secInvoices") as View;
		await view.loaded();
		try {
			await (view.getController() as unknown as SectionController).show(this.id);
		} catch (error) {
			this.showError(error);
		}
	}

	/** Seitenwechsel schließt das Fenster ohne die Adresse anzufassen; „Schließen“ setzt sie auf den gewählten Abschnitt zurück. */
	private lexwareLeaving = false;

	private closeLexware(leaving: boolean): void {
		const dialog = this.lexwareDialog();
		if (!dialog?.isOpen()) return;
		this.lexwareLeaving = leaving;
		dialog.close();
	}

	onLexwareClose(): void {
		this.closeLexware(false);
	}

	onLexwareClosed(): void {
		if (!this.lexwareLeaving && new URLSearchParams(window.location.search).get("abschnitt") === LEXWARE_KEY) this.setQuery({ abschnitt: this.section });
		this.lexwareLeaving = false;
		// Zuordnungen können sich im Fenster geändert haben: Zähler an der Schaltfläche neu laden.
		if (this.id) void this.loadLexware(this.id);
	}

	/** Zähler und Zustand der Schaltfläche „Lexware“ (ohne Aufruf bei Lexware Office, gespeicherter Stand). */
	private async loadLexware(id: string): Promise<void> {
		if (!lexwareVisible(session.data.modules ?? {}, session.data.permissions ?? {})) return;
		const data = await get<BauakteLexware>(`bauakten/${id}/lexware`).catch(() => null);
		if (id === this.id) this.m().setProperty("/lexware", bauakteLexwareButton(data));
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
		// Phase (ältere Server: aus dem Status), Statusfluss und nächste mögliche Phasen.
		const phase = phaseOf(b);
		m.setProperty("/phase", phase);
		m.setProperty("/flow", phaseSteps(phase));
		m.setProperty("/nextPhases", nextPhases(phase).map((key) => ({
			key, text: nextPhaseAction(key), icon: bauaktePhase[key].icon, type: "Default",
			description: `Status auf „${bauaktePhase[key].text}“ setzen. ${bauaktePhase[key].description}`,
		})));
		this.applyAccess();
		const place = address(b);
		m.setProperty("/routeUrl", b.latitude !== null && b.longitude !== null
			? `https://www.openstreetmap.org/directions?to=${b.latitude}%2C${b.longitude}`
			: place !== "–" ? `https://www.openstreetmap.org/search?query=${encodeURIComponent(place)}` : "");
		m.setProperty("/placeText", place);
		m.setProperty("/projectView", projectView(b.project));
		// Priorität nur, wenn hoch oder dringend; Merkmale wie Estrichart oder Dicke stehen in den Basisdaten.
		const priority = b.project?.priority;
		m.setProperty("/head/priority", priority === "high" || priority === "urgent" ? priorities[priority].text : "");
		this.applyFreeTexts(b, null);
		void bauakteSchema().then((schema) => {
			if (!schema || this.cur()?.id !== b.id) return;
			// Wichtigste Angaben oben (Verwaltung › Stammdaten), alle übrigen unter „Alle Basisdaten“.
			m.setProperty("/keyFacts", keyFacts(schema, b));
			m.setProperty("/projectGroups", viewGroups(schema, b, { skipTextareas: true, skipKeys: keyFieldKeys(schema) }));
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

	/** Microsoft Teams: Knopf „In Teams öffnen“ bzw. „Teams-Chat anlegen“. */
	onTeamsOpen(): void {
		const teams = this.m().getProperty("/teams") as BauakteTeams | null;
		if (teams?.link) openTeamsLink(teams.link);
		else if (teams?.canManage) void this.onTeamsMenuKey("create");
	}

	onTeamsMenu(event: Event): void {
		const item = event.getParameter("item" as never) as unknown as MenuItem;
		void this.onTeamsMenuKey(item.getKey());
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
		m.setProperty("/createdText", b ? `${session.name(b.createdByUserId)}, ${new Intl.DateTimeFormat("de-DE", { dateStyle: "medium" }).format(new Date(b.createdAt))}` : "");
		m.setProperty("/assignedText", members.length === 0 ? responsible : members.length === 1 ? members[0].displayName : `${responsible} +${members.length - 1}`);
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

	/** Letzte Aktivitäten im eigenen Fenster (Wer/Wann/Was, alt → neu). */
	/** Material anfordern: zur Materialbedarf der Bauakte (Abschnitt Material), Eingabezeile bereit. */
	onOrderMaterial(): void {
		this.select("material");
		this.setQuery({ abschnitt: "material" });
		// Der Abschnitt lädt beim ersten Öffnen nach; dann die Eingabezeile bereitstellen.
		setTimeout(() => EventBus.getInstance().publish("estrichone", "shoppingListFocus"), 900);
	}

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

	/** „Nächster Schritt“ im Statusfluss. */
	onNextPhase(event: Event): void {
		const key = (event.getSource() as Control).getBindingContext("akte")?.getProperty("key") as BauaktePhase;
		if (key) void this.changePhase(key);
	}

	private async changePhase(phase: BauaktePhase): Promise<void> {
		if (phase === phaseOf(this.cur())) return;
		if (phase === "completed") return this.onComplete();
		if (phase === "cancelled") return this.onCancel();
		await this.save({ phase }, `Status: ${bauaktePhase[phase].text}`);
	}

	onTakeOver(): void {
		void this.save({ phase: "ordered" }, this.t("akte.takenOver"));
	}

	/** Abschlussdialog: „Abschließen“ bzw. – mit eingerichtetem Archivserver – „Abschließen & Archivieren“. */
	async onComplete(): Promise<void> {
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
		window.open(this.m().getProperty("/routeUrl"), "_blank", "noopener");
	}

	onCall(): void {
		window.location.href = `tel:${this.m().getProperty("/phone")}`;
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

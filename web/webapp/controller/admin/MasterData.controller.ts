import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type List from "sap/m/List";
import type Table from "sap/m/Table";
import type ColumnListItem from "sap/m/ColumnListItem";
import type ListBinding from "sap/ui/model/ListBinding";
import Filter from "sap/ui/model/Filter";
import FilterOperator from "sap/ui/model/FilterOperator";
import GroupHeaderListItem from "sap/m/GroupHeaderListItem";
import StandardListItem from "sap/m/StandardListItem";
import CustomData from "sap/ui/core/CustomData";
import type { RouteMatch } from "../../util/router";
import { del, get, put } from "../../util/api";
import { openForm } from "../../util/forms";
import { uuidv7 } from "../../util/ids";
import { session } from "../../util/session";
import { documentCategories, options } from "../../util/labels";
import { valueLists, type ValueListItem } from "../../util/valueLists";
import { bauakteSchema, formSchema, fieldsOf, KEY_FIELDS_MAX, type FormSchema, type SchemaField, type SchemaFieldType } from "../../util/formSchema";
import { keyFieldRows, moveKeyField, type KeyFieldOption, type KeyFieldSettings } from "../../util/keyFields";
import { DAILY_REPORT_DEFAULT, DIARY_SECTIONS, WEB_SECTIONS, dailyReportOf, type DailyReportConfig, type DailyReportField } from "../../util/diary";
import { invalidateCatalog, roomsToText, textToRooms, type CatalogEntry, type CatalogKind, type TemplateRoom } from "../../util/catalog";
import {
	dropIndex, hitText, keyOf, listTitle, masterDataEntries, masterDataGroups, moveTo, renumber, searchMasterData, uniqueKey,
	type MasterDataEntry, type MasterDataHit,
} from "../../util/masterData";

const addTexts: Record<string, string> = {
	valueList: "Eintrag hinzufügen", form: "Feld hinzufügen", textBlock: "Textbaustein anlegen", folderTemplate: "Ordnervorlage anlegen",
	bauakteTemplate: "Vorlage anlegen", planAreas: "Bereich anlegen",
};
const formHints: Record<string, string> = {
	bauakte: "Der Anlage-Assistent, die Übersicht der Bauakte und die Apps zeigen diese Felder. Eingebaute Felder lassen sich umbenennen und verschieben, eigene Felder kommen hinzu.",
	erstbegehung: "Prüfpunkte und Angaben der Erstbegehung in Web und Apps. Angaben mit Ziel ergänzen beim Speichern die Basisdaten der Bauakte.",
	bautagebuch: "Eigene Felder der Tagesdoku. Der Tagesbericht fragt drei Texte ab (was wurde gemacht, was ist noch zu tun, sonstige Anmerkungen) und darunter höchstens drei Kurzfragen; welche, legen Sie unter „Kurzfragen im Tagesbericht“ fest. Mit „Nur bei Ja“ wird ein Feld zur Nachfrage, z. B. „Welche Behinderung?“. Früher erfasste Werte bleiben erhalten und erscheinen im Bautagebuch-Bericht.",
};
/** Standardabschnitte des Bautagebuchs (fest: Typ „Abschnitt“). */
const diaryBuiltins: Record<string, { label: string; type: SchemaFieldType }> = Object.fromEntries(
	DIARY_SECTIONS.map((s) => [s.key, { label: s.label, type: "section" as SchemaFieldType }]));
const catalogEmpty: Record<string, string> = {
	textBlock: "Noch keine Textbausteine.",
	folderTemplate: "Noch keine Ordnervorlagen. Angelegte Unterordner werden in jeder Bauakte angeboten.",
	bauakteTemplate: "Noch keine Vorlagen. Vorlagen sind bei der Anlage einer Bauakte wählbar.",
};
/** Eingebaute Prüfpunkte der Erstbegehung. */
const inspectionBuiltins: Record<string, { label: string; type: SchemaFieldType }> = {
	substrate: { label: "Untergrund tragfähig, eben und sauber", type: "check" }, edgeInsulation: { label: "Randdämmstreifen vorhanden", type: "check" },
	heatingPressureTest: { label: "Heizung: Druckprüfung erfolgt", type: "check" }, access: { label: "Zufahrt und Pumpenstandort geklärt", type: "check" },
	utilities: { label: "Wasser und Strom vor Ort", type: "check" },
};
const typeTexts: Record<SchemaFieldType, string> = {
	check: "Prüfpunkt", text: "Text", textarea: "Langer Text", number: "Zahl", integer: "Ganze Zahl", select: "Auswahl", boolean: "Ja/Nein", date: "Datum",
	time: "Uhrzeit", photo: "Foto", section: "Abschnitt",
};
/** Eingebaute Felder der Bauakte (Server legt Typ und Ablage fest). */
const builtinFields: Record<string, { label: string; type: SchemaFieldType; list?: string; unit?: string }> = {
	projectType: { label: "Projektart", type: "select", list: "projectType" }, objectType: { label: "Objektart", type: "select", list: "objectType" }, floors: { label: "Geschosse", type: "text" },
	totalArea: { label: "Gesamtfläche", type: "number", unit: "m²" }, priority: { label: "Priorität", type: "select", list: "priority" },
	plannedStart: { label: "Ausführung von", type: "date" }, plannedEnd: { label: "Ausführung bis", type: "date" },
	screedType: { label: "Estrichart", type: "select", list: "screedType" }, baseLeveling: { label: "Ausgleich Bodenplatte", type: "select", list: "baseLeveling" },
	construction: { label: "Konstruktion", type: "select", list: "construction" },
	nominalThicknessMm: { label: "Nenndicke", type: "integer", unit: "mm" }, strengthClass: { label: "Festigkeitsklasse", type: "select", list: "strengthClass" },
	underfloorHeating: { label: "Fußbodenheizung", type: "boolean" }, heatingType: { label: "Art der Fußbodenheizung", type: "select", list: "heatingType" },
	insulation: { label: "Dämmung", type: "text", list: "insulation" }, insulationThicknessMm: { label: "Dämmdicke", type: "integer", unit: "mm" },
	waterOnSite: { label: "Wasser vor Ort", type: "boolean" },
	powerOnSite: { label: "Strom vor Ort", type: "boolean" },
};

/** Zeile einer Werteliste in der Tabelle (Änderungen bleiben bis „Speichern“ hier). */
interface ValueRow extends ValueListItem { position: number; isNew: boolean; changed: boolean }
interface FormRow { group: boolean; gi: number; fi: number; label: string; typeText: string; infoText: string; required: boolean; badge: boolean; builtin: boolean }
interface CatalogRow extends CatalogEntry { position: number; preview: string }

/**
 * Verwaltung › Stammdaten im Muster List Report mit Detailseite (FlexibleColumnLayout): links alle Stammdaten in Gruppen mit
 * Suche über Namen und Inhalte, rechts das gewählte Stammdatum. Wertelisten, Formulare und Wichtigste Angaben werden direkt in
 * der Tabelle bearbeitet und mit „Speichern“ übernommen (Hinweis „Ungespeicherte Änderungen“); sortiert wird per Drag and Drop
 * oder mit Pfeilen. Einträge werden deaktiviert statt gelöscht. Textbausteine und Vorlagen werden im Dialog bearbeitet.
 * @namespace estrichone.controller.admin
 */
export default class MasterData extends BaseController {
	private entries: MasterDataEntry[] = [];
	private items: ValueListItem[] = [];
	private catalogAll: CatalogEntry[] = [];
	private contents: Record<string, string[]> = {};
	private selected: string | null = null;

	onInit(): void {
		this.local({
			layout: "OneColumn", query: "", filter: "", entry: null, addText: "", canManage: false, dirty: false, status: null, rows: [], rowsInfo: "",
			formRows: [], formHint: "", catalogRows: [], catalogEmpty: "",
			keyFields: [], keyFieldChoices: [], keyFieldsMax: KEY_FIELDS_MAX, keyFieldsDefault: true,
			daily: { fields: [], phrases: [], web: [], isDefault: true },
		});
		window.addEventListener("beforeunload", (event) => {
			if (this.model().getProperty("/dirty")) event.preventDefault();
		});
	}

	async onRouteMatched(match?: RouteMatch): Promise<void> {
		this.model().setProperty("/canManage", this.has("settings.manage"));
		const wanted = match?.query.get("bereich") ?? null;
		// Zurück auf die Seite mit offenen Änderungen: nichts neu laden, nichts verwerfen.
		if (this.model().getProperty("/dirty") && wanted === this.selected) return;
		await this.load();
		await this.open(wanted, false);
	}

	// ---- Übersicht -------------------------------------------------------------------------------------------------

	private async load(): Promise<void> {
		const [all, items] = await Promise.all([
			this.run(() => get<CatalogEntry[]>("catalog")).then((x) => x ?? []),
			valueLists(true),
		]);
		invalidateCatalog();
		this.catalogAll = all;
		this.items = items;
		this.entries = masterDataEntries({ lists: items.map((i) => i.list), inspections: session.moduleOn("inspections"), diary: session.moduleOn("diary"),
			planning: session.moduleOn("planning"), has: (p) => this.has(p),
			reachable: (p) => session.pathEnabled(p) });
		const schemas = await Promise.all([formSchema("bauakte", true), session.moduleOn("inspections") ? formSchema("erstbegehung", true) : Promise.resolve(null),
			session.moduleOn("diary") ? formSchema("bautagebuch", true) : Promise.resolve(null)]);
		this.contents = {};
		for (const e of this.entries) {
			if (e.kind === "valueList") this.contents[e.key] = items.filter((i) => i.list === e.list).map((i) => [i.label, i.shortLabel].filter(Boolean).join(" "));
			if (e.kind === "catalog") this.contents[e.key] = all.filter((c) => c.kind === e.catalog).map((c) => `${c.name} ${String(c.content.text ?? c.content.description ?? "")}`);
			if (e.form === "bauakte" && schemas[0]) this.contents[e.key] = fieldsOf(schemas[0]).map((f) => f.label);
			if (e.form === "erstbegehung" && schemas[1]) this.contents[e.key] = fieldsOf(schemas[1]).map((f) => f.label);
			if (e.form === "bautagebuch" && schemas[2]) this.contents[e.key] = fieldsOf(schemas[2]).map((f) => f.label);
		}
		this.renderList();
	}

	/** Liste links: Gruppen mit Einträgen, gefiltert nach der Suche (mit passenden Inhalten als Beschreibung). */
	private renderList(): void {
		const list = this.byId("mdList") as List;
		const query = String(this.model().getProperty("/query") ?? "");
		const hits = searchMasterData(this.entries, query, this.contents);
		list.destroyItems();
		for (const group of masterDataGroups) {
			const inGroup = hits.filter((h) => h.group === group.key);
			if (!inGroup.length) continue;
			list.addItem(new GroupHeaderListItem({ title: group.title }));
			for (const hit of inGroup) list.addItem(this.listItem(hit));
		}
	}

	private listItem(hit: MasterDataHit): StandardListItem {
		const count = hit.kind === "valueList" ? this.items.filter((i) => i.list === hit.list).length
			: hit.kind === "catalog" ? this.catalogAll.filter((c) => c.kind === hit.catalog).length : null;
		const item = new StandardListItem({
			title: hit.title, description: hitText(hit) || hit.description,
			info: count === null ? (hit.kind === "link" ? "öffnet Seite" : "") : String(count),
			type: hit.kind === "link" ? "Navigation" : "Active", selected: hit.key === this.selected,
		});
		item.addCustomData(new CustomData({ key: "entry", value: hit.key, writeToDom: true }));
		return item;
	}

	onSearch(): void { this.renderList(); }

	/** Enter in der Suche: genau ein Treffer → öffnen. */
	onSearchSubmit(): void {
		const hits = searchMasterData(this.entries, String(this.model().getProperty("/query") ?? ""), this.contents);
		if (hits.length === 1) void this.choose(hits[0].key);
	}

	onSelect(e: Event): void {
		const item = e.getParameter("listItem" as never) as unknown as Control;
		const key = item?.data("entry") as string | undefined;
		if (key) void this.choose(key);
	}

	/** Eintrag wählen (mit Rückfrage bei ungespeicherten Änderungen). */
	private async choose(key: string): Promise<void> {
		if (key === this.selected) return;
		if (!(await this.leaveOk())) {
			this.renderList();
			return;
		}
		const entry = this.entries.find((e) => e.key === key);
		if (entry?.kind === "link") {
			this.nav(entry.path!);
			return;
		}
		// Treffer der Suche gleich in der Tabelle hervorheben.
		const query = String(this.model().getProperty("/query") ?? "").trim();
		await this.open(key, true, entry && (this.contents[key] ?? []).some((c) => c.toLocaleLowerCase("de-DE").includes(query.toLocaleLowerCase("de-DE"))) ? query : "");
	}

	private async leaveOk(): Promise<boolean> {
		if (!this.model().getProperty("/dirty")) return true;
		if (!(await this.confirm("Es gibt ungespeicherte Änderungen. Verwerfen und wechseln?", { title: "Ungespeicherte Änderungen", action: "Verwerfen", danger: true }))) {
			return false;
		}
		this.model().setProperty("/dirty", false);
		return true;
	}

	/** Detailseite öffnen (null: nur die Übersicht). */
	private async open(key: string | null, remember: boolean, filter = ""): Promise<void> {
		const m = this.model();
		const entry = key ? this.entries.find((e) => e.key === key && e.kind !== "link") ?? null : null;
		this.selected = entry?.key ?? null;
		m.setProperty("/entry", entry);
		m.setProperty("/dirty", false);
		m.setProperty("/filter", filter);
		m.setProperty("/addText", entry ? addTexts[entry.kind === "catalog" ? entry.catalog! : entry.kind] ?? "" : "");
		const layout = m.getProperty("/layout") as string;
		m.setProperty("/layout", !entry ? "OneColumn" : layout === "MidColumnFullScreen" ? layout : "TwoColumnsMidExpanded");
		if (remember) this.setQuery({ bereich: entry?.key ?? null });
		this.renderList();
		if (!entry) return;
		if (entry.kind === "valueList") this.showValues();
		else if (entry.kind === "form") await this.loadForm();
		else if (entry.kind === "keyFields") await this.loadKeyFields();
		else if (entry.kind === "dailyReport") await this.loadDailyReport();
		else if (entry.kind === "catalog") this.showCatalog();
		else if (entry.kind === "planAreas") await this.loadAreas();
		this.applyFilter();
	}

	onClose(): void {
		void this.leaveOk().then((ok) => { if (ok) void this.open(null, true); });
	}

	onFullScreen(): void {
		const m = this.model();
		m.setProperty("/layout", m.getProperty("/layout") === "MidColumnFullScreen" ? "TwoColumnsMidExpanded" : "MidColumnFullScreen");
	}

	onFilter(): void { this.applyFilter(); }

	/** Suche in der Tabelle des gewählten Stammdatums. */
	private applyFilter(): void {
		const kind = (this.model().getProperty("/entry") as MasterDataEntry | null)?.kind;
		const query = String(this.model().getProperty("/filter") ?? "").trim();
		const [tableId, paths] = kind === "valueList" ? ["valueTable", ["label", "shortLabel", "key"]] : kind === "form" ? ["formTable", ["label"]]
			: kind === "catalog" ? ["catalogTable", ["name", "preview"]] : [null, []];
		if (!tableId) return;
		const binding = (this.byId(tableId) as Table).getBinding("items") as ListBinding | undefined;
		binding?.filter(query ? [new Filter({ filters: paths.map((path) => new Filter({ path, operator: FilterOperator.Contains, value1: query, caseSensitive: false })), and: false })] : []);
	}

	onAdd(): void {
		const entry = this.model().getProperty("/entry") as MasterDataEntry | null;
		if (!entry) return;
		if (entry.kind === "planAreas") void this.editArea(null);
		else if (entry.kind === "valueList") this.addValue();
		else if (entry.kind === "form") void this.onAddField();
		else if (entry.kind === "catalog") void this.edit(entry.catalog!, null);
	}

	async onSave(): Promise<void> {
		const kind = (this.model().getProperty("/entry") as MasterDataEntry | null)?.kind;
		if (kind === "valueList") await this.saveValues();
		else if (kind === "form") await this.saveForm();
		else if (kind === "keyFields") await this.saveKeyFields(this.keyFieldKeys);
		else if (kind === "dailyReport") await this.saveDailyReport(false);
	}

	async onDiscard(): Promise<void> {
		this.model().setProperty("/dirty", false);
		const kind = (this.model().getProperty("/entry") as MasterDataEntry | null)?.kind;
		if (kind === "valueList") this.showValues();
		else if (kind === "form") await this.loadForm();
		else if (kind === "keyFields") await this.loadKeyFields();
		else if (kind === "dailyReport") await this.loadDailyReport();
		this.toast("Änderungen verworfen");
	}

	private dirty(): void {
		this.model().setProperty("/dirty", true);
	}

	/** Index der Zeile in der ungefilterten Liste aus einem Drop-Ereignis. */
	private dropInfo(e: Event, path: string): { from: number; to: number } | null {
		const dragged = (e.getParameter("draggedControl" as never) as unknown as Control)?.getBindingContext("view")?.getObject();
		const target = (e.getParameter("droppedControl" as never) as unknown as Control)?.getBindingContext("view")?.getObject();
		const rows = this.model().getProperty(path) as unknown[];
		const from = rows.indexOf(dragged);
		const over = rows.indexOf(target);
		if (from < 0 || over < 0) return null;
		return { from, to: dropIndex(from, over, String(e.getParameter("dropPosition" as never))) };
	}

	// ---- Wertelisten ---------------------------------------------------------------------------------------------

	private list(): string {
		return (this.model().getProperty("/entry") as MasterDataEntry).list!;
	}

	private showValues(): void {
		const list = this.list();
		const rows: ValueRow[] = this.items.filter((i) => i.list === list).sort((a, b) => a.sortOrder - b.sortOrder || a.label.localeCompare(b.label))
			.map((i, n) => ({ ...i, shortLabel: i.shortLabel ?? "", position: n + 1, isNew: false, changed: false }));
		this.model().setProperty("/rows", rows);
		this.valuesInfo();
	}

	private valuesInfo(): void {
		const rows = this.model().getProperty("/rows") as ValueRow[];
		const inactive = rows.filter((r) => !r.isActive).length;
		this.model().setProperty("/rowsInfo", `${rows.length} Einträge${inactive ? `, davon ${inactive} inaktiv` : ""}`);
	}

	private setValueRows(rows: ValueRow[]): void {
		rows.forEach((r, n) => {
			if (r.position !== n + 1) r.position = n + 1;
		});
		this.model().setProperty("/rows", rows);
		this.valuesInfo();
		this.dirty();
	}

	onValueEdit(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as ValueRow;
		// Ohne Neuzeichnen der Zeile (Fokus bleibt im Feld).
		row.changed = true;
		this.valuesInfo();
		this.dirty();
	}

	private addValue(): void {
		const rows = [...(this.model().getProperty("/rows") as ValueRow[])];
		rows.push({ id: uuidv7(), list: this.list(), key: "", label: "", shortLabel: "", sortOrder: 0, isActive: true, version: 0, position: rows.length + 1,
			isNew: true, changed: true });
		this.model().setProperty("/filter", "");
		this.applyFilter();
		this.setValueRows(rows);
		// Neue Zeile: Bezeichnung gleich eingeben.
		setTimeout(() => {
			const items = (this.byId("valueTable") as Table).getItems() as ColumnListItem[];
			const input = items[items.length - 1]?.getCells()[1] as Control | undefined;
			input?.focus();
		}, 50);
	}

	onMoveValue(e: Event): void {
		const src = e.getSource() as Control;
		const rows = this.model().getProperty("/rows") as ValueRow[];
		const from = rows.indexOf(src.getBindingContext("view")?.getObject() as ValueRow);
		this.setValueRows(moveTo(rows, from, from + Number(src.data("dir"))));
	}

	onDropValue(e: Event): void {
		const info = this.dropInfo(e, "/rows");
		if (info && info.from !== info.to) this.setValueRows(moveTo(this.model().getProperty("/rows") as ValueRow[], info.from, info.to));
	}

	/** Eintrag löschen (nach Rückfrage). Noch verwendete Einträge lehnt der Server ab, dann bleibt nur „inaktiv“. */
	async onDeleteValue(e: Event): Promise<void> {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as ValueRow;
		const name = row.label.trim() || "Neuer Eintrag";
		if (!row.isNew && !(await this.confirm(`„${name}“ endgültig löschen? Der Eintrag verschwindet aus der Auswahl in Web und Apps. `
			+ "Wird er noch in Bauakten oder Dokumenten verwendet, ist Löschen nicht möglich; schalten Sie ihn dann auf inaktiv.",
		{ title: "Eintrag löschen", action: "Löschen", danger: true }))) return;
		if (!row.isNew) {
			this.v().setBusy(true);
			try {
				await del(`value-lists/${row.id}`);
			} catch (error) {
				this.showError(error, "Löschen nicht möglich");
				return;
			} finally {
				this.v().setBusy(false);
			}
			this.items = this.items.filter((i) => i.id !== row.id);
			this.contents[this.selected!] = this.items.filter((i) => i.list === this.list()).map((i) => [i.label, i.shortLabel].filter(Boolean).join(" "));
			this.toast(`„${name}“ gelöscht`);
		}
		const rows = (this.model().getProperty("/rows") as ValueRow[]).filter((r) => r !== row);
		rows.forEach((r, n) => (r.position = n + 1));
		this.model().setProperty("/rows", rows);
		this.valuesInfo();
		this.renderList();
	}

	private async saveValues(): Promise<void> {
		const rows = this.model().getProperty("/rows") as ValueRow[];
		if (rows.some((r) => !r.label.trim())) {
			this.toast("Bitte für jeden Eintrag eine Bezeichnung angeben.");
			return;
		}
		const used = rows.filter((r) => !r.isNew).map((r) => r.key);
		for (const r of rows.filter((x) => x.isNew)) {
			r.key = uniqueKey(keyOf(r.label), used);
			used.push(r.key);
		}
		const reordered = new Set(renumber(rows));
		const changed = rows.filter((r) => r.isNew || r.changed || reordered.has(r));
		const saved = await this.run(() => Promise.all(changed.map((r) => put(`value-lists/${r.id}`, {
			list: r.list, key: r.key, label: r.label.trim(), shortLabel: String(r.shortLabel ?? "").trim() || null, sortOrder: r.sortOrder, isActive: r.isActive,
		}))));
		if (!saved) return;
		this.model().setProperty("/dirty", false);
		this.toast(`${listTitle(this.list())} gespeichert`);
		this.items = await valueLists(true);
		this.contents[this.selected!] = this.items.filter((i) => i.list === this.list()).map((i) => [i.label, i.shortLabel].filter(Boolean).join(" "));
		this.showValues();
		this.applyFilter();
		this.renderList();
	}

	async onNewList(): Promise<void> {
		if (!(await this.leaveOk())) return;
		const saved = await openForm<ValueListItem>({
			title: "Neue Werteliste", width: "30rem",
			fields: [
				{ key: "list", label: "Name der Liste (Schlüssel)", required: true, maxLength: 40, placeholder: "z. B. bodenbelag",
					validate: (v) => (/^[A-Za-z][A-Za-z0-9_]*$/.test(String(v ?? "")) ? null : "Nur Buchstaben, Ziffern und Unterstrich.") },
				{ key: "label", label: "Erster Eintrag", required: true, maxLength: 200 },
			],
			submit: (v) => put<ValueListItem>(`value-lists/${uuidv7()}`, { list: v.list, key: keyOf(String(v.label)), label: v.label, sortOrder: 10 }),
		});
		if (saved) {
			await this.load();
			await this.open(`liste-${saved.list}`, true);
		}
	}

	// ---- Formulare (Basisdaten, Erstbegehung) --------------------------------------------------------------------------

	private schema: FormSchema | null = null;
	private targets: { key: string; text: string }[] = [];

	private formKey(): string {
		return (this.model().getProperty("/entry") as MasterDataEntry | null)?.form ?? "bauakte";
	}

	private inspection(): boolean { return this.formKey() === "erstbegehung"; }

	private diary(): boolean { return this.formKey() === "bautagebuch"; }

	/** Objektarten (Werteliste „objectType“) für „nur für bestimmte Objektarten“. */
	private objectTypes(): { key: string; text: string }[] {
		return this.items.filter((i) => i.list === "objectType" && i.isActive !== false).map((i) => ({ key: i.key, text: i.label }));
	}

	private async loadForm(): Promise<void> {
		const key = this.formKey();
		this.schema = await formSchema(key, true);
		this.targets = key === "erstbegehung" ? fieldsOf((await bauakteSchema()) ?? { groups: [] } as unknown as FormSchema).filter((f) => f.path)
			.map((f) => ({ key: f.path, text: f.label })) : [];
		// Freitext der Erstbegehung in „Hinweise und Zugang“ übernehmen: Der Server hängt den Text an die Hinweise an.
		if (key === "erstbegehung") this.targets.push({ key: "project.siteAccess", text: "Hinweise und Zugang (Text wird angehängt)" });
		this.model().setProperty("/formHint", formHints[key]);
		this.model().setProperty("/dirty", false);
		this.showForm();
	}

	private showForm(): void {
		const rows: FormRow[] = [];
		(this.schema?.groups ?? []).forEach((g, gi) => {
			// Bautagebuch: Standardabschnitte der früheren Erfassung fragt der Tagesbericht nicht mehr ab; sie bleiben gespeichert, aber verborgen.
			const shown = this.diary() ? g.fields.filter((f) => f.type !== "section") : g.fields;
			if (this.diary() && !shown.length && g.fields.length) return;
			rows.push({ group: true, gi, fi: -1, label: g.label, typeText: "Gruppe", infoText: `Gruppe mit ${shown.length === 1 ? "1 Feld" : `${shown.length} Feldern`}`,
				required: false, badge: false, builtin: false });
			g.fields.forEach((f, fi) => (this.diary() && f.type === "section") || rows.push({
				group: false, gi, fi, label: f.label, typeText: typeTexts[f.type] ?? f.type,
				infoText: [f.builtin ? (this.diary() ? "Standardabschnitt" : "eingebaut") : "eigenes Feld", f.list ? listTitle(f.list) : f.unit ?? "",
					f.target ? `ergänzt ${this.targets.find((t) => t.key === f.target)?.text ?? f.target}` : "",
					f.inactive ? "ausgeblendet" : "", f.showIf ? `nur bei Ja: ${fieldsOf(this.schema!).find((x) => x.key === f.showIf)?.label ?? f.showIf}` : "",
					f.objectTypes?.length ? `nur ${f.objectTypes.map((k) => this.objectTypes().find((o) => o.key === k)?.text ?? k).join(", ")}` : ""].filter(Boolean).join(", "),
				required: !!f.required, badge: this.inspection() ? !!f.photos : this.diary() ? !f.inactive : !!f.badge, builtin: !!f.builtin,
			}));
		});
		this.model().setProperty("/formRows", rows);
	}

	private changed(): void {
		this.dirty();
		this.showForm();
		this.applyFilter();
	}

	private rowOf(e: Event): FormRow {
		return (e.getSource() as Control).getBindingContext("view")?.getObject() as FormRow;
	}

	onFormLabel(e: Event): void {
		const r = this.rowOf(e);
		const label = String(e.getParameter("value" as never) ?? "");
		if (r.group) this.schema!.groups[r.gi].label = label;
		else this.schema!.groups[r.gi].fields[r.fi].label = label;
		this.dirty();
	}

	onFormFlag(e: Event): void {
		const r = this.rowOf(e);
		const f = this.schema!.groups[r.gi].fields[r.fi];
		f.required = r.required;
		if (this.inspection()) f.photos = r.badge;
		else if (this.diary()) f.inactive = !r.badge;
		else f.badge = r.badge;
		this.dirty();
	}

	onMoveRow(e: Event): void {
		const r = this.rowOf(e);
		const dir = Number((e.getSource() as Control).data("dir"));
		const groups = this.schema!.groups;
		if (r.group) {
			const j = r.gi + dir;
			if (j < 0 || j >= groups.length) return;
			[groups[r.gi], groups[j]] = [groups[j], groups[r.gi]];
		} else {
			const fields = groups[r.gi].fields;
			const j = r.fi + dir;
			if (j >= 0 && j < fields.length) [fields[r.fi], fields[j]] = [fields[j], fields[r.fi]];
			else if (j < 0 && r.gi > 0) groups[r.gi - 1].fields.push(...fields.splice(r.fi, 1));
			else if (j >= fields.length && r.gi < groups.length - 1) groups[r.gi + 1].fields.unshift(...fields.splice(r.fi, 1));
			else return;
		}
		this.changed();
	}

	/** Ziehen im Formular: Felder an jede Stelle (auch in eine andere Gruppe), Gruppen vor oder hinter andere Gruppen. */
	onDropForm(e: Event): void {
		const info = this.dropInfo(e, "/formRows");
		if (!info || info.from === info.to) return;
		const rows = this.model().getProperty("/formRows") as FormRow[];
		const groups = this.schema!.groups;
		const source = rows[info.from];
		const order = moveTo(rows, info.from, info.to);
		if (source.group) {
			// Neue Reihenfolge der Gruppen aus den Gruppenzeilen.
			const keys = order.filter((r) => r.group).map((r) => r.gi);
			this.schema!.groups = keys.map((gi) => groups[gi]);
		} else {
			// Feld gehört zur letzten Gruppenzeile davor; vor der ersten Gruppe: in die erste Gruppe.
			const at = order.indexOf(source);
			const before = order.slice(0, at).reverse().find((r) => r.group);
			const targetGroup = before ? before.gi : 0;
			const field = groups[source.gi].fields[source.fi];
			const position = order.slice(0, at).filter((r) => !r.group && r.gi === targetGroup && r !== source).length;
			groups[source.gi].fields.splice(source.fi, 1);
			groups[targetGroup].fields.splice(Math.min(position, groups[targetGroup].fields.length), 0, field);
		}
		this.changed();
	}

	async onRemoveRow(e: Event): Promise<void> {
		const r = this.rowOf(e);
		const groups = this.schema!.groups;
		if (r.group) {
			if (groups[r.gi].fields.length && !(await this.confirm(`Gruppe „${r.label}“ mit ${groups[r.gi].fields.length} Feldern entfernen? Bereits erfasste Werte bleiben in den Bauakten gespeichert.`, { action: "Entfernen", danger: true }))) return;
			groups.splice(r.gi, 1);
		} else {
			groups[r.gi].fields.splice(r.fi, 1);
		}
		this.changed();
	}

	async onEditRow(e: Event): Promise<void> {
		const r = this.rowOf(e);
		const groups = this.schema!.groups;
		if (r.group) {
			const v = await openForm<Record<string, unknown>>({ title: "Gruppe umbenennen", width: "26rem", initial: { label: r.label }, submitText: "Übernehmen",
				fields: [{ key: "label", label: "Bezeichnung", required: true, maxLength: 100 }], submit: async (x) => x });
			if (v) { groups[r.gi].label = String(v.label).trim(); this.changed(); }
			return;
		}
		const f = groups[r.gi].fields[r.fi];
		const v = await this.fieldDialog(f);
		if (v) { Object.assign(f, v); this.changed(); }
	}

	onAddGroup(): void {
		void openForm<Record<string, unknown>>({ title: "Gruppe anlegen", width: "26rem", submitText: "Übernehmen",
			fields: [{ key: "label", label: "Bezeichnung", required: true, maxLength: 100 }], submit: async (x) => x }).then((v) => {
			if (!v || !this.schema) return;
			this.schema.groups.push({ key: keyOf(String(v.label)).replace(/[^A-Za-z0-9_]/g, "_") || `gruppe${this.schema.groups.length + 1}`, label: String(v.label).trim(), fields: [] });
			this.changed();
		});
	}

	async onAddField(): Promise<void> {
		if (!this.schema) return;
		if (!this.schema.groups.length) this.schema.groups.push(this.diary() ? { key: "tag", label: "Tag", fields: [] } : { key: "bauvorhaben", label: "Bauvorhaben", fields: [] });
		const v = await this.fieldDialog(null);
		if (!v) return;
		const target = this.schema.groups.find((g) => g.key === v.group) ?? this.schema.groups[this.schema.groups.length - 1];
		delete v.group;
		target.fields.push(v as unknown as SchemaField);
		this.changed();
	}

	/** Dialog für ein Feld: eingebaut (nur Beschriftung, Pflicht, Badge, Hinweis) oder eigenes Feld. */
	private async fieldDialog(f: SchemaField | null): Promise<(Partial<SchemaField> & { group?: string }) | null> {
		const used = new Set(fieldsOf(this.schema!).map((x) => x.key));
		const inspection = this.inspection();
		const diary = this.diary();
		const builtins = inspection ? inspectionBuiltins : diary ? diaryBuiltins : builtinFields;
		const freeBuiltins = diary ? [] : Object.entries(builtins).filter(([k]) => !used.has(k));
		const yesNo = diary || inspection ? fieldsOf(this.schema!).filter((x) => x.type === "boolean" && x.key !== f?.key).map((x) => ({ key: x.key, text: x.label })) : [];
		const lists = [...new Set(this.items.map((i) => i.list))].map((key) => ({ key, text: listTitle(key) }));
		const result = await openForm<Record<string, unknown>>({
			title: f ? `Feld „${f.label}“ bearbeiten` : "Feld hinzufügen", width: "34rem", submitText: "Übernehmen",
			initial: f ? { label: f.label, type: f.type, list: f.list ?? "", unit: f.unit ?? "", help: f.help ?? "", required: !!f.required, badge: !!f.badge,
				photos: !!f.photos, target: f.target ?? "", active: !f.inactive, objectTypes: f.objectTypes ?? [], showIf: f.showIf ?? "" }
				: { source: freeBuiltins.length ? freeBuiltins[0][0] : "custom", type: inspection ? "check" : "text", group: this.schema!.groups[this.schema!.groups.length - 1].key,
					active: true, objectTypes: [] },
			fields: [
				...(f ? [] : [
					{ key: "source", label: "Feld", type: "select" as const, required: true,
						options: [...freeBuiltins.map(([key, b]) => ({ key, text: `${b.label} (eingebaut)` })), { key: "custom", text: "Eigenes Feld …" }] },
					{ key: "group", label: "Gruppe", type: "select" as const, required: true, options: this.schema!.groups.map((g) => ({ key: g.key, text: g.label })) },
				]),
				{ key: "label", label: "Beschriftung", maxLength: 100, help: f?.builtin || !f ? "Bei eingebauten Feldern leer lassen für die Standardbeschriftung." : undefined },
				...(f?.builtin ? [] : [
					{ key: "type", label: "Typ (eigenes Feld)", type: "select" as const,
						options: Object.entries(typeTexts).filter(([key]) => key !== "section" && (inspection || key !== "check")
							&& (diary || (key !== "time" && key !== "photo"))).map(([key, text]) => ({ key, text })) },
					...(inspection ? [{ key: "target", label: "Ergänzt in den Basisdaten", type: "select" as const, options: this.targets, placeholder: "(nicht übernehmen)",
						help: "Der erfasste Wert wird beim Speichern der Erstbegehung in dieses Feld der Bauakte übernommen." }] : []),
					{ key: "list", label: "Werteliste (bei Auswahl)", type: "select" as const, options: lists, placeholder: "keine" },
					{ key: "unit", label: "Einheit", maxLength: 20, placeholder: "z. B. m, mm, m²" },
				]),
				{ key: "help", label: "Hinweis", maxLength: 300 },
				{ key: "required", label: "Pflichtfeld", type: "switch" as const },
				...(inspection && f?.type !== "check" && !f?.builtin ? [{ key: "showIf", label: "Nur bei Ja", type: "select" as const, options: yesNo,
					placeholder: "immer zeigen", help: "Erscheint nur, wenn dieses Ja/Nein-Feld mit Ja beantwortet ist (z. B. „Art der Fußbodenheizung“ bei „Fußbodenheizung“)." }] : []),
				...(diary ? [
					...(f?.builtin ? [] : [{ key: "showIf", label: "Nur bei Ja", type: "select" as const, options: yesNo, placeholder: "immer zeigen",
						help: "Nachfrage: erscheint nur, wenn dieses Ja/Nein-Feld mit Ja beantwortet ist (z. B. „Welche Behinderung?“ bei „Behinderungen?“)." }]),
					{ key: "active", label: "Aktiv", type: "switch" as const, help: "Ausgeblendete Felder fragen Web und Apps nicht mehr ab; erfasste Werte bleiben erhalten." },
					{ key: "objectTypes", label: "Nur für Objektarten", type: "multi" as const, options: this.objectTypes(), placeholder: "alle Objektarten",
						help: "Leer: bei allen Bauakten. Sonst nur bei Bauakten mit dieser Objektart (Basisdaten)." },
				] : [inspection ? { key: "photos", label: "Fotos je Punkt", type: "switch" as const } : { key: "badge", label: "Im Kopf als Badge zeigen", type: "switch" as const }]),
			],
			submit: async (x) => x,
		});
		if (!result) return null;
		const s = (k: string) => String(result[k] ?? "").trim();
		const diaryFlags = diary ? { inactive: !result.active, objectTypes: ((result.objectTypes as string[] | undefined) ?? []).length ? result.objectTypes as string[] : null,
			...(f?.builtin ? {} : { showIf: s("showIf") || null }) }
			: inspection && !f?.builtin ? { showIf: (s("type") || f?.type) === "check" ? null : s("showIf") || null } : {};
		if (f) {
			return { label: s("label") || f.label, help: s("help") || null, required: !!result.required, badge: !!result.badge, photos: !!result.photos, ...diaryFlags,
				...(f.builtin ? {} : { type: (s("type") || f.type) as SchemaFieldType, list: s("list") || null, unit: s("unit") || null, target: s("target") || null }) };
		}
		const source = s("source");
		if (source !== "custom") {
			const b = builtins[source] as { label: string; type: SchemaFieldType; list?: string; unit?: string };
			return { key: source, label: s("label") || b.label, type: b.type, path: "", list: b.list ?? null, unit: b.unit ?? null, help: s("help") || null,
				required: !!result.required, badge: !!result.badge, photos: !!result.photos, builtin: true, group: s("group"), ...diaryFlags };
		}
		const label = s("label");
		if (!label) { this.toast("Bitte eine Beschriftung angeben."); return null; }
		let key = keyOf(label).replace(/[^A-Za-z0-9_]/g, "_").replace(/^[^A-Za-z]+/, "") || "feld";
		while (used.has(key) || key in builtins) key = `${key}_2`;
		const type = (s("type") || (inspection ? "check" : "text")) as SchemaFieldType;
		if (type === "select" && !s("list")) { this.toast("Für eine Auswahl bitte eine Werteliste wählen."); return null; }
		return { ...diaryFlags, key, label, type, path: inspection || diary ? "" : `project.custom.${key}`, list: type === "select" ? s("list") : null, unit: s("unit") || null, help: s("help") || null,
			required: !!result.required, badge: !inspection && !!result.badge, photos: inspection && !!result.photos, builtin: false, group: s("group"),
			target: inspection && type !== "check" ? s("target") || null : null };
	}

	private async saveForm(): Promise<void> {
		if (!this.schema) return;
		if (this.schema.groups.some((g) => !g.label.trim() || g.fields.some((f) => !f.label.trim()))) {
			this.toast("Bitte für jede Gruppe und jedes Feld eine Beschriftung angeben.");
			return;
		}
		const saved = await this.run(() => put<FormSchema>(`forms/${this.formKey()}`, { groups: this.schema!.groups }));
		if (saved) {
			this.toast("Formular gespeichert");
			await this.loadForm();
			this.contents[this.selected!] = fieldsOf(saved).map((f) => f.label);
			this.applyFilter();
		}
	}

	// ---- Wichtigste Angaben der Bauakte (bis zu zehn Felder, geordnet) -------------------------------------------------

	private keyFieldSettings: KeyFieldSettings | null = null;
	private keyFieldKeys: string[] = [];

	/** Formular der Auswahl: „bauakte“ (Wichtigste Angaben) oder „bautagebuch“ (Kurzfragen im Tagesbericht). */
	private keyFieldForm(): string {
		return (this.model().getProperty("/entry") as MasterDataEntry | null)?.form ?? "bauakte";
	}

	private async loadKeyFields(): Promise<void> {
		const form = this.keyFieldForm();
		const settings = await get<KeyFieldSettings>(`forms/${form}/key-fields`).catch(() => null);
		if (!settings) return;
		this.keyFieldSettings = settings;
		this.keyFieldKeys = [...settings.keyFields];
		const m = this.model();
		const diary = form === "bautagebuch";
		m.setProperty("/keyFieldsInfo", diary
			? "Diese Fragen stehen im Tagesbericht unter den drei Texten, in Web und Apps, in dieser Reihenfolge. Höchstens drei, damit der Bericht in unter einer Minute ausgefüllt ist. Wählbar sind aktive eigene Felder des Formulars Bautagebuch (Ja/Nein, Zahl, Auswahl, kurzer Text). Felder mit „Nur bei Ja“ erscheinen als Nachfrage dazu."
			: "Diese Felder stehen in jeder Bauakte ganz oben, im Web und in den Apps, in dieser Reihenfolge. Alle übrigen stehen unter „Alle Basisdaten“.");
		m.setProperty("/keyFieldsEmpty", diary ? "Keine Kurzfragen gewählt. Der Tagesbericht fragt nur die drei Texte ab."
			: "Keine Wichtigsten Angaben gewählt. Alle Felder stehen unter „Alle Basisdaten“.");
		m.setProperty("/keyFieldsMax", settings.maxCount);
		m.setProperty("/keyFieldsDefault", settings.isDefault);
		m.setProperty("/dirty", false);
		this.showKeyFields();
	}

	private showKeyFields(): void {
		const available = this.keyFieldSettings?.available ?? [];
		const m = this.model();
		m.setProperty("/keyFields", keyFieldRows(this.keyFieldKeys, available));
		m.setProperty("/keyFieldChoices", available.filter((a) => !this.keyFieldKeys.includes(a.key)));
	}

	private keyFieldsChanged(): void {
		this.dirty();
		this.showKeyFields();
	}

	async onAddKeyField(): Promise<void> {
		const choices = this.model().getProperty("/keyFieldChoices") as KeyFieldOption[];
		if (!choices.length || this.keyFieldKeys.length >= (this.keyFieldSettings?.maxCount ?? KEY_FIELDS_MAX)) return;
		const v = await openForm<Record<string, unknown>>({
			title: "Feld hinzufügen", width: "28rem", submitText: "Hinzufügen", initial: { key: choices[0].key },
			fields: [{ key: "key", label: "Feld", type: "select", required: true, options: choices.map((c) => ({ key: c.key, text: `${c.label} (${c.group})` })) }],
			submit: async (x) => x,
		});
		if (!v || !v.key || this.keyFieldKeys.includes(String(v.key))) return;
		this.keyFieldKeys.push(String(v.key));
		this.keyFieldsChanged();
	}

	onMoveKeyField(e: Event): void {
		const src = e.getSource() as Control;
		const row = src.getBindingContext("view")?.getObject() as { key: string };
		this.keyFieldKeys = moveKeyField(this.keyFieldKeys, row.key, Number(src.data("dir")));
		this.keyFieldsChanged();
	}

	onDropKeyField(e: Event): void {
		const info = this.dropInfo(e, "/keyFields");
		if (!info || info.from === info.to) return;
		this.keyFieldKeys = moveTo(this.keyFieldKeys, info.from, info.to);
		this.keyFieldsChanged();
	}

	onRemoveKeyField(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as { key: string };
		this.keyFieldKeys = this.keyFieldKeys.filter((k) => k !== row.key);
		this.keyFieldsChanged();
	}

	async onResetKeyFields(): Promise<void> {
		const question = this.keyFieldForm() === "bautagebuch"
			? "Die Kurzfragen auf die Vorgabe zurücksetzen (Baustelle besenrein hinterlassen, Behinderungen)? Fehlende Felder der Vorgabe legt der Server beim nächsten Start wieder an."
			: "Die Wichtigsten Angaben auf die Vorgabe zurücksetzen (Projektart, Estrichdaten, Gesamtfläche, Wunschtermin)?";
		if (!(await this.confirm(question, { action: "Zurücksetzen" }))) return;
		await this.saveKeyFields(null);
	}

	private async saveKeyFields(keys: string[] | null): Promise<void> {
		const form = this.keyFieldForm();
		const saved = await this.run(() => put<KeyFieldSettings>(`forms/${form}/key-fields`, { keyFields: keys }));
		if (!saved) return;
		this.toast(form === "bautagebuch" ? "Kurzfragen gespeichert" : "Wichtigste Angaben gespeichert");
		// Bauakten und Tagesbericht zeigen die neue Auswahl sofort (Schema neu laden).
		if (form === "bautagebuch") void formSchema("bautagebuch", true);
		else void bauakteSchema(true);
		this.keyFieldSettings = saved;
		this.keyFieldKeys = [...saved.keyFields];
		this.model().setProperty("/keyFieldsDefault", saved.isDefault);
		this.model().setProperty("/dirty", false);
		this.showKeyFields();
	}

	// ---- Tagesbericht (Felder der App-Erfassung, Textbausteine, Zusatzangaben im Web) ------------------------------------

	private showDailyReport(config: DailyReportConfig): void {
		const names: Record<string, string> = { text: "Was wurde gemacht?", media: "Fotos und Videos", openTasks: "Noch zu tun", remarks: "Sonstige Anmerkungen",
			staff: "Personal und Stunden", hindrances: "Behinderungen", weather: "Wetter" };
		this.model().setProperty("/daily", {
			isDefault: config.isDefault === true,
			fields: config.fields.map((f) => ({ ...f, name: names[f.key] ?? f.key, placeholder: f.placeholder ?? "",
				defaultLabel: DAILY_REPORT_DEFAULT.fields.find((d) => d.key === f.key)?.label ?? "", hasPlaceholder: f.key !== "media" && f.key !== "weather" && f.key !== "staff" })),
			phrases: config.phrases.map((text, i) => ({ text, position: i + 1 })),
			web: WEB_SECTIONS.map((w) => ({ ...w, selected: config.webSections.includes(w.key) })),
		});
	}

	private async loadDailyReport(): Promise<void> {
		const config = await get<DailyReportConfig>("forms/bautagebuch/daily-report").catch(() => null);
		this.showDailyReport(dailyReportOf(config));
		this.model().setProperty("/dirty", false);
	}

	/** Eingaben der Seite als Einstellung (Reihenfolge der Textbausteine wie angezeigt). */
	private dailyReportInput(): DailyReportConfig {
		const d = this.model().getProperty("/daily") as { fields: (DailyReportField & { placeholder: string })[]; phrases: { text: string }[]; web: { key: string; selected: boolean }[] };
		return {
			fields: d.fields.map((f) => ({ key: f.key, visible: f.visible, required: f.visible && f.required, label: f.label, placeholder: f.placeholder || null })),
			phrases: d.phrases.map((p) => p.text.trim()).filter(Boolean),
			webSections: d.web.filter((w) => w.selected).map((w) => w.key),
		};
	}

	onDailyChange(): void {
		this.dirty();
	}

	private setPhrases(texts: string[]): void {
		this.model().setProperty("/daily/phrases", texts.map((text, i) => ({ text, position: i + 1 })));
		this.dirty();
	}

	private phrases(): string[] {
		return (this.model().getProperty("/daily/phrases") as { text: string }[]).map((p) => p.text);
	}

	async onAddPhrase(): Promise<void> {
		const v = await openForm<Record<string, unknown>>({
			title: "Textbaustein hinzufügen", width: "28rem", submitText: "Hinzufügen", initial: { text: "" },
			fields: [{ key: "text", label: "Text", type: "text", required: true, maxLength: 60, placeholder: "z. B. Fugen geschnitten" }],
			submit: async (x) => {
				if (this.phrases().some((p) => p.trim().toLowerCase() === String(x.text).trim().toLowerCase())) throw new Error("Diesen Textbaustein gibt es schon.");
				return x;
			},
		});
		if (!v) return;
		this.setPhrases([...this.phrases(), String(v.text).trim()]);
	}

	onMovePhrase(e: Event): void {
		const src = e.getSource() as Control;
		const row = src.getBindingContext("view")?.getObject() as { position: number };
		const list = this.phrases();
		const i = row.position - 1;
		const j = i + Number(src.data("dir"));
		if (j < 0 || j >= list.length) return;
		[list[i], list[j]] = [list[j], list[i]];
		this.setPhrases(list);
	}

	onDropPhrase(e: Event): void {
		const info = this.dropInfo(e, "/daily/phrases");
		if (!info || info.from === info.to) return;
		this.setPhrases(moveTo(this.phrases(), info.from, info.to));
	}

	onRemovePhrase(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as { position: number };
		this.setPhrases(this.phrases().filter((_, i) => i !== row.position - 1));
	}

	async onResetDailyReport(): Promise<void> {
		if (!(await this.confirm("Den Tagesbericht auf die Vorgabe zurücksetzen (drei Texte mit Fotos und Videos, Textbausteine ab Werk)?", { action: "Zurücksetzen" }))) return;
		await this.saveDailyReport(true);
	}

	private async saveDailyReport(reset: boolean): Promise<void> {
		const body = reset ? {} : this.dailyReportInput();
		const saved = await this.run(() => put<DailyReportConfig>("forms/bautagebuch/daily-report", body));
		if (!saved) return;
		this.toast("Tagesbericht gespeichert");
		void formSchema("bautagebuch", true);
		this.showDailyReport(dailyReportOf(saved));
		this.model().setProperty("/dirty", false);
	}

	// ---- Textbausteine und Vorlagen (Dialog, Änderungen gelten sofort) ---------------------------------------------------

	private catalogKind(): CatalogKind {
		return (this.model().getProperty("/entry") as MasterDataEntry).catalog!;
	}

	private showCatalog(): void {
		const kind = this.catalogKind();
		const rows: CatalogRow[] = this.catalogAll.filter((c) => c.kind === kind).sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name))
			.map((c, n) => ({ ...c, position: n + 1, preview: preview(c) }));
		const m = this.model();
		m.setProperty("/catalogRows", rows);
		m.setProperty("/catalogEmpty", catalogEmpty[kind]);
		const inactive = rows.filter((r) => !r.isActive).length;
		m.setProperty("/rowsInfo", `${rows.length} Einträge${inactive ? `, davon ${inactive} inaktiv` : ""}`);
	}

	private async reloadCatalog(): Promise<void> {
		this.catalogAll = (await get<CatalogEntry[]>("catalog").catch(() => null)) ?? this.catalogAll;
		invalidateCatalog();
		this.contents[this.selected!] = this.catalogAll.filter((c) => c.kind === this.catalogKind()).map((c) => `${c.name} ${String(c.content.text ?? c.content.description ?? "")}`);
		this.showCatalog();
		this.applyFilter();
		this.renderList();
	}

	private saveCatalog(entry: CatalogEntry, changes: Partial<CatalogEntry>): Promise<CatalogEntry> {
		const next = { ...entry, ...changes };
		return put<CatalogEntry>(`catalog/${entry.id}`, { kind: next.kind, name: next.name, content: next.content, sortOrder: next.sortOrder, isActive: next.isActive,
			version: entry.version });
	}

	async onToggleCatalog(e: Event): Promise<void> {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as CatalogRow;
		const on = Boolean(e.getParameter("state" as never));
		if (await this.run(() => this.saveCatalog(row, { isActive: on }))) this.toast(`${row.name} ${on ? "aktiviert" : "deaktiviert"}`);
		await this.reloadCatalog();
	}

	private async reorderCatalog(rows: CatalogRow[]): Promise<void> {
		const changed = renumber(rows.map((r) => ({ ...r })));
		await this.run(() => Promise.all(changed.map((r) => this.saveCatalog(rows.find((x) => x.id === r.id)!, { sortOrder: r.sortOrder }))));
		await this.reloadCatalog();
	}

	async onMoveCatalog(e: Event): Promise<void> {
		const src = e.getSource() as Control;
		const rows = this.model().getProperty("/catalogRows") as CatalogRow[];
		const from = rows.indexOf(src.getBindingContext("view")?.getObject() as CatalogRow);
		await this.reorderCatalog(moveTo(rows, from, from + Number(src.data("dir"))));
	}

	async onDropCatalog(e: Event): Promise<void> {
		const info = this.dropInfo(e, "/catalogRows");
		if (info && info.from !== info.to) await this.reorderCatalog(moveTo(this.model().getProperty("/catalogRows") as CatalogRow[], info.from, info.to));
	}

	onEdit(e: Event): void {
		if (!this.model().getProperty("/canManage")) return;
		const entry = (e.getSource() as Control).getBindingContext("view")?.getObject() as CatalogEntry;
		void this.edit(entry.kind, entry);
	}

	async onDelete(e: Event): Promise<void> {
		const entry = (e.getSource() as Control).getBindingContext("view")?.getObject() as CatalogEntry;
		if (!(await this.confirm(`„${entry.name}“ endgültig löschen? Deaktivierte Einträge bleiben sonst erhalten und lassen sich wieder aktivieren.`,
			{ action: "Löschen", danger: true }))) return;
		if (await this.run(async () => { await del(`catalog/${entry.id}`); return true; })) {
			this.toast("Gelöscht");
			await this.reloadCatalog();
		}
	}

	private async edit(kind: CatalogKind, entry: CatalogEntry | null): Promise<void> {
		const c = entry?.content ?? {};
		const name = { key: "name", label: "Name", required: true, maxLength: 200 };
		const active = { key: "isActive", label: "Aktiv", type: "switch" as const };
		const fields = kind === "textBlock"
			? [name, { key: "text", label: "Text", type: "textarea" as const, rows: 6, required: true, maxLength: 4000 },
				{ key: "usage", label: "Verwendung", type: "select" as const, options: [{ key: "general", text: "Notizen, Tagesberichte, Protokolle" },
					{ key: "helpdesk", text: "Helpdesk-Antworten (IT)" }], help: "Im Helpdesk ersetzt {Melder} den Namen und {Ticket} die Nummer." }, active]
			: kind === "folderTemplate"
				? [name, { key: "category", label: "Dokumentart", type: "select" as const, options: options(documentCategories) },
					{ key: "folders", label: "Unterordner (eine Zeile je Ordner)", type: "textarea" as const, rows: 6, required: true }, active]
				: [name, { key: "description", label: "Beschreibung", type: "textarea" as const, rows: 3, maxLength: 4000 },
					{ key: "rooms", label: "Räume (je Zeile: Name; Geschoss; Fläche m²; Dicke mm; FBH)", type: "textarea" as const, rows: 8,
						placeholder: "Wohnen/Essen; EG; 42,5; 65; FBH" }, active];
		const max = Math.max(0, ...this.catalogAll.filter((x) => x.kind === kind).map((x) => x.sortOrder));
		const saved = await openForm<CatalogEntry>({
			title: entry ? `${entry.name} bearbeiten` : addTexts[kind], submitText: "Speichern", width: "40rem",
			initial: {
				name: entry?.name ?? "", isActive: entry?.isActive ?? true,
				text: c.text ?? "", usage: ((c.usage as string[] | undefined) ?? []).includes("helpdesk") ? "helpdesk" : "general", category: c.category ?? "offer", folders: ((c.folders as string[]) ?? []).join("\n"),
				description: c.description ?? "", rooms: roomsToText(c.rooms as TemplateRoom[] | undefined),
			},
			fields,
			submit: (v) => {
				const content = kind === "textBlock" ? { text: String(v.text).trim(), ...(v.usage === "helpdesk" ? { usage: ["helpdesk"] } : {}) }
					: kind === "folderTemplate" ? { category: v.category, folders: String(v.folders).split("\n").map((f) => f.trim()).filter(Boolean) }
						: { description: String(v.description ?? "").trim() || null, rooms: textToRooms(String(v.rooms ?? "")) };
				return put<CatalogEntry>(`catalog/${entry?.id ?? uuidv7()}`, {
					kind, name: String(v.name).trim(), content, sortOrder: entry?.sortOrder ?? max + 10, isActive: v.isActive !== false, version: entry?.version ?? null,
				});
			},
		});
		if (saved) {
			this.toast("Gespeichert");
			await this.reloadCatalog();
		}
	}

	// ---- Interne Planbereiche (z. B. VERW): Dialog, Änderungen gelten sofort ----------------------------------------------

	private async loadAreas(): Promise<void> {
		const areas = (await this.run(() => get<PlanArea[]>("planning/areas", { all: true }))) ?? [];
		const rows = areas.map((a, n) => ({ ...a, position: n + 1, color: a.color ?? "#9E9E9E" }));
		const m = this.model();
		m.setProperty("/areaRows", rows);
		const inactive = rows.filter((r) => !r.isActive).length;
		m.setProperty("/rowsInfo", `${rows.length} Bereiche${inactive ? `, davon ${inactive} inaktiv` : ""}`);
		this.contents["interne-bereiche"] = rows.map((r) => `${r.code} ${r.name}`);
	}

	private saveArea(area: PlanArea, changes: Partial<PlanArea>): Promise<PlanArea> {
		const next = { ...area, ...changes };
		return put<PlanArea>(`planning/areas/${area.id}`, { code: next.code, name: next.name, color: next.color, isActive: next.isActive, sortOrder: next.sortOrder });
	}

	async onToggleArea(e: Event): Promise<void> {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as PlanArea;
		const on = Boolean(e.getParameter("state" as never));
		if (await this.run(() => this.saveArea(row, { isActive: on }))) this.toast(`${row.code} ${on ? "aktiviert" : "deaktiviert"}`);
		await this.loadAreas();
	}

	async onMoveArea(e: Event): Promise<void> {
		const src = e.getSource() as Control;
		const rows = this.model().getProperty("/areaRows") as (PlanArea & { position: number })[];
		const from = rows.indexOf(src.getBindingContext("view")?.getObject() as PlanArea & { position: number });
		const moved = moveTo(rows, from, from + Number(src.data("dir")));
		await this.run(() => Promise.all(moved.map((r, n) => (r.sortOrder === n * 10 ? null : this.saveArea(r, { sortOrder: n * 10 })))));
		await this.loadAreas();
	}

	onEditArea(e: Event): void {
		if (!this.model().getProperty("/canManage")) return;
		void this.editArea((e.getSource() as Control).getBindingContext("view")?.getObject() as PlanArea);
	}

	async onDeleteArea(e: Event): Promise<void> {
		const area = (e.getSource() as Control).getBindingContext("view")?.getObject() as PlanArea;
		if (!(await this.confirm(`Bereich „${area.code} ${area.name}“ endgültig löschen? Bereiche mit Einplanungen lassen sich nur deaktivieren.`,
			{ action: "Löschen", danger: true }))) return;
		if (await this.run(async () => { await del(`planning/areas/${area.id}`); return true; })) {
			this.toast("Gelöscht");
			await this.loadAreas();
		}
	}

	private async editArea(area: PlanArea | null): Promise<void> {
		const rows = (this.model().getProperty("/areaRows") as PlanArea[] | undefined) ?? [];
		const saved = await openForm<PlanArea>({
			title: area ? `${area.code} bearbeiten` : "Bereich anlegen", submitText: "Speichern", width: "30rem",
			initial: { code: area?.code ?? "", name: area?.name ?? "", color: area?.color ?? "#5C6BC0", isActive: area?.isActive ?? true },
			fields: [
				{ key: "code", label: "Kürzel", required: true, maxLength: 6, placeholder: "z. B. VERW",
					help: "Bis 6 Buchstaben oder Ziffern; erscheint in Plantafel, Wochenplan und Apps.",
					validate: (v) => (/^[A-Za-z0-9ÄÖÜäöü]{1,6}$/.test(String(v ?? "").trim()) ? null : "Bitte 1 bis 6 Buchstaben oder Ziffern.") },
				{ key: "name", label: "Bezeichnung", required: true, maxLength: 60, placeholder: "z. B. Verwaltung" },
				{ key: "color", label: "Farbe", type: "color" },
				{ key: "isActive", label: "Aktiv", type: "switch" },
			],
			submit: (v) => put<PlanArea>(`planning/areas/${area?.id ?? uuidv7()}`, {
				code: String(v.code).trim().toUpperCase(), name: String(v.name).trim(), color: v.color || null, isActive: v.isActive !== false,
				sortOrder: area?.sortOrder ?? Math.max(0, ...rows.map((r) => r.sortOrder)) + 10,
			}),
		});
		if (saved) {
			this.toast("Gespeichert");
			await this.loadAreas();
			this.renderList();
		}
	}
}

/** Interner Planbereich (z. B. VERW Verwaltung). */
interface PlanArea { id: string; code: string; name: string; color: string | null; isActive: boolean; sortOrder: number; version: number }

/** Kurzer Inhalt eines Textbausteins bzw. einer Vorlage für die Tabelle. */
function preview(c: CatalogEntry): string {
	if (c.kind === "textBlock") return String(c.content.text ?? "");
	if (c.kind === "folderTemplate") {
		const category = documentCategories[c.content.category as keyof typeof documentCategories]?.text ?? String(c.content.category ?? "");
		return `${category}: ${((c.content.folders as string[]) ?? []).join(", ")}`;
	}
	const rooms = ((c.content.rooms as TemplateRoom[]) ?? []).map((r) => [r.name, r.floor].filter(Boolean).join(" ")).join(", ");
	return [c.content.description as string | null, rooms ? `Räume: ${rooms}` : ""].filter(Boolean).join(". ");
}

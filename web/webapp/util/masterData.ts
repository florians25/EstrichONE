/**
 * Verwaltung › Stammdaten: Einträge der Übersicht (Gruppen, Kurzbeschreibung, Adresse), Suche über alle Stammdaten
 * einschließlich der Inhalte (Einträge der Wertelisten, Felder der Formulare, Textbausteine) und Hilfen für das Sortieren
 * und Bearbeiten in Tabellen. Ohne UI5-Abhängigkeit (mit Vitest geprüft).
 */

export type MasterDataKind = "valueList" | "form" | "keyFields" | "dailyReport" | "catalog" | "planAreas" | "link";

export interface MasterDataGroup { key: string; title: string }

export interface MasterDataEntry {
	/** Schlüssel in der Adresse (?bereich=…). */
	key: string;
	group: string;
	title: string;
	/** Ein kurzer Satz unter dem Titel. */
	description: string;
	icon: string;
	kind: MasterDataKind;
	/** Werteliste (kind valueList). */
	list?: string;
	/** Formular (kind form): „bauakte“, „erstbegehung“ oder „bautagebuch“; bei kind keyFields das Formular der Auswahl. */
	form?: string;
	/** Katalogart (kind catalog). */
	catalog?: "textBlock" | "folderTemplate" | "bauakteTemplate";
	/** Ziel einer anderen Seite (kind link). */
	path?: string;
	permission?: string;
	/** Weitere Suchbegriffe. */
	keywords?: string;
}

/** Gruppen der Übersicht in Anzeigereihenfolge. */
export const masterDataGroups: MasterDataGroup[] = [
	{ key: "lists", title: "Auswahllisten" },
	{ key: "forms", title: "Formulare der Bauakte" },
	{ key: "templates", title: "Vorlagen und Texte" },
	{ key: "planning", title: "Planung" },
	{ key: "elsewhere", title: "Stammdaten in anderen Bereichen" },
];

/** Bekannte Wertelisten mit Name und Kurzbeschreibung (Reihenfolge der Übersicht). */
export const valueListInfo: Record<string, { title: string; description: string; icon: string; keywords?: string }> = {
	screedType: { title: "Estricharten", description: "Estricharten mit Kurzform für die Kennzeichnung", icon: "sap-icon://product", keywords: "ct caf as zement calciumsulfat" },
	baseLeveling: { title: "Ausgleich Bodenplatte", description: "Ausgleichsschicht unter dem Estrich, EPS oder zementär", icon: "sap-icon://layout-2-row", keywords: "eps wlg wärmeleitgruppe ausgleichsestrich" },
	projectType: { title: "Projektarten", description: "Neubau, Sanierung, Anbau und weitere", icon: "sap-icon://project-definition-triangle-2", keywords: "neubau sanierung anbau umbau" },
	objectType: { title: "Objektarten", description: "Art des Bauvorhabens, z. B. Einfamilienhaus", icon: "sap-icon://building", keywords: "efh mfh gewerbe" },
	construction: { title: "Konstruktionen", description: "Verbund, Trennlage, schwimmend, Heizestrich", icon: "sap-icon://layers" },
	strengthClass: { title: "Festigkeitsklassen", description: "Druck- und Biegezugfestigkeit, z. B. C25-F4", icon: "sap-icon://measure" },
	heatingType: { title: "Heizungsarten", description: "Art der Fußbodenheizung", icon: "sap-icon://temperature", keywords: "fbh fußbodenheizung" },
	insulation: { title: "Dämmungen", description: "Dämmstoffe für die Basisdaten", icon: "sap-icon://shield" },
	materialGroup: { title: "Materialgruppen", description: "Auswahl beim Anfordern von Material: Sand, Zement, Dämmung", icon: "sap-icon://product", keywords: "sand zement dämmung materialbedarf anfordern" },
	priority: { title: "Prioritäten", description: "Dringlichkeit einer Bauakte", icon: "sap-icon://high-priority" },
	documentCategory: { title: "Dokumentarten", description: "Ordner der Dokumentablage", icon: "sap-icon://documents", keywords: "ordner ablage" },
};

/** Name einer Werteliste (eigene Listen: Schlüssel). */
export function listTitle(list: string): string {
	return valueListInfo[list]?.title ?? list;
}

export interface MasterDataOptions {
	/** Alle vorhandenen Wertelisten (Schlüssel), auch eigene. */
	lists: string[];
	/** Modul „Erstbegehung“ eingeschaltet. */
	inspections: boolean;
	/** Modul „Bautagebuch“ eingeschaltet (Formular „Bautagebuch“ für die Tagesdoku). */
	diary?: boolean;
	/** Modul „Planung“ eingeschaltet (interne Planbereiche wie VERW). */
	planning?: boolean;
	has: (permission: string) => boolean;
	/** Seite erreichbar (Module). */
	reachable: (path: string) => boolean;
}

/** Alle Einträge der Übersicht für diese Installation (Rechte und Module berücksichtigt). */
export function masterDataEntries(options: MasterDataOptions): MasterDataEntry[] {
	const known = Object.keys(valueListInfo);
	const lists = [...known, ...[...new Set(options.lists)].filter((l) => !known.includes(l)).sort()];
	const entries: MasterDataEntry[] = lists.map((list) => ({
		key: `liste-${list}`, group: "lists", kind: "valueList", list, title: listTitle(list),
		description: valueListInfo[list]?.description ?? "Eigene Werteliste", icon: valueListInfo[list]?.icon ?? "sap-icon://list",
		keywords: `werteliste auswahlliste ${list} ${valueListInfo[list]?.keywords ?? ""}`,
	}));
	entries.push(
		{ key: "formular-basisdaten", group: "forms", kind: "form", form: "bauakte", title: "Basisdaten", icon: "sap-icon://form",
			description: "Felder der Bauakte in Anlage, Übersicht und App", keywords: "formular felder pflichtfeld badge gruppe eigenes feld" },
		{ key: "wichtigste-angaben", group: "forms", kind: "keyFields", form: "bauakte", title: "Wichtigste Angaben", icon: "sap-icon://favorite-list",
			description: "Bis zu zehn Felder ganz oben in jeder Bauakte", keywords: "kopf oben reihenfolge kennwerte" },
	);
	if (options.inspections) {
		entries.push({ key: "formular-erstbegehung", group: "forms", kind: "form", form: "erstbegehung", title: "Erstbegehung", icon: "sap-icon://inspection",
			description: "Prüfpunkte und Angaben der Erstbegehung", keywords: "formular prüfpunkte begehung protokoll" });
	}
	if (options.diary) {
		entries.push({ key: "tagesbericht", group: "forms", kind: "dailyReport", form: "bautagebuch", title: "Tagesbericht", icon: "sap-icon://activity-items",
			description: "Felder der App-Erfassung, Textbausteine und Zusatzangaben im Web-Bautagebuch",
			keywords: "tagesbericht app erfassung pflicht platzhalter bezeichnung textbaustein schnellknopf personal stunden behinderung wetter bautagebuch" });
		entries.push({ key: "formular-bautagebuch", group: "forms", kind: "form", form: "bautagebuch", title: "Bautagebuch", icon: "sap-icon://notes",
			description: "Eigene Felder der Tagesdoku (Baustellenwerte und Kurzfragen)", keywords: "formular tagesdoku tagesbericht baustellenwerte eigene felder nachfrage" });
		entries.push({ key: "kurzfragen-tagesbericht", group: "forms", kind: "keyFields", form: "bautagebuch", title: "Kurzfragen im Tagesbericht",
			icon: "sap-icon://question-mark", description: "Bis zu drei kleine Fragen unter den Texten des Tagesberichts",
			keywords: "tagesbericht kurzfrage besenrein behinderung ja nein baustelle tagesdoku" });
	}
	entries.push(
		{ key: "textbausteine", group: "templates", kind: "catalog", catalog: "textBlock", title: "Textbausteine", icon: "sap-icon://text",
			description: "Wiederkehrende Texte für Notizen, Berichte und Helpdesk", keywords: "text baustein vorlage notiz" },
		{ key: "ordnervorlagen", group: "templates", kind: "catalog", catalog: "folderTemplate", title: "Ordnervorlagen", icon: "sap-icon://folder",
			description: "Unterordner je Dokumentart", keywords: "ordner unterordner dokumente ablage" },
		{ key: "bauakten-vorlagen", group: "templates", kind: "catalog", catalog: "bauakteTemplate", title: "Bauakten-Vorlagen", icon: "sap-icon://copy",
			description: "Beschreibung und Räume für neue Bauakten", keywords: "vorlage räume anlage assistent" },
	);
	if (options.planning && options.has("planning.read")) {
		entries.push({ key: "interne-bereiche", group: "planning", kind: "planAreas", title: "Interne Planbereiche", icon: "sap-icon://building",
			description: "Bereiche ohne Baustelle, z. B. VERW für Bürozeit", keywords: "verw verwaltung büro lager werkstatt schulung intern planung bereich" });
	}
	const links: MasterDataEntry[] = [
		{ key: "material", group: "elsewhere", kind: "link", path: "/material", permission: "materials.read", title: "Materialstamm", icon: "sap-icon://product",
			description: "Artikel mit Einheit, Preis und Lieferant", keywords: "material artikel einheit preis" },
		{ key: "lieferanten", group: "elsewhere", kind: "link", path: "/lieferanten", permission: "materials.read", title: "Lieferanten", icon: "sap-icon://supplier",
			description: "Lieferanten mit Kontakt und Bestellweg", keywords: "lieferant händler" },
		{ key: "artikel", group: "elsewhere", kind: "link", path: "/artikel", permission: "materials.read", title: "Artikel und Leistungen", icon: "sap-icon://product",
			description: "Abgleich mit Lexware Office", keywords: "lexware artikel leistungen" },
		{ key: "kolonnen", group: "elsewhere", kind: "link", path: "/planung/kolonnen", permission: "planning.read", title: "Kolonnen", icon: "sap-icon://group",
			description: "Kolonnen mit Farbe und Stammbesetzung", keywords: "kolonne team mitarbeiter" },
		{ key: "geraete", group: "elsewhere", kind: "link", path: "/planung/geraete", permission: "planning.read", title: "Geräte und Fahrzeuge", icon: "sap-icon://shipping-status",
			description: "Fahrzeuge, Pumpen und Maschinen", keywords: "fahrzeug pumpe maschine gerät" },
		{ key: "status", group: "elsewhere", kind: "link", path: "/system/firmendaten?bereich=statuswechsel", permission: "settings.manage", title: "Status der Bauakte", icon: "sap-icon://process",
			description: "Status aktivieren und automatische Wechsel", keywords: "status phase statuswechsel" },
		{ key: "module", group: "elsewhere", kind: "link", path: "/system/firmendaten?bereich=module", permission: "settings.manage", title: "Module", icon: "sap-icon://puzzle",
			description: "Funktionen ein- oder ausschalten, z. B. Erstbegehung", keywords: "module erstbegehung trocknung belegreife" },
	];
	entries.push(...links.filter((l) => (!l.permission || options.has(l.permission)) && options.reachable(l.path!)));
	return entries;
}

const fold = (value: string) => value.toLocaleLowerCase("de-DE").normalize("NFD").replace(/[̀-ͯ]/g, "").replace(/ß/g, "ss");

export interface MasterDataHit extends MasterDataEntry {
	/** Passende Inhalte (z. B. Einträge der Werteliste), höchstens drei. */
	hits: string[];
	/** Anzahl passender Inhalte. */
	hitCount: number;
}

/**
 * Suche über alle Stammdaten: Ein Eintrag passt, wenn alle Wörter in Titel, Beschreibung, Gruppe oder Suchbegriffen stehen
 * oder wenn ein Inhalt (Text aus <paramref name="contents"/>) alle Wörter enthält. Ohne Suchtext: alle Einträge.
 */
export function searchMasterData(entries: MasterDataEntry[], query: string, contents: Record<string, string[]> = {}): MasterDataHit[] {
	const words = fold(query).split(/\s+/).filter(Boolean);
	if (!words.length) return entries.map((e) => ({ ...e, hits: [], hitCount: 0 }));
	const all = (text: string) => { const t = fold(text); return words.every((w) => t.includes(w)); };
	const result: MasterDataHit[] = [];
	for (const e of entries) {
		const group = masterDataGroups.find((g) => g.key === e.group)?.title ?? "";
		const own = all([e.title, e.description, group, e.keywords ?? ""].join(" "));
		const matches = (contents[e.key] ?? []).filter(all);
		if (own || matches.length) result.push({ ...e, hits: matches.slice(0, 3), hitCount: matches.length });
	}
	return result;
}

/** Text der Trefferzeile, z. B. „2 Treffer: Calciumsulfat-Fließestrich (CAF), Gussasphalt (AS)“. */
export function hitText(hit: MasterDataHit): string {
	if (!hit.hitCount) return "";
	const more = hit.hitCount > hit.hits.length ? ` und ${hit.hitCount - hit.hits.length} weitere` : "";
	return `${hit.hitCount} Treffer: ${hit.hits.join(", ")}${more}`;
}

/** Element von Position <paramref name="from"/> an Position <paramref name="to"/> verschieben (neues Feld). */
export function moveTo<T>(items: T[], from: number, to: number): T[] {
	const out = [...items];
	if (from < 0 || from >= out.length || to < 0 || to >= out.length || from === to) return out;
	const [item] = out.splice(from, 1);
	out.splice(to, 0, item);
	return out;
}

/**
 * Ziel beim Ablegen per Drag and Drop: Index nach dem Entfernen des gezogenen Elements. <paramref name="position"/> wie in UI5
 * („Before“ bzw. „After“ das Ziel).
 */
export function dropIndex(from: number, target: number, position: "Before" | "After" | string): number {
	let to = position === "After" ? target + 1 : target;
	if (from < to) to -= 1;
	return to;
}

/** Reihenfolge neu durchzählen (10, 20, 30 …); liefert nur die Einträge, deren Wert sich ändert. */
export function renumber<T extends { sortOrder: number }>(items: T[]): T[] {
	const changed: T[] = [];
	items.forEach((item, i) => {
		const order = (i + 1) * 10;
		if (item.sortOrder !== order) {
			item.sortOrder = order;
			changed.push(item);
		}
	});
	return changed;
}

/** Schlüssel aus einer Bezeichnung: „Magnesia-Estrich (MA)“ → „magnesia_estrich_ma“. */
export function keyOf(label: string): string {
	return label.toLowerCase().replace(/ä/g, "ae").replace(/ö/g, "oe").replace(/ü/g, "ue").replace(/ß/g, "ss")
		.replace(/[^a-z0-9]+/g, "_").replace(/^_+|_+$/g, "").slice(0, 40) || "wert";
}

/** Freier Schlüssel: bei Gleichheit mit _2, _3 … ergänzt. */
export function uniqueKey(base: string, used: Iterable<string>): string {
	const taken = new Set(used);
	if (!taken.has(base)) return base;
	for (let n = 2; ; n++) {
		const candidate = `${base.slice(0, 37)}_${n}`;
		if (!taken.has(candidate)) return candidate;
	}
}

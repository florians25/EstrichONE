/**
 * Freie Eingabe für den Materialbedarf (gleiche Regeln wie MaterialEntryParser in den Apps): „10 Rollen Randdämmstreifen, fünf Sack Zement
 * und 2 Paletten EPS 40 mm“ ergibt drei Positionen. Getrennt wird an Semikolon, Komma, Satzende und vor einer neuen Mengenangabe; Maße wie
 * „8 mm“ oder „4 m breit“ gehören zur Bezeichnung. Ohne UI5-Abhängigkeit, in Vitest geprüft.
 */
export interface MaterialEntry {
	quantity: number;
	/** `null`: nicht genannt. */
	unit: string | null;
	name: string;
}

const table = (text: string): Map<string, string> => new Map(text.split(" ").map((pair) => pair.split(":") as [string, string]));
const numbers = (text: string): Map<string, number> => new Map(text.split(" ").map((pair) => { const [word, value] = pair.split(":"); return [word!, Number(value)]; }));
const words = (text: string): Set<string> => new Set(text.split(" "));

const containers = table("stk:Stk stck:Stk stück:Stk stücke:Stk sack:Sack säcke:Sack säcken:Sack eimer:Eimer eimern:Eimer rolle:Rolle rollen:Rolle palette:Palette "
	+ "paletten:Palette paket:Paket pakete:Paket karton:Karton kartons:Karton kanister:Kanister bund:Bund beutel:Beutel dose:Dose dosen:Dose tube:Tube tuben:Tube "
	+ "kartusche:Kartusche kartuschen:Kartusche platte:Platte platten:Platte");
const measures = table("kg:kg kilo:kg kilogramm:kg t:t tonne:t tonnen:t l:l liter:l m:m meter:m lfm:lfm m²:m² m2:m² qm:m² quadratmeter:m² m³:m³ m3:m³ cbm:m³ kubikmeter:m³");
/** Nach einer Zahl: Maß in der Bezeichnung, keine Menge. */
const dimensions = words("mm cm millimeter zentimeter % prozent grad °c zoll er watt volt µ my");
const dimensionWords = words("breit breite lang länge hoch höhe dick dicke stark stärke tief");
const conjunctions = words("und sowie plus");
const fillers = words("wir ich brauche brauchen benötige benötigen benötigt bitte noch dazu außerdem und sowie plus dann auch bestellen bestelle");
/** Davor gehört eine Menge zur Bezeichnung („Palette mit 40 Sack“). */
const binding = words("mit à a je zu x für von ca ca. pro");
const halves = words("halbe halber halben halbes");
const times = words("x × mal");
const ones = numbers("ein:1 eins:1 eine:1 einen:1 einem:1 einer:1 zwei:2 zwo:2 drei:3 vier:4 fünf:5 sechs:6 sieben:7 acht:8 neun:9");
const teens = numbers("zehn:10 elf:11 zwölf:12 dreizehn:13 vierzehn:14 fünfzehn:15 sechzehn:16 siebzehn:17 achtzehn:18 neunzehn:19");
const tens = numbers("zwanzig:20 dreißig:30 dreissig:30 vierzig:40 fünfzig:50 sechzig:60 siebzig:70 achtzig:80 neunzig:90");

/** Wort ohne Satzzeichen am Ende, klein. */
const key = (word: string | undefined): string => (word ?? "").toLowerCase().replace(/[.,:!?]+$/, "");

function whole(text: string): number | null {
	if (!text) return null;
	const one = ones.get(text);
	if (one !== undefined) return one;
	for (const [word, factor] of [["tausend", 1000], ["hundert", 100]] as const) {
		const at = text.indexOf(word);
		if (at < 0) continue;
		const before = at === 0 ? 1 : whole(text.slice(0, at));
		const rest = text.slice(at + word.length).replace(/^und/, "");
		const after = rest ? whole(rest) : 0;
		return before === null || after === null ? null : before * factor + after;
	}
	const small = teens.get(text) ?? tens.get(text);
	if (small !== undefined) return small;
	const and = text.indexOf("und");
	const first = and > 0 ? ones.get(text.slice(0, and)) : undefined;
	const second = and > 0 ? tens.get(text.slice(and + 3)) : undefined;
	return first !== undefined && second !== undefined ? first + second : null;
}

/** „12“, „2,5“, „1.000“, „zwölf“, „fünfundzwanzig“, „anderthalb“; sonst `null`. */
export function entryNumber(word: string): number | null {
	const text = word.toLowerCase();
	if (/^\d{1,3}(\.\d{3})+(,\d{1,3})?$/.test(text)) return Number(text.replace(/\./g, "").replace(",", "."));
	if (/^\d{1,7}([.,]\d{1,3})?$/.test(text)) return Number(text.replace(",", "."));
	if (["½", "halbe", "halber", "halben"].includes(text)) return 0.5;
	if (text === "anderthalb" || text === "eineinhalb") return 1.5;
	if (text.endsWith("einhalb")) {
		const base = whole(text.slice(0, -"einhalb".length));
		return base === null ? null : base + 0.5;
	}
	return whole(text);
}

/** Menge an dieser Stelle; `null`, wenn dort keine steht oder die Zahl ein Maß ist („8 mm“, „2 x 5“). */
function quantity(list: string[], index: number): { value: number; next: number } | null {
	const word = list[index];
	if (word === undefined) return null;
	let next = index + 1;
	let value = entryNumber(word);
	if (value === null) {
		value = /.[x×]$/i.test(word) ? entryNumber(word.slice(0, -1)) : null;
		if (value === null) return null;
	} else if (value === 1 && !/^\d/.test(word) && halves.has(key(list[next]))) {
		value = 0.5;
		next++;
	} else if (times.has(key(list[next]))) {
		next++;
	}
	const following = list[next];
	if (following !== undefined) {
		if (dimensions.has(key(following)) || (next > index + 1 && /^\d/.test(following) && entryNumber(following) !== null)) return null;
		if (measures.has(key(following)) && dimensionWords.has(key(list[next + 1]))) return null;
	}
	return value >= 0.001 && value <= 1_000_000 ? { value, next } : null;
}

const unitOf = (word: string | undefined): string | null => containers.get(key(word)) ?? measures.get(key(word)) ?? null;

function isRemark(list: string[]): boolean {
	if (dimensionWords.has(key(list[0]))) return true;
	if (entryNumber(list[0]!) === null) return false;
	return list.slice(1, 3).some((w) => dimensionWords.has(key(w))) || dimensions.has(key(list[1]));
}

function sentences(list: string[]): string[][] {
	const result: string[][] = [];
	let current: string[] = [];
	list.forEach((word, index) => {
		current.push(word);
		if (word.length > 2 && word.endsWith(".") && index + 1 < list.length && (quantity(list, index + 1) || fillers.has(key(list[index + 1])))) {
			result.push(current);
			current = [];
		}
	});
	return current.length ? [...result, current] : result;
}

function pieces(text: string): string[][] {
	return text.split(/[\n\r;]/).flatMap((line) => {
		const parts: string[][] = [];
		// Komma trennt, außer zwischen zwei Ziffern („2,5“).
		for (const part of line.split(/,(?!\d)|(?<!\d),/)) {
			const list = part.split(/\s+/).filter((w) => w && !["-", "*", "•"].includes(w));
			if (!list.length) continue;
			const last = parts[parts.length - 1];
			// „Folie, 4 m breit“: der Zusatz bleibt bei der Position.
			if (last && isRemark(list)) parts[parts.length - 1] = [...last.slice(0, -1), `${last[last.length - 1]},`, ...list];
			else parts.push(list);
		}
		return parts.flatMap(sentences);
	});
}

/** Vor dem „und“ steht schon eine ganze Position mit der Menge am Ende. */
function endsWithQuantity(list: string[], start: number, end: number): boolean {
	return end - start > 2 && !quantity(list, start) && containers.has(key(list[end - 1])) && quantity(list, end - 2)?.next === end - 1;
}

function startsNewGroup(list: string[], start: number, index: number): boolean {
	const found = quantity(list, index);
	const before = list[index - 1]!;
	if (!found || binding.has(key(before)) || entryNumber(before) !== null || halves.has(key(before)) || !containers.has(key(list[found.next]))) return false;
	const following = found.next + 1;
	if (following >= list.length || conjunctions.has(key(list[following]))) return false;
	const first = quantity(list, start);
	if (!first) return !quantity(list, following);
	return first.next + (unitOf(list[first.next]) ? 1 : 0) < index;
}

function groups(list: string[]): string[][] {
	const result: string[][] = [];
	let start = 0;
	while (start < list.length && fillers.has(key(list[start]))) start++;
	for (let index = start + 1; index < list.length; index++) {
		if (conjunctions.has(key(list[index])) && (quantity(list, index + 1) || endsWithQuantity(list, start, index))) {
			result.push(list.slice(start, index));
			start = index + 1;
			index = start;
		} else if (startsNewGroup(list, start, index)) {
			result.push(list.slice(start, index));
			start = index;
		}
	}
	if (start < list.length) result.push(list.slice(start));
	return result;
}

function title(list: string[]): string | null {
	const text = list.join(" ").replace(/^[\s.,:;!?]+|[\s.,:;!?]+$/g, "");
	return /[\p{L}\p{N}]/u.test(text) ? (text.charAt(0).toUpperCase() + text.slice(1)).slice(0, 300) : null;
}

function entry(list: string[]): MaterialEntry | null {
	if (!list.length) return null;
	const leading = quantity(list, 0);
	if (leading) {
		const unit = unitOf(list[leading.next]);
		const name = title(list.slice(leading.next + (unit ? 1 : 0)));
		if (name) return { quantity: leading.value, unit, name };
		const only = title(list.slice(leading.next));
		return only ? { quantity: leading.value, unit: null, name: only } : null;
	}
	for (let index = 1; index < list.length; index++) {
		const found = quantity(list, index);
		if (!found || found.next !== list.length - 1 || binding.has(key(list[index - 1]))) continue;
		const unit = containers.get(key(list[found.next]));
		const name = title(list.slice(0, index));
		if (unit && name) return { quantity: found.value, unit, name };
	}
	// „Sack Zement“: eine Einheit ohne Zahl ist einer davon.
	const unit = list.length > 1 && /^\p{Lu}/u.test(list[1]!) ? containers.get(key(list[0])) : undefined;
	const rest = unit ? title(list.slice(1)) : null;
	if (unit && rest) return { quantity: 1, unit, name: rest };
	const name = title(list);
	return name ? { quantity: 1, unit: null, name } : null;
}

export function parseEntries(text: string): MaterialEntry[] {
	return pieces(text).flatMap(groups).map(entry).filter((e): e is MaterialEntry => e !== null);
}

/** Gruppe beim Anfordern (Reiter über dem Textfeld, Werteliste „Materialgruppen“). */
export interface MaterialGroup {
	key: string;
	label: string;
}

export const defaultGroups: MaterialGroup[] = [
	{ key: "sand", label: "Sand" }, { key: "cement", label: "Zement" }, { key: "insulation", label: "Dämmung" }, { key: "other", label: "Sonstiges" },
];

/** Übliche Einheit, wenn keine genannt ist. */
const groupUnits: Record<string, string> = { sand: "t", cement: "Sack", insulation: "m²" };
const placeholders: Record<string, string> = { sand: "z. B. 5 t 0/8", cement: "z. B. 20 Sack", insulation: "z. B. 120 m² EPS 40 mm" };

/** Ohne feste Gruppe: freier Text. */
export const isFreeGroup = (group: MaterialGroup | null | undefined): boolean => !group || group.key === "other";

export const groupPlaceholder = (group: MaterialGroup | null | undefined): string => (group && placeholders[group.key])
	|| (isFreeGroup(group) ? "z. B. 10 Rollen Randdämmstreifen" : "Menge und Sorte");

const names = (text: string, group: MaterialGroup): boolean => text.toLowerCase().includes(group.label.toLowerCase().replace(/ung$/, ""));

/**
 * Freitext zur gewählten Gruppe (gleiche Regeln wie MaterialEntryParser in den Apps): „5 t 0/8“ unter Sand ergibt 5 t „Sand 0/8“, „20“ unter
 * Zement 20 Sack „Zement“. Nennt der Text schon eine Gruppe, bleiben die Bezeichnungen, wie sie sind; ohne Gruppe bzw. unter „Sonstiges“ auch.
 */
export function groupEntries(text: string, group: MaterialGroup | null | undefined, groups: MaterialGroup[] = defaultGroups): MaterialEntry[] {
	if (!group || isFreeGroup(group)) return parseEntries(text);
	const unit = groupUnits[group.key] ?? null;
	const plain = text.trim();
	if (!plain) return [{ quantity: 1, unit, name: group.label }];
	const amount = entryNumber(plain);
	if (amount !== null && amount > 0) return [{ quantity: amount, unit, name: group.label }];
	const read = parseEntries(text).map((e): MaterialEntry => {
		if (e.unit) return e;
		const only = unitOf(e.name);
		if (only) return { quantity: e.quantity, unit: only, name: group.label };
		// „0/8 5 t“: lose Ware mit der Menge am Ende.
		const list = e.name.split(" ");
		const last = unitOf(list[list.length - 1]);
		const value = list.length > 2 ? entryNumber(list[list.length - 2]!) : null;
		return e.quantity === 1 && value !== null && value > 0 && last && ["t", "m²", "m³"].includes(last)
			? { quantity: value, unit: last, name: list.slice(0, -2).join(" ") } : e;
	});
	const named = read.some((e) => groups.some((g) => !isFreeGroup(g) && names(e.name, g)));
	return read.map((e) => {
		const own = !named || names(e.name, group);
		return { quantity: e.quantity, unit: e.unit ?? (own ? unit : null), name: !named && e.name !== group.label ? `${group.label} ${e.name}`.slice(0, 300) : e.name };
	});
}

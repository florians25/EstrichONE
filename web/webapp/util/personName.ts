/**
 * Kurzform von Personennamen für enge Stellen (Cockpit, Plantafel, Kalender, Listen): „Florian Scheibel“ wird „F. Scheibel“.
 * Gleiche Regel wie auf dem Server (PersonName.cs) und in den Apps (PersonName.swift, PersonName.kt). Bleiben zwei Personen in der
 * Kurzform gleich (Max und Maria Huber), steht bei beiden der volle Name. Protokolle, Unterschriften, Personal und Profil zeigen
 * immer den vollen Namen; als Kurzinfo bzw. für Vorleseprogramme bleibt er auch an den engen Stellen.
 */

/** Namenszusätze, die zum Nachnamen gehören („Anna von der Heide“ wird „A. von der Heide“). */
const particles = new Set(["von", "vom", "van", "der", "den", "de", "del", "della", "di", "da", "dos", "du", "la", "le", "zu", "zum", "zur", "ten", "ter", "el", "al", "bin"]);

/** Titel vor dem Namen entfallen in der Kurzform. */
const titles = new Set(["dr.", "prof.", "dipl.-ing.", "ing.", "herr", "frau"]);

/** Geschütztes Leerzeichen: Initiale und Nachname stehen immer in einer Zeile. */
const gap = "\u00a0";

const squash = (name: string) => name.trim().replace(/\s+/g, " ");

/** Name in Einzelteilen: Wörter ohne Titel in der Reihenfolge Vorname, Nachname; `start` ist der Beginn des Nachnamens. */
function split(name: string): { words: string[]; start: number; note: string } {
	// Zusätze in Klammern bleiben stehen: „Max Huber (Leitung)“.
	const [, core = name, note = ""] = /^(.*?)((?:\s*\([^)]*\))*)$/.exec(name) ?? [];
	const comma = core.split(",").map((p) => p.trim());
	const ordered = comma.length === 2 && comma[0] && comma[1] ? `${comma[1]} ${comma[0]}` : core;
	const words = ordered.split(" ").filter(Boolean);
	while (words.length > 1 && titles.has(words[0].toLowerCase())) words.shift();
	let start = Math.max(words.length - 1, 0);
	while (start > 1 && particles.has(words[start - 1].toLowerCase())) start--;
	return { words, start, note };
}

function abbreviate(name: string): string {
	const { words, start, note } = split(name);
	if (words.length < 2) return name;
	// Der erste Name zählt; Doppelnamen mit Bindestrich behalten beide Anfangsbuchstaben.
	const initial = words[0].split("-").filter(Boolean).map((p) => `${[...p][0].toLocaleUpperCase("de")}.`).join("-");
	return initial ? `${initial}${gap}${words.slice(start).join(gap)}${note}` : name;
}

/** Rechtsformen und „&“: Der Name gehört zu einer Firma, auch wenn der Kunde als Person geführt wird. */
const companyName = /&|(^|[\s.])(gmbh|mbh|ag|kg|kgaa|ohg|ug|gbr|se|e\.\s?k\.?|ek|e\.\s?v\.?|ev|eg)(?=$|[\s,.)])/i;

/** Nachname einer Person („Anna von der Heide“ wird „von der Heide“); Firmen behalten ihren Namen. */
export function surname(name: string | null | undefined, isCompany = false): string {
	const full = squash(name ?? "");
	if (isCompany || companyName.test(full)) return full;
	const { words, start } = split(full);
	return words.slice(start).join(" ");
}

let known: string[] = [];
let ambiguous = new Set<string>();

function duplicates(names: Iterable<string>): Set<string> {
	const owners = new Map<string, Set<string>>();
	for (const raw of names) {
		const name = squash(raw);
		const short = abbreviate(name).toLocaleLowerCase("de");
		owners.set(short, (owners.get(short) ?? new Set()).add(name.toLocaleLowerCase("de")));
	}
	return new Set([...owners].filter(([, full]) => full.size > 1).map(([short]) => short));
}

/** Alle Personen des Betriebs bekannt machen (aus dem Verzeichnis), damit gleiche Kurzformen erkannt werden. */
export function registerPersonNames(names: string[]): void {
	known = names;
	ambiguous = duplicates(known);
}

/** „F. Scheibel“; einzelne Wörter und schon gekürzte Namen bleiben unverändert, mehrdeutige Namen stehen voll. */
export function shortPersonName(name: string | null | undefined): string {
	const full = squash(name ?? "");
	const short = abbreviate(full);
	return ambiguous.has(short.toLocaleLowerCase("de")) ? full : short;
}

/** Mehrere Personen in Kurzform; gleiche Kurzformen innerhalb der Liste werden ausgeschrieben. */
export function shortPersonNames(names: string[]): string[] {
	const same = duplicates(names);
	return names.map((n) => same.has(abbreviate(squash(n)).toLocaleLowerCase("de")) ? squash(n) : shortPersonName(n));
}

/** Aufzählung in Kurzform: „M. Huber, L. Brandl“. */
export const shortPeople = (people: { name: string }[]): string => shortPersonNames(people.map((p) => p.name)).join(", ");

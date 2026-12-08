/**
 * Geschosse zur Auswahl (wie FloorChoice auf iOS und Floors auf Android): zuerst die Geschosse der Bauakte (Kennwert
 * „Geschosse“, z. B. „KG, EG, OG“ oder „EG bis 3. OG“, und die Geschosse der Räume), dahinter die übliche Liste. Sortiert
 * in der Reihenfolge des Baus. Getippt wird ein Geschoss nur im Ausnahmefall („Weitere …“); freie Werte bleiben erhalten.
 */
export const standardFloors = ["KG", "EG", "OG", "1. OG", "2. OG", "3. OG", "DG", "Spitzboden", "Tiefgarage", "Garage", "Außenbereich"];

const aliases: Record<string, string> = {
	KELLER: "KG", KELLERGESCHOSS: "KG", ERDGESCHOSS: "EG", OBERGESCHOSS: "OG", DACHGESCHOSS: "DG", UNTERGESCHOSS: "UG",
	TG: "Tiefgarage", AUSSEN: "Außenbereich",
};
const upper = /^(\d{1,2})\.?OG$/;
const ladderTop = 9;

/** Vergleichsschlüssel: groß, ohne Leerzeichen („1. og“ und „1.OG“ sind gleich). */
export function floorKey(floor: string | null | undefined): string {
	return (floor ?? "").replace(/\s+/g, "").toUpperCase().replace(/ß/g, "SS");
}

/** Einheitliche Schreibweise („eg“ → „EG“, „1.og“ → „1. OG“); Unbekanntes bleibt, nur getrimmt. */
export function normalizeFloor(floor: string | null | undefined): string | null {
	const text = (floor ?? "").trim().replace(/\s+/g, " ");
	if (!text) return null;
	const k = floorKey(text);
	const known = standardFloors.find((f) => floorKey(f) === k);
	if (known) return known;
	if (k === "UG") return "UG";
	if (aliases[k]) return aliases[k];
	const m = upper.exec(k);
	if (m) return `${Number(m[1])}. OG`;
	return text;
}

/** Rang in der Reihenfolge des Baus; ohne Angabe ganz hinten. */
export function floorRank(floor: string | null | undefined): number {
	const k = floorKey(normalizeFloor(floor));
	if (!k) return 1000;
	switch (k) {
		case "TIEFGARAGE": return -10;
		case "KG": case "UG": return 0;
		case "EG": return 10;
		// Garage (ebenerdig, oft Anbau): nach dem Erdgeschoss, vor den Obergeschossen.
		case "GARAGE": return 15;
		case "OG": return 20;
		case "DG": return 80;
		case "SPITZBODEN": return 90;
		case "AUSSENBEREICH": return 95;
	}
	const m = upper.exec(k);
	return m ? 11 + 10 * Math.min(Number(m[1]), 6) : 500;
}

function step(floor: string): number | null {
	const k = floorKey(floor);
	if (k === "KG" || k === "UG") return 0;
	if (k === "EG") return 1;
	if (k === "OG") return 2;
	if (k === "DG") return ladderTop + 2;
	if (k === "SPITZBODEN") return ladderTop + 3;
	const m = upper.exec(k);
	const n = m ? Number(m[1]) : 0;
	return n >= 1 && n <= ladderTop ? n + 1 : null;
}

function ofStep(s: number): string {
	if (s === 0) return "KG";
	if (s === 1) return "EG";
	if (s === ladderTop + 2) return "DG";
	if (s === ladderTop + 3) return "Spitzboden";
	return `${s - 1}. OG`;
}

function unique(floors: string[]): string[] {
	const seen = new Set<string>();
	return floors.filter((f) => !seen.has(floorKey(f)) && !!seen.add(floorKey(f)));
}

const sorted = (floors: string[]) => floors.map((f, i) => ({ f, i })).sort((a, b) => floorRank(a.f) - floorRank(b.f) || a.i - b.i).map((x) => x.f);

/** Geschosse aus dem Kennwert („KG, EG, OG“, „EG bis 3. OG“, „EG/OG“), ohne Doppelte. */
export function parseFloors(text: string | null | undefined): string[] {
	const out: string[] = [];
	for (const part of (text ?? "").split(/[,;/+&\n]|\s+und\s+/)) {
		const range = part.split(/\s+bis\s+/);
		if (range.length === 2) {
			const fromText = normalizeFloor(range[0]);
			const toText = normalizeFloor(range[1]);
			const from = fromText ? step(fromText) : null;
			const to = toText ? step(toText) : null;
			if (from !== null && to !== null && from <= to) {
				for (let s = from; s <= to; s++) out.push(ofStep(s));
				continue;
			}
		}
		const f = normalizeFloor(part);
		if (f) out.push(f);
	}
	return unique(out);
}

/** Vollständige Auswahl: Geschosse der Bauakte (mit aktuellem Wert) zuerst, dahinter die übrigen üblichen. */
export function floorChoices(planned: string | null | undefined, roomFloors: (string | null | undefined)[], current?: string | null): string[] {
	const own = sorted(unique([...parseFloors(planned), ...roomFloors.map(normalizeFloor).filter((f): f is string => !!f),
		...(normalizeFloor(current) ? [normalizeFloor(current)!] : [])]));
	const keys = new Set(own.map(floorKey));
	return [...own, ...standardFloors.filter((f) => !keys.has(floorKey(f)))];
}

/** Mehrfachauswahl als Text „KG, EG, OG“ (sortiert); leer: null. */
export function joinFloors(floors: string[]): string | null {
	return sorted(unique(floors.map(normalizeFloor).filter((f): f is string => !!f))).join(", ") || null;
}

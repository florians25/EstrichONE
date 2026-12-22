/**
 * Zuletzt geöffnete Bauakten für die Suche oben. Gemerkt werden nur die Kennungen, keine Kundendaten; Titel und Ort kommen beim
 * Anzeigen vom Server (und damit nur, solange die Rechte bestehen). Beim Abmelden wird die Liste gelöscht.
 */
const KEY = "estrichone.recentAkten";
export const RECENT_LIMIT = 6;

interface Stored { user: string; ids: string[] }

export function withRecent(ids: readonly string[], id: string): string[] {
	return [id, ...ids.filter((x) => x !== id)].slice(0, RECENT_LIMIT);
}

function read(user: string): string[] {
	try {
		const stored = JSON.parse(localStorage.getItem(KEY) ?? "null") as Stored | null;
		return stored?.user === user && Array.isArray(stored.ids) ? stored.ids.filter((x) => typeof x === "string") : [];
	} catch {
		return [];
	}
}

export const recentAkten = {
	list: (user: string | undefined): string[] => (user ? read(user) : []),
	add(user: string | undefined, id: string): void {
		if (!user) return;
		try {
			localStorage.setItem(KEY, JSON.stringify({ user, ids: withRecent(read(user), id) } satisfies Stored));
		} catch { /* Speicher gesperrt: dann ohne Liste. */ }
	},
	clear(): void {
		try {
			localStorage.removeItem(KEY);
		} catch { /* nichts gemerkt */ }
	},
};

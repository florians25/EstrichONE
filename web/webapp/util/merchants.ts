/** „Bestellt bei“: Händler als freier Text. Vorschläge sind zuletzt eingetragene Händler und die Lieferanten aus den Stammdaten. */
import { get } from "./api";
import { session } from "./session";

let loaded: Promise<string[]> | null = null;

export function merchants(): Promise<string[]> {
	if (!session.has("materials.manage")) return Promise.resolve([]);
	loaded ??= get<string[]>("material-requests/merchants").catch(() => {
		loaded = null;
		return [];
	});
	return loaded;
}

/** Eben eingetragenen Händler in allen Feldern gleich wieder vorschlagen. */
export async function rememberMerchant(name: string): Promise<string[]> {
	const list = await merchants();
	const text = name.trim();
	if (!text) return list;
	const next = [text, ...list.filter((m) => m.toLowerCase() !== text.toLowerCase())];
	loaded = Promise.resolve(next);
	return next;
}

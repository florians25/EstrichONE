/** Wer ist gerade online, wer war wann zuletzt da (Benutzerverwaltung). Ohne UI5-Abhängigkeit, in Vitest geprüft. */
import type { UserListItem } from "./models";

type Activity = Pick<UserListItem, "isActive" | "isOnline" | "lastSeenAt" | "lastLoginAt" | "lastClient">;

const CLIENTS: Record<string, string> = { web: "Browser", desktop: "Windows-Programm", ios: "iPhone oder iPad", android: "Android" };

/** Letzter Zeitpunkt; ältere Server kennen nur die letzte Anmeldung. */
export const lastSeen = (u: Activity): string | null => u.lastSeenAt ?? u.lastLoginAt ?? null;

/** „Jetzt online“, „vor 12 Minuten“, „heute, 08:14 Uhr“, „gestern, 16:02 Uhr“, „12.03.2026, 09:30 Uhr“ oder „Noch nie“. */
export function lastSeenText(u: Activity, now: Date = new Date()): string {
	if (u.isOnline) return "Jetzt online";
	const value = lastSeen(u);
	if (!value) return "Noch nie";
	const at = new Date(value);
	const minutes = Math.max(1, Math.round((now.getTime() - at.getTime()) / 60_000));
	if (minutes < 60) return minutes === 1 ? "vor 1 Minute" : `vor ${minutes} Minuten`;
	const time = at.toLocaleTimeString("de-DE", { hour: "2-digit", minute: "2-digit" });
	if (at.toDateString() === now.toDateString()) return `heute, ${time} Uhr`;
	if (at.toDateString() === new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1).toDateString()) return `gestern, ${time} Uhr`;
	return `${at.toLocaleDateString("de-DE", { day: "2-digit", month: "2-digit", year: "numeric" })}, ${time} Uhr`;
}

/** Womit zuletzt gearbeitet wurde, leer bei unbekanntem Programm. */
export const clientText = (u: Activity): string => CLIENTS[u.lastClient ?? ""] ?? "";

/** „3 gerade online“ für die Kopfzeile. */
export const onlineSummary = (users: Activity[]): string => `${users.filter((u) => u.isOnline).length} gerade online`;

/**
 * Kontosperren in der Benutzerverwaltung (ohne UI5-Abhängigkeit, in Vitest geprüft). Zwei Fälle getrennt halten:
 * Die automatische Sperre nach zu vielen Fehlversuchen endet von selbst oder per „Entsperren“; ein deaktiviertes
 * Konto bleibt aus, bis jemand es mit „Aktivieren“ wieder einschaltet.
 */
export type UserState = "active" | "locked" | "inactive";

export interface LockInfo {
	isActive: boolean;
	lockedUntil?: string | null;
	lockReason?: string | null;
	failedLoginCount?: number;
}

/** Automatisch gesperrt (Sperrzeit noch nicht abgelaufen). */
export function isLocked(u: LockInfo, now: Date = new Date()): boolean {
	return !!u.lockedUntil && new Date(u.lockedUntil).getTime() > now.getTime();
}

/** Status für Filter und Anzeige; ein deaktiviertes Konto zählt als deaktiviert, auch wenn es zusätzlich gesperrt ist. */
export function userState(u: LockInfo, now: Date = new Date()): UserState {
	if (!u.isActive) return "inactive";
	return isLocked(u, now) ? "locked" : "active";
}

/**
 * Kurz, damit die Spalte nicht abschneidet: „Gesperrt bis 14:35 Uhr“ am selben Tag, „Gesperrt bis morgen, 00:03 Uhr“ am Folgetag
 * (Sperre kurz vor Mitternacht), sonst „Gesperrt bis 09.12., 00:03 Uhr“ (Jahr nur, wenn es abweicht).
 */
export function lockedUntilText(lockedUntil: string, now: Date = new Date()): string {
	const until = new Date(lockedUntil);
	const time = until.toLocaleTimeString("de-DE", { hour: "2-digit", minute: "2-digit" });
	if (until.toDateString() === now.toDateString()) return `Gesperrt bis ${time} Uhr`;
	const tomorrow = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1);
	if (until.toDateString() === tomorrow.toDateString()) return `Gesperrt bis morgen, ${time} Uhr`;
	const date = until.toLocaleDateString("de-DE", until.getFullYear() === now.getFullYear()
		? { day: "2-digit", month: "2-digit" } : { day: "2-digit", month: "2-digit", year: "numeric" });
	return `Gesperrt bis ${date}, ${time} Uhr`;
}

/** Grund der Sperre für Tooltip und Detail. */
export function lockReasonText(u: LockInfo): string {
	return u.lockReason || "Zu viele Fehlversuche bei der Anmeldung";
}

/** Hinweis für die Statuszeile, leer ohne gesperrte Benutzer. */
export function lockedSummary(count: number): string {
	if (count <= 0) return "";
	return count === 1 ? "1 Benutzer nach zu vielen Fehlversuchen gesperrt" : `${count} Benutzer nach zu vielen Fehlversuchen gesperrt`;
}

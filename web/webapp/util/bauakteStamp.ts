/**
 * „Angelegt am 18.12.2026 um 09:41 von A. Admin“ und „Zuletzt geändert am … von …“ für den Kopf der Bauakte.
 * Unbekannter Anlegender (ältere Bauakten) bzw. Änderungen ohne Benutzer: ohne „von“. Der Kopf zeigt jede Angabe einzeilig
 * (gekürzt, wenn der Platz fehlt); der Tooltip trägt den vollen Namen und dazu die relative Angabe in Klammern.
 */

import { shortPersonName } from './personName';

export interface StampSource {
	createdAt: string;
	updatedAt?: string | null;
	createdByUserId?: string | null;
	createdByName?: string | null;
	updatedByUserId?: string | null;
	updatedByName?: string | null;
}

export interface BauakteStamp {
	createdText: string;
	createdTooltip: string;
	/** Leer, solange seit der Anlage nichts geändert wurde. */
	updatedText: string;
	updatedTooltip: string;
}

/** „18.12.2026 um 09:41“. */
export function stampMoment(iso: string, timeZone?: string): string {
	const at = new Date(iso);
	const day = new Intl.DateTimeFormat("de-DE", { day: "2-digit", month: "2-digit", year: "numeric", timeZone }).format(at);
	const time = new Intl.DateTimeFormat("de-DE", { hour: "2-digit", minute: "2-digit", timeZone }).format(at);
	return `${day} um ${time}`;
}

/** „gerade eben“, „vor 5 Minuten“, „vor 3 Stunden“, „gestern“, „vor 2 Tagen“, „vor 4 Monaten“. */
export function stampAge(iso: string, now: Date = new Date()): string {
	const minutes = Math.max(0, Math.round((now.getTime() - new Date(iso).getTime()) / 60_000));
	if (minutes < 1) return "gerade eben";
	if (minutes < 60) return minutes === 1 ? "vor 1 Minute" : `vor ${minutes} Minuten`;
	const hours = Math.round(minutes / 60);
	if (hours < 24) return hours === 1 ? "vor 1 Stunde" : `vor ${hours} Stunden`;
	const days = Math.round(hours / 24);
	if (days === 1) return "gestern";
	if (days < 60) return `vor ${days} Tagen`;
	const months = Math.round(days / 30);
	return months < 24 ? `vor ${months} Monaten` : `vor ${Math.round(days / 365)} Jahren`;
}

const known = (name: string | null | undefined) => {
	const trimmed = name?.trim();
	return trimmed && trimmed !== "–" ? trimmed : null;
};

/** Texte für Anlage und letzte Änderung; Namen kommen vom Server, sonst aus der Personenliste (`nameOf`). */
export function bauakteStamp(b: StampSource, nameOf: (userId: string | null | undefined) => string | null | undefined,
	now: Date = new Date(), timeZone?: string): BauakteStamp {
	const line = (prefix: string, iso: string, name: string | null, short: boolean) =>
		`${prefix} am ${stampMoment(iso, timeZone)}${name ? ` von ${short ? shortPersonName(name) : name}` : ""}`;
	const creator = known(b.createdByName) ?? known(nameOf(b.createdByUserId));
	const changed = !!b.updatedAt && Math.abs(new Date(b.updatedAt).getTime() - new Date(b.createdAt).getTime()) >= 60_000;
	const editor = changed ? known(b.updatedByName) ?? (b.updatedByUserId ? known(nameOf(b.updatedByUserId)) : null) : null;
	return {
		createdText: line("Angelegt", b.createdAt, creator, true),
		createdTooltip: `${line("Angelegt", b.createdAt, creator, false)} (${stampAge(b.createdAt, now)})`,
		updatedText: changed ? line("Zuletzt geändert", b.updatedAt!, editor, true) : "",
		updatedTooltip: changed ? `${line("Zuletzt geändert", b.updatedAt!, editor, false)} (${stampAge(b.updatedAt!, now)})` : "",
	};
}

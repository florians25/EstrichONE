import type { Problem } from "./api";
import { contactView } from "./contactView";
import { dateTime } from "./format";

/** Sperre des Kundenportals (System, Hinweise & Wartung). */
export interface PortalClosure {
	message: string | null; startsAt: string; endsAt: string | null; isMaintenance: boolean; title?: string;
	forms: boolean; inquiries: boolean; approvals: boolean; subcontractors: boolean;
}

/** Seite für Kunden und Subunternehmer, solange das Portal gesperrt ist. */
export interface ClosedView { page: boolean; title: string; text: string; until: string; contact: Record<string, string | boolean> }

export function closedView(problem: Problem | undefined): ClosedView {
	return {
		page: true, title: problem?.title || "Vorübergehend geschlossen",
		text: problem?.detail || "Diese Seite ist vorübergehend nicht verfügbar. Bitte nehmen Sie in dieser Zeit direkt Kontakt mit uns auf.",
		until: problem?.endsAt ? `Voraussichtlich wieder verfügbar ab ${dateTime(problem.endsAt)} Uhr` : "", contact: contactView(problem?.contact),
	};
}

export const closureScopes = [
	{ key: "forms", text: "Webformulare" }, { key: "inquiries", text: "Kundenportal" }, { key: "approvals", text: "Freigabelinks" },
	{ key: "subcontractors", text: "Subunternehmerportal" },
] as const;

/** Stand der Sperre für die Verwaltung. */
export function closureState(c: PortalClosure | null | undefined, now: number): { has: boolean; running: boolean; text: string; state: string; detail: string } {
	const has = !!c && (!c.endsAt || new Date(c.endsAt).getTime() > now);
	const running = has && new Date(c!.startsAt).getTime() <= now;
	const areas = c ? closureScopes.filter((s) => c[s.key]).map((s) => s.text).join(", ") : "";
	return {
		has, running, text: running ? "Gesperrt" : has ? "Sperre geplant" : "Geöffnet", state: running ? "Error" : has ? "Warning" : "Success",
		detail: has ? `${dateTime(c!.startsAt)} bis ${c!.endsAt ? dateTime(c!.endsAt) : "auf Weiteres"}. Bereiche: ${areas}.${c!.message ? ` ${c!.message}` : ""}` : "",
	};
}

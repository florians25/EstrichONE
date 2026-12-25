/** Kundenportal mit Anmeldung: Typen der API und Texte für das Büro. Ohne UI5-Abhängigkeit (mit Vitest geprüft). */
import { dateTime } from "./format";

export interface CustomerAccount {
	id: string;
	name: string;
	email: string;
	isActive: boolean;
	hasPassword: boolean;
	lastLoginAt: string | null;
	linkExpiresAt: string | null;
	lockedUntil: string | null;
	mailUpdates: boolean;
}

export interface CustomerPortalSite { bauakteId: string; number: string | null; title: string; files: number; appointments: number; unread: number }
export interface CustomerPortalOverview { url: string; accounts: CustomerAccount[]; sites: CustomerPortalSite[] }
export interface CustomerInvite { account: CustomerAccount; link: string | null; message: string }
export interface CustomerAppointment { date: string; endDate: string | null; startTime: string | null; endTime: string | null; title: string; note: string | null }
export interface CustomerShareFile { id: string; name: string; kind: string; category: string | null; createdAt: string; hasPreview: boolean; shared: boolean }
export interface CustomerMessage { id: string; fromOffice: boolean; authorName: string; text: string; fileIds: string[]; createdAt: string; readAt: string | null }

/** Neuigkeit, wie der Kunde sie im Portal liest. */
export interface CustomerUpdate { kind: string; title: string; detail: string | null; createdAt: string; mailed: boolean }

export interface CustomerShare {
	bauakteId: string;
	customerId: string | null;
	customerName: string | null;
	accounts: number;
	activeAccounts: number;
	shared: boolean;
	info: string | null;
	allowMessages: boolean;
	appointments: CustomerAppointment[];
	files: CustomerShareFile[];
	messages: CustomerMessage[];
	version: number;
	url: string;
	mailUpdates: boolean;
	news: CustomerUpdate[];
}

export interface CustomerShareResult { share: CustomerShare; mailInfo: string | null }

export interface StateText { text: string; state: "Success" | "Warning" | "Error" | "None" | "Information" }

/** Stand eines Zugangs mit ergänzendem Satz. */
export function accountState(a: CustomerAccount): StateText & { detail: string } {
	if (!a.isActive) return { text: "Gesperrt", state: "Error", detail: "Der Kunde kann sich nicht anmelden." };
	if (a.lockedUntil) return { text: "Vorübergehend gesperrt", state: "Warning", detail: `Zu viele Fehlversuche, wieder frei ab ${dateTime(a.lockedUntil)} Uhr` };
	if (a.hasPassword) return { text: "Aktiv", state: "Success", detail: [a.lastLoginAt ? `Zuletzt angemeldet ${dateTime(a.lastLoginAt)} Uhr` : "Noch nicht angemeldet", a.mailUpdates ? "" : "E-Mails über Neues abbestellt"].filter(Boolean).join(", ") };
	return a.linkExpiresAt
		? { text: "Eingeladen", state: "Information", detail: `Link gültig bis ${dateTime(a.linkExpiresAt)} Uhr` }
		: { text: "Einladung abgelaufen", state: "Warning", detail: "Bitte erneut einladen." };
}

const count = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** Umfang einer Freigabe in einem Satz. */
export function siteSummary(files: number, appointments: number, unread = 0): string {
	return [count(files, "Datei", "Dateien"), count(appointments, "Termin", "Termine"), unread ? count(unread, "ungelesene Nachricht", "ungelesene Nachrichten") : ""].filter(Boolean).join(", ");
}

/** Was vor oder nach der Freigabe noch fehlt, damit der Kunde etwas sieht; leer, wenn alles eingerichtet ist. */
export function shareHint(s: Pick<CustomerShare, "customerId" | "accounts" | "activeAccounts">): string {
	if (!s.customerId) return "Diese Bauakte hat noch keinen Kunden. Bitte zuerst einen Kunden zuordnen.";
	if (!s.accounts) return "Der Kunde hat noch keinen Zugang zum Kundenportal.";
	return s.activeAccounts ? "" : "Der Kunde hat seinen Zugang noch nicht eingerichtet oder er ist gesperrt.";
}

/** Zeile unter einer Neuigkeit: wann und ob der Kunde eine E-Mail erhalten hat. */
export function newsLine(n: Pick<CustomerUpdate, "createdAt" | "mailed">): string {
	return `${dateTime(n.createdAt)} Uhr, ${n.mailed ? "per E-Mail gesendet" : "nur im Portal"}`;
}

export function sortAppointments(items: CustomerAppointment[]): CustomerAppointment[] {
	return [...items].sort((a, b) => `${a.date}${a.startTime ?? ""}`.localeCompare(`${b.date}${b.startTime ?? ""}`));
}

/** Dateien für die Auswahl: Dokumente und Fotos getrennt, neueste zuerst, gefiltert nach dem Namen. */
export function filesByKind(files: CustomerShareFile[], search = ""): { title: string; files: CustomerShareFile[] }[] {
	const needle = search.trim().toLowerCase();
	const list = files.filter((f) => !needle || f.name.toLowerCase().includes(needle)).sort((a, b) => b.createdAt.localeCompare(a.createdAt));
	return [{ title: "Dokumente", files: list.filter((f) => f.kind !== "photo") }, { title: "Fotos", files: list.filter((f) => f.kind === "photo") }].filter((g) => g.files.length);
}

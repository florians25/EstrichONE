/**
 * Subunternehmerportal: Typen der API (Verwaltung und Portal) und Texte für Zeitraum, Bereiche und Termine.
 * Ohne UI5-Abhängigkeit (mit Vitest geprüft). Rechte und Freigaben prüft immer der Server.
 */
import type { CompanyContact } from "./companyContact";

export interface SubcontractorListItem {
	id: string;
	name: string;
	trade: string | null;
	email: string | null;
	phone: string | null;
	isActive: boolean;
	accounts: number;
	activeShares: number;
	unreadMessages: number;
	version: number;
	notifyByEmail?: boolean;
}

export interface SubcontractorAccount {
	userId: string;
	displayName: string;
	userName: string;
	email: string | null;
	isActive: boolean;
	lastLoginAt: string | null;
}

export interface SubcontractorAppointment {
	id: string;
	date: string;
	endDate: string | null;
	startTime: string | null;
	endTime: string | null;
	title: string;
	note: string | null;
	version?: number;
}

export interface SubcontractorShare {
	id: string;
	subcontractorId: string;
	subcontractorName: string;
	bauakteId: string;
	bauakteNumber: string | null;
	bauakteTitle: string;
	validFrom: string | null;
	validUntil: string | null;
	active: boolean;
	showPlans: boolean;
	showDocuments: boolean;
	showInfo: boolean;
	showAppointments: boolean;
	showPhotos: boolean;
	allowUpload: boolean;
	allowMessages: boolean;
	info: string | null;
	documentFileIds: string[];
	appointments: SubcontractorAppointment[];
	unreadMessages: number;
	messages: number;
	version: number;
	/** Endet in höchstens 7 Tagen: Tage bis zum letzten Tag. */
	endsInDays?: number | null;
	/** Letzter Besuch eines Zugangs der Firma im Portal. */
	lastVisitAt?: string | null;
	/** Beginnt erst später. */
	planned?: boolean;
}

export interface SubcontractorDetail {
	id: string;
	name: string;
	trade: string | null;
	email: string | null;
	phone: string | null;
	notes: string | null;
	contactId: string | null;
	supplierId: string | null;
	isActive: boolean;
	accounts: SubcontractorAccount[];
	shares: SubcontractorShare[];
	version: number;
	notifyByEmail?: boolean;
}

export interface SubcontractorAccountCreated {
	account: SubcontractorAccount;
	oneTimePassword: string;
	emailed: boolean;
	portalUrl: string;
}

export interface SubcontractorMessage {
	id: string;
	fromOffice: boolean;
	authorUserId?: string;
	authorName: string;
	text: string;
	createdAt: string;
	readAt?: string | null;
}

/** Portal: freigegebene Bereiche einer Baustelle. */
export interface PortalAreas {
	plans: boolean;
	documents: boolean;
	info: boolean;
	appointments: boolean;
	photos: boolean;
	upload: boolean;
	messages: boolean;
}

export interface PortalProfile {
	companyName: string;
	subcontractorName: string;
	trade: string | null;
	displayName: string;
	map: { tileUrl: string; attribution: string; maxZoom: number };
	hasLogo?: boolean;
	contact?: CompanyContact | null;
}

export interface PortalSite {
	id: string;
	number: string | null;
	title: string;
	street: string | null;
	postalCode: string | null;
	city: string | null;
	latitude: number | null;
	longitude: number | null;
	validFrom: string | null;
	validUntil: string | null;
	areas: PortalAreas;
	nextAppointment: SubcontractorAppointment | null;
	newFiles?: number;
	unreadMessages?: number;
	endsInDays?: number | null;
}

export interface PortalContact {
	role: string;
	name: string;
	phone: string | null;
	email: string | null;
}

export interface PortalFile {
	id: string;
	kind: "photo" | "video" | "document";
	name: string;
	contentType: string;
	sizeBytes: number;
	caption: string | null;
	folder: string | null;
	createdAt: string;
	hasPreview: boolean;
	own: boolean;
	category?: string | null;
	/** Gruppe: Ordner bzw. Dokumentart. */
	group?: string | null;
	isNew?: boolean;
}

export interface PortalSiteDetail {
	site: PortalSite;
	contacts: PortalContact[];
	siteNotes: string | null;
	info: string | null;
	appointments: SubcontractorAppointment[];
	plans: PortalFile[];
	documents: PortalFile[];
	photos: PortalFile[];
	uploads: PortalFile[];
	messages: SubcontractorMessage[];
	lastVisitAt?: string | null;
}

/** Bereiche, die eine Freigabe zeigt, in fester Reihenfolge (Anzeige und Formular). */
export const SHARE_AREAS: { key: keyof SubcontractorShare & string; label: string }[] = [
	{ key: "showPlans", label: "Pläne" },
	{ key: "showDocuments", label: "Dokumente" },
	{ key: "showInfo", label: "Infos und Hinweise" },
	{ key: "showAppointments", label: "Termine" },
	{ key: "showPhotos", label: "Fotos" },
	{ key: "allowUpload", label: "Upload" },
	{ key: "allowMessages", label: "Nachrichten" },
];

const pad = (n: number) => String(n).padStart(2, "0");

/** ISO-Tag (JJJJ-MM-TT) als TT.MM.JJJJ. */
export function day(iso: string | null | undefined): string {
	if (!iso) return "";
	const [y, m, d] = iso.slice(0, 10).split("-");
	return d && m && y ? `${d}.${m}.${y}` : iso;
}

/** Zeitraum einer Freigabe: „ab 01.12.2026“, „bis …“, „01.12.2026 bis 31.01.2027“ oder „unbefristet“. */
export function periodText(from: string | null | undefined, until: string | null | undefined): string {
	if (from && until) return `${day(from)} bis ${day(until)}`;
	if (from) return `ab ${day(from)}`;
	if (until) return `bis ${day(until)}`;
	return "unbefristet";
}

/** Freigegebene Bereiche als Text, z. B. „Pläne, Infos und Hinweise, Termine“. */
export function areasText(share: Pick<SubcontractorShare, "showPlans" | "showDocuments" | "showInfo" | "showAppointments" | "showPhotos"
	| "allowUpload" | "allowMessages" | "documentFileIds">): string {
	const parts = SHARE_AREAS.filter((a) => share[a.key as keyof typeof share] === true)
		.map((a) => a.key === "showDocuments" ? `Dokumente (${share.documentFileIds?.length ?? 0})` : a.label);
	return parts.length ? parts.join(", ") : "nur Adresse und Ansprechpartner";
}

/** Status einer Freigabe heute: aktiv, geplant (beginnt später) oder abgelaufen. */
export function shareState(share: Pick<SubcontractorShare, "validFrom" | "validUntil" | "active"> & { endsInDays?: number | null }, today = new Date()):
	{ text: string; state: "Success" | "Information" | "Warning" | "None" } {
	const iso = `${today.getFullYear()}-${pad(today.getMonth() + 1)}-${pad(today.getDate())}`;
	if (share.validFrom && share.validFrom > iso) return { text: "Geplant", state: "Information" };
	if (share.validUntil && share.validUntil < iso) return { text: "Abgelaufen", state: "None" };
	if (share.active && share.endsInDays != null) {
		return { text: share.endsInDays === 0 ? "Endet heute" : share.endsInDays === 1 ? "Endet morgen" : `Endet in ${share.endsInDays} Tagen`, state: "Warning" };
	}
	return share.active ? { text: "Aktiv", state: "Success" } : { text: "Inaktiv", state: "None" };
}

/** Termin als Text: „Mo., 07.12.2026, 07:30 bis 16:00“ bzw. mehrtägig „07.12.2026 bis 09.12.2026“. */
export function appointmentText(a: Pick<SubcontractorAppointment, "date" | "endDate" | "startTime" | "endTime">): string {
	const weekday = ["So.", "Mo.", "Di.", "Mi.", "Do.", "Fr.", "Sa."][new Date(`${a.date}T12:00:00`).getDay()] ?? "";
	const time = (t: string | null) => (t ? t.slice(0, 5) : "");
	const dates = a.endDate && a.endDate !== a.date ? `${day(a.date)} bis ${day(a.endDate)}` : `${weekday} ${day(a.date)}`.trim();
	const times = a.startTime && a.endTime ? `${time(a.startTime)} bis ${time(a.endTime)} Uhr` : a.startTime ? `ab ${time(a.startTime)} Uhr` : "";
	return times ? `${dates}, ${times}` : dates;
}

/** Adresse einer Baustelle in einer Zeile. */
export function siteAddress(s: Pick<PortalSite, "street" | "postalCode" | "city">): string {
	return [s.street, [s.postalCode, s.city].filter(Boolean).join(" ")].filter((p) => p && p.trim()).join(", ");
}

/** Adresse einer Portaldatei (Inhalt bzw. Vorschau). */
export function portalFileUrl(siteId: string, fileId: string, variant: "original" | "display" | "thumb" | "download" = "original"): string {
	const base = `/api/v1/portal/sites/${encodeURIComponent(siteId)}/files/${encodeURIComponent(fileId)}/content`;
	return variant === "original" ? base : variant === "download" ? `${base}?download=true` : `${base}?variant=${variant}`;
}

/** Dokumente einer Bauakte, die für Subunternehmer freigegeben werden dürfen (keine Belege mit Preisen). */
export function shareableDocument(category: string | null | undefined): boolean {
	return !["offer", "order", "invoice"].includes(category ?? "");
}

/** Benutzername aus der E-Mail-Adresse (Vorschlag im Formular). */
export function userNameFromEmail(email: string): string {
	return email.trim().toLowerCase();
}

/** Kennzeichen einer Baustelle (dezent, keine Kennzahlen): neue Dateien, ungelesene Antworten, Ablauf der Freigabe. */
export function siteBadges(site: Pick<PortalSite, "newFiles" | "unreadMessages" | "endsInDays">): { text: string; state: "Information" | "Warning" | "Indication05"; icon: string }[] {
	const badges: { text: string; state: "Information" | "Warning" | "Indication05"; icon: string }[] = [];
	const n = site.newFiles ?? 0;
	if (n > 0) badges.push({ text: n === 1 ? "1 neue Datei" : `${n} neue Dateien`, state: "Information", icon: "sap-icon://document" });
	const m = site.unreadMessages ?? 0;
	if (m > 0) badges.push({ text: m === 1 ? "1 neue Antwort" : `${m} neue Antworten`, state: "Indication05", icon: "sap-icon://post" });
	if (site.endsInDays != null) {
		badges.push({ text: site.endsInDays === 0 ? "Freigabe endet heute" : site.endsInDays === 1 ? "Freigabe endet morgen"
			: `Freigabe endet in ${site.endsInDays} Tagen`, state: "Warning", icon: "sap-icon://lateness" });
	}
	return badges;
}

/** Begrüßung nach Tageszeit. */
export function greeting(name: string, now = new Date()): string {
	const h = now.getHours();
	const part = h < 11 ? "Guten Morgen" : h < 18 ? "Guten Tag" : "Guten Abend";
	return `${part}, ${name}`;
}

/** Dateien nach Gruppe (Ordner bzw. Dokumentart), Gruppen alphabetisch, „Pläne“ zuerst. */
export function groupFiles<T extends Pick<PortalFile, "group" | "name">>(files: T[]): { group: string; files: T[] }[] {
	const map = new Map<string, T[]>();
	for (const f of files) {
		const key = f.group || "Sonstige Dokumente";
		map.set(key, [...(map.get(key) ?? []), f]);
	}
	return [...map.entries()].sort(([a], [b]) => (a === "Pläne" ? -1 : b === "Pläne" ? 1 : a.localeCompare(b, "de")))
		.map(([group, list]) => ({ group, files: list.sort((x, y) => x.name.localeCompare(y.name, "de")) }));
}

/** Suche in Dateien (Name, Ordner, Beschriftung), Groß- und Kleinschreibung egal. */
export function matchesFile(f: Pick<PortalFile, "name" | "group" | "caption">, query: string): boolean {
	const q = query.trim().toLowerCase();
	return !q || [f.name, f.group, f.caption].some((v) => (v ?? "").toLowerCase().includes(q));
}

/** Tagesüberschrift der Agenda: „Heute“, „Morgen“, sonst „Mo., 07.12.2026“. */
export function agendaDay(iso: string, today = new Date()): string {
	const pad2 = (n: number) => String(n).padStart(2, "0");
	const t = `${today.getFullYear()}-${pad2(today.getMonth() + 1)}-${pad2(today.getDate())}`;
	const tomorrow = new Date(today.getTime() + 86_400_000);
	const m = `${tomorrow.getFullYear()}-${pad2(tomorrow.getMonth() + 1)}-${pad2(tomorrow.getDate())}`;
	if (iso === t) return `Heute, ${day(iso)}`;
	if (iso === m) return `Morgen, ${day(iso)}`;
	const wd = ["So.", "Mo.", "Di.", "Mi.", "Do.", "Fr.", "Sa."][new Date(`${iso}T12:00:00`).getDay()];
	return `${wd} ${day(iso)}`;
}

/** Uhrzeit eines Termins: „07:30 bis 16:00 Uhr“, „ab 07:30 Uhr“ oder „ganztägig“. */
export function appointmentTime(a: Pick<SubcontractorAppointment, "startTime" | "endTime" | "endDate" | "date">): string {
	const t = (v: string | null) => (v ? v.slice(0, 5) : "");
	const span = a.endDate && a.endDate !== a.date ? ` (bis ${day(a.endDate)})` : "";
	if (a.startTime && a.endTime) return `${t(a.startTime)} bis ${t(a.endTime)} Uhr${span}`;
	if (a.startTime) return `ab ${t(a.startTime)} Uhr${span}`;
	return `ganztägig${span}`;
}

/** Zeitstempel einer Nachricht: heute nur Uhrzeit, sonst Datum und Uhrzeit. */
export function messageTime(iso: string, now = new Date()): string {
	const d = new Date(iso);
	const time = d.toLocaleTimeString("de-DE", { hour: "2-digit", minute: "2-digit" });
	return d.toDateString() === now.toDateString() ? time : `${d.toLocaleDateString("de-DE", { day: "2-digit", month: "2-digit", year: "numeric" })}, ${time}`;
}

/** Letzter Besuch im Portal für das Büro: „heute, 13:43“ bzw. „30.11.2026, 09:05“. */
export function visitText(iso: string, now = new Date()): string {
	const d = new Date(iso);
	return d.toDateString() === now.toDateString() ? `heute, ${messageTime(iso, now)}` : messageTime(iso, now);
}

/** Ablauf einer Freigabe für die Übersicht im Büro: geplant, endet bald (höchstens 7 Tage), unbefristet oder Enddatum. */
export function expiryInfo(s: Pick<SubcontractorShare, "validFrom" | "validUntil" | "endsInDays" | "planned">): { expiryText: string; expiryState: string; expiryIcon: string } {
	if (s.planned) return { expiryText: s.validFrom ? `beginnt am ${day(s.validFrom)}` : "geplant", expiryState: "Information", expiryIcon: "sap-icon://future" };
	if (s.endsInDays != null) {
		return { expiryText: s.endsInDays === 0 ? "endet heute" : s.endsInDays === 1 ? "endet morgen" : `endet in ${s.endsInDays} Tagen`,
			expiryState: "Warning", expiryIcon: "sap-icon://lateness" };
	}
	if (!s.validUntil) return { expiryText: "unbefristet", expiryState: "Success", expiryIcon: "" };
	return { expiryText: `bis ${day(s.validUntil)}`, expiryState: "Success", expiryIcon: "" };
}

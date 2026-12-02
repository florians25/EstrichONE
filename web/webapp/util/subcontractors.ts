/**
 * Subunternehmerportal: Typen der API (Verwaltung und Portal) und Texte für Zeitraum, Bereiche und Termine.
 * Ohne UI5-Abhängigkeit (mit Vitest geprüft). Rechte und Freigaben prüft immer der Server.
 */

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
export function shareState(share: Pick<SubcontractorShare, "validFrom" | "validUntil" | "active">, today = new Date()):
	{ text: string; state: "Success" | "Information" | "None" } {
	const iso = `${today.getFullYear()}-${pad(today.getMonth() + 1)}-${pad(today.getDate())}`;
	if (share.validFrom && share.validFrom > iso) return { text: "Geplant", state: "Information" };
	if (share.validUntil && share.validUntil < iso) return { text: "Abgelaufen", state: "None" };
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

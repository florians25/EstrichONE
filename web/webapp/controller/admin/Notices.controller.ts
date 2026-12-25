import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import MessageBox from "sap/m/MessageBox";
import { del, get, put } from "../../util/api";
import { dateTime } from "../../util/format";
import { openForm, type FormHandle } from "../../util/forms";
import { uuidv7 } from "../../util/ids";
import NoticeCard from "../../control/NoticeCard";
import Title from "sap/m/Title";
import VBox from "sap/m/VBox";
import Text from "sap/m/Text";
import { announcementCard, buildCards, maintenanceCard, type NoticeCard as Card } from "../../util/noticeView";
import { closureScopes, closureState, type PortalClosure } from "../../util/portalClosure";
import { cardSettings, openNoticeDetails } from "../../util/noticeDialog";

interface Announcement { id: string; title: string; text: string; severity: string; startsAt: string | null; endsAt: string | null; roleIds: string[] | null; notify: boolean }
interface Maintenance { message: string | null; startsAt: string; endsAt: string | null; adminsMayWork: boolean; lockApps?: boolean }
interface Doc { announcements: Announcement[]; maintenance: Maintenance | null; portal?: PortalClosure | null }
interface Overview { instance: Doc; console: Doc; consoleManaged: boolean; serverTime: string; portalUrl?: string | null }
interface Role { id: string; name: string }

const severities: Record<string, { text: string; state: string }> = {
	info: { text: "Info", state: "Information" }, warning: { text: "Warnung", state: "Warning" }, critical: { text: "Kritisch", state: "Error" },
};
const pad = (n: number) => String(n).padStart(2, "0");
const toLocal = (iso: string | null) => {
	if (!iso) return { date: null, time: null };
	const d = new Date(iso);
	return { date: `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`, time: `${pad(d.getHours())}:${pad(d.getMinutes())}:00` };
};
const toIso = (date: unknown, time: unknown) => (date ? new Date(`${date}T${time || "00:00:00"}`).toISOString() : null);
const period = (a: { startsAt: string | null; endsAt: string | null }) =>
	a.startsAt || a.endsAt ? `${a.startsAt ? dateTime(a.startsAt) : "sofort"} bis ${a.endsAt ? dateTime(a.endsAt) : "offen"}` : "dauerhaft";

/** System › Hinweise & Wartung: Ankündigungen und Wartungsmodus der Instanz; Hinweise der Hosting-Konsole nur lesen. @namespace estrichone.controller.admin */
export default class Notices extends BaseController {
	private data: Overview | null = null;
	private roles: Role[] = [];

	onInit(): void {
		this.local({ busy: false, announcements: [], console: [], consoleMaintenance: "", maintenance: {}, portal: {}, preview: [] as Card[], maintenancePreview: null });
	}

	onRouteMatched(): void { void this.load(); }
	onRefresh(): void { void this.load(); }

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		const [data, roles] = await Promise.all([this.run(() => get<Overview>("system/notices/admin")), this.roles.length ? Promise.resolve(this.roles) : get<Role[]>("access/roles").catch(() => [])]);
		m.setProperty("/busy", false);
		if (!data) return;
		this.data = data;
		this.roles = roles ?? [];
		const now = new Date(data.serverTime).getTime();
		const roleName = (id: string) => this.roles.find((r) => r.id === id)?.name ?? "Rolle";
		m.setProperty("/announcements", data.instance.announcements.map((a) => {
			const start = a.startsAt ? new Date(a.startsAt).getTime() : -Infinity;
			const end = a.endsAt ? new Date(a.endsAt).getTime() : Infinity;
			const status = now < start ? { statusText: "geplant", statusState: "Information" } : now >= end ? { statusText: "abgelaufen", statusState: "None" } : { statusText: "aktiv", statusState: "Success" };
			return { ...a, ...status, period: period(a), severityText: severities[a.severity]?.text ?? a.severity, severityState: severities[a.severity]?.state ?? "None",
				target: a.roleIds?.length ? a.roleIds.map(roleName).join(", ") : "alle Benutzer" };
		}));
		m.setProperty("/console", data.console.announcements.map((a) => ({ ...a, period: period(a), severityState: severities[a.severity]?.state ?? "None" })));
		const cm = data.console.maintenance;
		m.setProperty("/consoleMaintenance", cm ? `Wartung durch den Betreiber: ${period(cm)}${cm.message ? `. ${cm.message}` : ""}` : "");
		const w = data.instance.maintenance;
		const running = !!w && new Date(w.startsAt).getTime() <= now && (!w.endsAt || new Date(w.endsAt).getTime() > now);
		m.setProperty("/maintenance", {
			has: !!w && (!w.endsAt || new Date(w.endsAt).getTime() > now), running,
			text: running ? "Wartung läuft" : w && (!w.endsAt || new Date(w.endsAt).getTime() > now) ? "Wartung geplant" : "Keine Wartung",
			state: running ? "Error" : w ? "Warning" : "Success",
			detail: w ? `${period(w)}${w.message ? `, ${w.message}` : ""}${w.adminsMayWork ? ", Administratoren arbeiten weiter" : ", auch Administratoren gesperrt"}${w.lockApps === false ? ", Apps arbeiten auf dem Gerät weiter" : ", Apps gesperrt"}` : "",
		});
		const portal = closureState(data.instance.portal, now);
		m.setProperty("/portal", { ...portal, address: data.portalUrl ? `Adresse für Kunden: ${data.portalUrl}` : "Läuft unter der Adresse von EstrichONE." });
		// Vorschau: genau die Karten, die Benutzer jetzt sehen (Hinweise der Konsole und der Instanz, Wartung der Konsole hat Vorrang).
		const nowDate = new Date(now);
		const current = (a: Announcement) => (!a.startsAt || new Date(a.startsAt).getTime() <= now) && (!a.endsAt || new Date(a.endsAt).getTime() > now);
		const upcoming = (x: Maintenance | null) => !!x && (!x.endsAt || new Date(x.endsAt).getTime() > now);
		const shownMaintenance = upcoming(cm) ? { ...cm!, source: "console" } : upcoming(w) ? { ...w!, source: "instance" } : null;
		m.setProperty("/preview", buildCards([
			...data.console.announcements.filter(current).map((a) => ({ ...a, source: "console" })),
			...data.instance.announcements.filter(current).map((a) => ({ ...a, source: "instance" })),
		], shownMaintenance, nowDate));
		m.setProperty("/maintenancePreview", upcoming(w) ? maintenanceCard({ ...w!, source: "instance" }, nowDate) : null);
		const active = (m.getProperty("/announcements") as { statusText: string }[]).filter((a) => a.statusText === "aktiv").length;
		this.statusLine([
			running && { text: "Wartungsmodus aktiv: Benutzer sehen die Wartungsseite", level: "error" },
			!running && !!w && (!w.endsAt || new Date(w.endsAt).getTime() > now) && { text: `Wartung geplant: ${period(w)}`, level: "info" },
			portal.running && { text: "Kundenportal gesperrt, Büro und Apps arbeiten weiter", level: "warning" },
			portal.has && !portal.running && { text: `Sperre des Kundenportals geplant ab ${dateTime(data.instance.portal!.startsAt)}`, level: "info" },
			!!cm && { text: "Wartung durch den Betreiber angekündigt", level: "info" },
		], active ? `${active} ${active === 1 ? "Ankündigung" : "Ankündigungen"} aktiv` : "keine Wartung, keine aktive Ankündigung");
	}

	onNew(): void { void this.edit(null); }

	/** Vorschau einer Ankündigung bzw. einer Karte der Benutzer-Vorschau im Details-Dialog. */
	onPreview(e: Event): void {
		const obj = (e.getSource() as Control).getBindingContext("view")?.getObject() as (Announcement & { kind?: string }) | undefined;
		if (!obj) return;
		openNoticeDetails(obj.kind ? obj as unknown as Card : announcementCard({ ...obj, source: "instance" }, new Date(this.data?.serverTime ?? Date.now())));
	}

	onMaintenancePreview(): void {
		const card = this.model().getProperty("/maintenancePreview") as Card | null;
		if (card) openNoticeDetails(card);
	}

	onPreviewDismiss(): void {
		this.toast("Benutzer können diesen Hinweis ausblenden. Er bleibt auf der Startseite abrufbar.");
	}
	onEdit(e: Event): void { void this.edit((e.getSource() as Control).getBindingContext("view")?.getObject() as Announcement); }

	private async edit(a: Announcement | null): Promise<void> {
		const s = toLocal(a?.startsAt ?? null);
		const en = toLocal(a?.endsAt ?? null);
		const preview = new NoticeCard({ mode: "banner", showDetails: false });
		const show = (v: Record<string, unknown>) => {
			const card = announcementCard({ id: "vorschau", title: String(v.title || "Titel der Ankündigung"), text: String(v.text ?? ""),
				severity: String(v.severity || "info"), startsAt: toIso(v.startDate, v.startTime), endsAt: toIso(v.endDate, v.endTime) });
			preview.show({ ...cardSettings(card, "banner"), showDetails: false, dismissible: false });
		};
		const live = (_: unknown, form: FormHandle) =>
			show(Object.fromEntries(["title", "text", "severity", "startDate", "startTime", "endDate", "endTime"].map((k) => [k, form.get(k)])));
		show({ title: a?.title, text: a?.text, severity: a?.severity ?? "info", startDate: s.date, startTime: s.time, endDate: en.date, endTime: en.time });
		const saved = await openForm<{ sentEmails: number }>({
			title: a ? "Ankündigung bearbeiten" : "Neue Ankündigung", width: "40rem",
			extra: () => [new VBox({ renderType: "Bare", items: [
				new Title({ text: "Vorschau aus Benutzersicht", level: "H3", titleStyle: "H6" }),
				preview,
				new Text({ text: "Benutzer können Hinweise ausblenden, ausgenommen Störungen (Art „Kritisch“). Auf der Startseite bleiben alle Hinweise abrufbar." }).addStyleClass("eoMuted"),
			] }).addStyleClass("eoNoticePreview sapUiSmallMarginTop")],
			initial: { title: a?.title, text: a?.text, severity: a?.severity ?? "info", startDate: s.date, startTime: s.time, endDate: en.date, endTime: en.time,
				roleIds: a?.roleIds ?? [], notify: a?.notify ?? false, sendEmail: false },
			fields: [
				{ key: "title", label: "Titel", required: true, maxLength: 120, onChange: live },
				{ key: "text", label: "Text", type: "textarea", rows: 4, maxLength: 2000, onChange: live },
				{ key: "severity", label: "Art", type: "segmented", options: Object.entries(severities).map(([key, v]) => ({ key, text: v.text })), onChange: live },
				{ key: "sPeriod", label: "Zeitraum (leer = sofort bzw. ohne Ende)", type: "section" },
				{ key: "startDate", label: "Beginn (Tag)", type: "date", onChange: live }, { key: "startTime", label: "Beginn (Uhrzeit)", type: "time", onChange: live },
				{ key: "endDate", label: "Ende (Tag)", type: "date", onChange: live }, { key: "endTime", label: "Ende (Uhrzeit)", type: "time", onChange: live },
				{ key: "sTarget", label: "Zielgruppe und Versand", type: "section" },
				{ key: "roleIds", label: "Nur für Rollen (leer = alle)", type: "multi", options: this.roles.map((r) => ({ key: r.id, text: r.name })) },
				{ key: "notify", label: "Mitteilung in den Apps", type: "checkbox", placeholder: "In den Apps als Mitteilung hervorheben" },
				{ key: "sendEmail", label: "Nachricht an alle Benutzer", type: "checkbox", placeholder: "Zusätzlich per E-Mail an alle aktiven Benutzer (bzw. die Zielgruppe)" },
			],
			submit: (v) => put<{ sentEmails: number }>(`system/notices/admin/announcements/${a?.id ?? uuidv7()}`, {
				title: v.title, text: v.text ?? "", severity: v.severity, startsAt: toIso(v.startDate, v.startTime), endsAt: toIso(v.endDate, v.endTime),
				roleIds: (v.roleIds as string[] | null)?.length ? v.roleIds : null, notify: !!v.notify, sendEmail: !!v.sendEmail,
			}),
		});
		if (saved) {
			this.toast(saved.sentEmails ? `Ankündigung gespeichert, ${saved.sentEmails} E-Mails eingereiht` : "Ankündigung gespeichert");
			await this.load();
		}
	}

	async onDelete(e: Event): Promise<void> {
		const a = (e.getSource() as Control).getBindingContext("view")?.getObject() as Announcement;
		if (!(await this.confirm(`„${a.title}“ löschen?`, { action: "Löschen", danger: true }))) return;
		if (await this.run(async () => { await del(`system/notices/admin/announcements/${a.id}`); return true; })) await this.load();
	}

	private async maintenance(now: boolean): Promise<void> {
		const w = this.data?.instance.maintenance;
		const start = toLocal(now ? new Date().toISOString() : w?.startsAt ?? null);
		const end = toLocal(w?.endsAt ?? null);
		const saved = await openForm<Maintenance>({
			title: now ? "Wartung jetzt starten" : "Wartung planen", width: "34rem", danger: now,
			intro: now ? "Mit dem Start erhalten alle Benutzer sofort die Wartungsseite; offene Eingaben gehen ggf. verloren. Bitte vorher eine Ankündigung schalten."
				: "Die geplante Wartung wird Benutzern vorab angekündigt (Banner) und sperrt zum Beginn die Anmeldung.",
			initial: { message: w?.message ?? "", startDate: start.date, startTime: start.time, endDate: end.date, endTime: end.time, adminsMayWork: w?.adminsMayWork ?? true, lockApps: w?.lockApps ?? true },
			fields: [
				{ key: "message", label: "Nachricht an die Benutzer", type: "textarea", rows: 3, maxLength: 2000, placeholder: "z. B. Update auf die neue Version, ab ca. 18 Uhr wieder verfügbar." },
				...(now ? [] : [{ key: "startDate", label: "Beginn (Tag)", type: "date" as const, required: true }, { key: "startTime", label: "Beginn (Uhrzeit)", type: "time" as const, required: true }]),
				{ key: "endDate", label: "Ende (Tag)", type: "date" }, { key: "endTime", label: "Ende (Uhrzeit)", type: "time" },
				{ key: "adminsMayWork", label: "Administratoren", type: "checkbox", placeholder: "Administratoren dürfen während der Wartung weiterarbeiten" },
				{ key: "lockApps", label: "Apps", type: "checkbox", placeholder: "Apps auf iPhone, iPad und Android während der Wartung sperren",
					help: "Ohne Sperre arbeiten die Apps mit den Daten auf dem Gerät weiter und übertragen nach der Wartung. Bei einem Update sind sie immer gesperrt." },
			],
			submitText: now ? "Wartung starten" : "Speichern",
			submit: (v) => put<Maintenance>("system/notices/admin/maintenance", {
				message: v.message || null, startsAt: now ? new Date().toISOString() : toIso(v.startDate, v.startTime),
				endsAt: toIso(v.endDate, v.endTime), adminsMayWork: !!v.adminsMayWork, lockApps: !!v.lockApps,
			}),
		});
		if (saved) {
			this.toast(now ? "Wartung läuft" : "Wartung geplant");
			await this.load();
		}
	}

	onPlanMaintenance(): void { void this.maintenance(false); }
	onStartMaintenance(): void { void this.maintenance(true); }

	/** Nur das Kundenportal sperren: geplant (Beginn wählbar) oder sofort. */
	private async closePortal(now: boolean): Promise<void> {
		const c = this.data?.instance.portal;
		const current = this.model().getProperty("/portal/has") ? c : null;
		const start = toLocal(now ? null : current?.startsAt ?? null);
		const end = toLocal(current?.endsAt ?? null);
		const saved = await openForm<PortalClosure>({
			title: now ? "Kundenportal jetzt sperren" : "Sperre des Kundenportals planen", width: "34rem", danger: now,
			intro: "Kunden sehen in dieser Zeit einen Hinweis mit Ihren Kontaktdaten. Büro und Apps arbeiten normal weiter. Ohne Ende gilt die Sperre, bis Sie sie aufheben.",
			initial: { reason: current && !current.isMaintenance ? "closed" : "maintenance", message: current?.message ?? "", startDate: start.date, startTime: start.time, endDate: end.date, endTime: end.time,
				forms: current?.forms ?? true, inquiries: current?.inquiries ?? true, approvals: current?.approvals ?? true, subcontractors: current?.subcontractors ?? false },
			fields: [
				{ key: "reason", label: "Überschrift", type: "segmented", options: [{ key: "maintenance", text: "Wartungsarbeiten" }, { key: "closed", text: "Vorübergehend geschlossen" }] },
				{ key: "message", label: "Nachricht an die Kunden", type: "textarea", rows: 3, maxLength: 2000, placeholder: "z. B. Wegen Betriebsurlaub nehmen wir ab dem 7. Januar wieder Anfragen an." },
				...(now ? [] : [{ key: "startDate", label: "Beginn (Tag)", type: "date" as const, required: true }, { key: "startTime", label: "Beginn (Uhrzeit)", type: "time" as const, required: true }]),
				{ key: "endDate", label: "Ende (Tag)", type: "date" }, { key: "endTime", label: "Ende (Uhrzeit)", type: "time" },
				{ key: "sScope", label: "Gesperrte Bereiche", type: "section" },
				{ key: "forms", label: closureScopes[0].text, type: "checkbox", placeholder: "Kontakt- und Anfrageformulare auf Ihrer Website" },
				{ key: "inquiries", label: closureScopes[1].text, type: "checkbox", placeholder: "Seite zum Stand der Anfrage mit Nachrichten" },
				{ key: "approvals", label: closureScopes[2].text, type: "checkbox", placeholder: "Abnahme freigeben und Dokument bestätigen" },
				{ key: "subcontractors", label: closureScopes[3].text, type: "checkbox", placeholder: "Baustellen, Dokumente und Nachrichten der Subunternehmer" },
			],
			submitText: now ? "Jetzt sperren" : "Speichern",
			submit: (v) => put<PortalClosure>("system/notices/admin/portal", {
				message: v.message || null, isMaintenance: v.reason !== "closed", startsAt: now ? new Date().toISOString() : toIso(v.startDate, v.startTime), endsAt: toIso(v.endDate, v.endTime),
				forms: !!v.forms, inquiries: !!v.inquiries, approvals: !!v.approvals, subcontractors: !!v.subcontractors,
			}),
		});
		if (saved) {
			this.toast(now ? "Kundenportal ist gesperrt" : "Sperre gespeichert");
			await this.load();
		}
	}

	onPlanPortal(): void { void this.closePortal(false); }
	onClosePortal(): void { void this.closePortal(true); }

	async onOpenPortal(): Promise<void> {
		if (!(await this.confirm("Sperre aufheben? Kunden erreichen Formulare, Kundenportal und Freigabelinks danach sofort wieder.", { action: "Aufheben" }))) return;
		if (await this.run(async () => { await del("system/notices/admin/portal"); return true; })) {
			this.toast("Kundenportal ist geöffnet");
			await this.load();
		}
	}

	onEndMaintenance(): void {
		MessageBox.confirm("Wartung beenden bzw. Planung verwerfen? Benutzer können sich danach sofort wieder anmelden.", {
			actions: ["Beenden", MessageBox.Action.CANCEL], emphasizedAction: "Beenden",
			onClose: async (action: string) => {
				if (action !== "Beenden") return;
				if (await this.run(async () => { await del("system/notices/admin/maintenance"); return true; })) {
					this.toast("Wartung beendet");
					await this.load();
				}
			},
		});
	}
}

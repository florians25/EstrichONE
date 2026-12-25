import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type ComboBox from "sap/m/ComboBox";
import { del, get, post, put } from "../../util/api";
import { callForm, callTime, caller } from "../../util/callForm";
import { convertInquiry } from "../../util/inquiryConvert";
import { openForm } from "../../util/forms";
import { allowInquiryMails } from "../../util/inquiryMails";
import { entryView } from "../../util/inquiryForms";
import { candidateLine, duplicateQueries, mergeCandidates, type DuplicateCandidate } from "../../util/customerMatch";
import { fileIcon } from "../../util/documents";
import { date } from "../../util/format";
import { openAttachment } from "../../util/mediaViewer";
import { session } from "../../util/session";
import type { RouteMatch } from "../../util/router";
import type { CallResponse, InquiryDetail, InquiryStatus } from "../../util/models";

/** Eine Anfrage: Angaben, Zuständigkeit, Nachrichten, Verlauf, Umwandlung in eine Bauakte. @namespace estrichone.controller.office */
export default class Inquiry extends BaseController {
	private id = "";

	onInit(): void {
		this.local({ c: null, answers: [], entries: [], files: [], people: [], text: "", compose: "message", byMail: true, statusUrl: null, busy: false });
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const m = this.model();
		if (this.id !== match.params.id) {
			this.id = match.params.id;
			m.setProperty("/c", null);
			m.setProperty("/text", "");
			m.setProperty("/compose", "message");
		}
		m.setProperty("/busy", true);
		try {
			const [detail, people] = await Promise.all([get<InquiryDetail>(`inquiries/${this.id}`), session.people()]);
			m.setProperty("/people", people);
			this.show(detail, true);
		} catch (error) {
			this.showError(error);
			this.nav("/anfragen", true);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private detail(): InquiryDetail { return this.model().getProperty("/detail") as InquiryDetail; }

	private show(detail: InquiryDetail, withMatch = false): void {
		const m = this.model();
		const c = detail.inquiry;
		const write = this.has("contacts.edit");
		const open = c.inquiryStatus !== "converted";
		m.setProperty("/detail", detail);
		m.setProperty("/c", c);
		m.setProperty("/who", caller(c));
		m.setProperty("/intro", `Eingang ${callTime(c.calledAt)}${c.formName ? `, Webformular „${c.formName}“` : ""}`);
		m.setProperty("/site", [c.siteStreet, [c.sitePostalCode, c.siteCity].filter(Boolean).join(" ")].filter(Boolean).join(", "));
		m.setProperty("/followText", [c.dueDate ? `am ${date(c.dueDate)}` : "ohne Datum", c.nextStep].filter(Boolean).join(": "));
		m.setProperty("/answers", detail.answers);
		m.setProperty("/files", detail.files.map((f) => ({ ...f, icon: fileIcon(f.contentType, f.name) })));
		m.setProperty("/entries", detail.entries.map((e) => ({ ...entryView(e), meta: [callTime(e.at), e.userName].filter(Boolean).join(", ") })));
		m.setProperty("/statusUrl", detail.statusUrl);
		m.setProperty("/canMail", detail.canMail);
		m.setProperty("/byMail", detail.canMail);
		m.setProperty("/mailHint", detail.canMail ? "" : !c.callerEmail ? "Der Kunde hat keine E-Mail-Adresse angegeben. Die Nachricht erscheint nur im Kundenportal."
			: "Es ist kein E-Mail-Konto eingerichtet. Die Nachricht erscheint nur im Kundenportal.");
		m.setProperty("/updateHint", detail.updateMails === "on" ? "Bei einem neuen Stand erhält der Kunde automatisch eine E-Mail."
			: detail.updateMails === "notReleased" ? "Bei einem neuen Stand erhält der Kunde noch keine E-Mail." : "");
		m.setProperty("/canAllow", detail.updateMails === "notReleased" && this.has("settings.manage"));
		m.setProperty("/canWrite", write);
		m.setProperty("/canEdit", write && open);
		m.setProperty("/canConvert", write && this.has("bauakten.create") && open && c.inquiryStatus !== "cancelled");
		if (withMatch) { m.setProperty("/match", null); if (write && open && !c.customerId) void this.findCustomer(c); }
	}

	/** Vorhandenen Kunden vorschlagen (gleiche Nummer, E-Mail oder Name mit Anschrift); zugeordnet wird nur per Klick. */
	private async findCustomer(c: CallResponse): Promise<void> {
		const queries = duplicateQueries({ name: c.company ?? c.callerName ?? "", phones: c.callerPhone ? [c.callerPhone] : [], emails: c.callerEmail ? [c.callerEmail] : [] });
		if (!queries.length) return;
		const lists = await Promise.all(queries.map((q) => get<DuplicateCandidate[]>("contacts/duplicates", q))).catch(() => []);
		const best = mergeCandidates(lists)[0];
		if (best && this.id === c.id) this.model().setProperty("/match", { id: best.contact.id, line: [best.contact.name, candidateLine(best.contact)].filter(Boolean).join(", ") });
	}

	/** Neu laden, ohne einen angefangenen Text zu verlieren. */
	private async reload(): Promise<void> {
		const detail = await this.run(() => get<InquiryDetail>(`inquiries/${this.id}`));
		if (detail) this.show(detail, true);
	}

	async onMatch(): Promise<void> {
		const c = this.detail().inquiry;
		const customerId = this.model().getProperty("/match/id") as string;
		if (await this.run(() => put(`calls/${c.id}`, { ...c, customerId }), "Kunde zugeordnet")) await this.reload();
	}

	async onEdit(): Promise<void> {
		if (await callForm("inquiry", this.detail().inquiry)) { this.toast("Anfrage gespeichert"); await this.reload(); }
	}

	private async setStatus(status: InquiryStatus, text: string, notifyCustomer = true): Promise<void> {
		if (await this.run(() => post(`calls/${this.id}/status`, { status, notifyCustomer }), text)) await this.reload();
	}

	async onAllowUpdates(): Promise<void> {
		const done = await this.run(() => allowInquiryMails((t, o) => this.confirm(t, o), "inquiryUpdates"));
		if (done) { this.toast("Benachrichtigung freigegeben"); await this.reload(); }
	}

	onStart(): void { void this.setStatus("inProgress", "Anfrage in Bearbeitung"); }
	onReopen(): void { void this.setStatus("open", "Anfrage wieder geöffnet"); }
	async onCancel(): Promise<void> {
		if (this.detail().updateMails === "on") {
			await openForm<boolean>({
				title: "Ohne Auftrag abschließen", submitText: "Abschließen", initial: { notify: true },
				fields: [{ key: "info", type: "info", help: "Die Anfrage bleibt unter „Alle“ erhalten." }, { key: "notify", label: "Kunden per E-Mail benachrichtigen", type: "switch" }],
				submit: async (v) => { await this.setStatus("cancelled", "Anfrage abgeschlossen", v.notify !== false); return true; },
			});
			return;
		}
		if (await this.confirm("Anfrage ohne Auftrag abschließen? Sie bleibt unter „Alle“ erhalten.", { action: "Abschließen" })) await this.setStatus("cancelled", "Anfrage abgeschlossen");
	}

	async onDelete(): Promise<void> {
		if (!(await this.confirm("Anfrage mit Verlauf löschen? Der Link zum Kundenportal gilt dann nicht mehr.", { action: "Löschen", danger: true }))) return;
		await this.run(async () => { await del(`calls/${this.id}`); this.toast("Anfrage gelöscht"); this.nav("/anfragen", true); });
	}

	async onConvert(): Promise<void> {
		const result = await convertInquiry(this.detail(), this.model().getProperty("/match") as { id: string; line: string } | null);
		if (!result) return;
		this.toast(`Bauakte ${result.bauakteNumber ?? ""} angelegt`);
		if (result.filesFailed) this.toast(`${result.filesFailed} Dateien konnten nicht übernommen werden. Sie bleiben in der Anfrage.`, { type: "warning" });
		this.nav(`/bauakten/${result.bauakteId}`);
	}

	onBauakte(): void { this.nav(`/bauakten/${this.detail().inquiry.convertedBauakteId}`); }

	async onAssign(event: Event): Promise<void> {
		const box = event.getSource() as unknown as ComboBox;
		const userId = box.getSelectedKey();
		if (!userId) { box.setSelectedKey(this.detail().inquiry.handledByUserId); return; }
		const detail = await this.run(() => put<InquiryDetail>(`inquiries/${this.id}/responsible`, { userId }), "Zuständigkeit geändert");
		if (detail) this.show(detail);
	}

	async onSend(): Promise<void> {
		const m = this.model();
		const text = String(m.getProperty("/text")).trim();
		const note = m.getProperty("/compose") === "note";
		const detail = await this.run(() => note ? post<InquiryDetail>(`inquiries/${this.id}/notes`, { text })
			: post<InquiryDetail>(`inquiries/${this.id}/messages`, { text, byMail: !!m.getProperty("/byMail") }), note ? "Notiz gespeichert" : "Nachricht gesendet");
		if (detail) { m.setProperty("/text", ""); this.show(detail); }
	}

	onFile(event: Event): void {
		openAttachment(this.detail().files, ((event.getSource() as Control).getBindingContext("view")?.getObject() as { id: string }).id);
	}

	onStatusOpen(): void { window.open(this.detail().statusUrl!, "_blank", "noopener"); }
	onStatusCopy(): void { void navigator.clipboard?.writeText(this.detail().statusUrl!).then(() => this.toast("Link kopiert")); }
	onStatusOn(): void { void this.setStatusPage(true); }
	async onStatusOff(): Promise<void> {
		if (await this.confirm("Kundenportal ausschalten? Der Link des Kunden gilt dann nicht mehr.", { action: "Ausschalten" })) await this.setStatusPage(false);
	}

	private async setStatusPage(enabled: boolean): Promise<void> {
		const detail = await this.run(() => put<InquiryDetail>(`inquiries/${this.id}/status-page`, { enabled }), enabled ? "Kundenportal eingeschaltet" : "Kundenportal ausgeschaltet");
		if (detail) this.show(detail);
	}
}

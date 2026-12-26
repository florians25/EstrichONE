import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import EventBus from "sap/ui/core/EventBus";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Control from "sap/ui/core/Control";
import type ComboBox from "sap/m/ComboBox";
import { del, get, post, put } from "../../util/api";
import { callForm, callTime, caller } from "../../util/callForm";
import { convertInquiry } from "../../util/inquiryConvert";
import { openForm } from "../../util/forms";
import { allowInquiryMails } from "../../util/inquiryMails";
import { chatRows } from "../../util/customerChat";
import { scrollCustomerChat, showCustomerChat } from "../../util/customerChatView";
import { CENTRAL, entryView, missingDetails, missingNames, withCentral } from "../../util/inquiryForms";
import { candidateLine, duplicateQueries, mergeCandidates, routeUrl, type DuplicateCandidate } from "../../util/customerMatch";
import { fileIcon } from "../../util/documents";
import { area, date } from "../../util/format";
import { openAttachment } from "../../util/mediaViewer";
import { session } from "../../util/session";
import type { RouteMatch } from "../../util/router";
import type { CallResponse, InquiryDetail, InquiryEntry, InquiryStatus } from "../../util/models";

const isMessage = (e: InquiryEntry) => e.kind === "messageToCustomer" || e.kind === "customerMessage";
const meta = (e: InquiryEntry) => [callTime(e.at), e.userName].filter(Boolean).join(", ");

/** Eine Anfrage: Angaben, Zuständigkeit, Nachrichten, Verlauf, Umwandlung in eine Bauakte. @namespace estrichone.controller.office */
export default class Inquiry extends BaseController {
	private id = "";

	onInit(): void {
		this.getView()!.setModel(new JSONModel({ rows: [] }), "chat");
		this.local({ c: null, answers: [], entries: [], files: [], people: [], notes: [], shownNotes: [], allNotes: false, section: "request", text: "", byMail: true, statusUrl: null, busy: false });
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const m = this.model();
		if (this.id !== match.params.id) {
			this.id = match.params.id;
			m.setProperty("/c", null);
			m.setProperty("/text", "");
			m.setProperty("/section", null);
			m.setProperty("/allNotes", false);
		}
		m.setProperty("/busy", true);
		try {
			const [detail, people] = await Promise.all([get<InquiryDetail>(`inquiries/${this.id}`), session.people()]);
			m.setProperty("/people", withCentral(people));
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
		m.setProperty("/route", c.siteStreet && c.siteCity ? routeUrl({ street: c.siteStreet, postalCode: c.sitePostalCode, city: c.siteCity }) : null);
		m.setProperty("/areaText", c.areaSquareMeters ? area(c.areaSquareMeters) : "");
		m.setProperty("/wish", c.desiredStart ? date(c.desiredStart) : "");
		m.setProperty("/missingText", missingNames(missingDetails(c)));
		m.setProperty("/followText", [c.dueDate ? `am ${date(c.dueDate)}` : "ohne Datum", c.nextStep].filter(Boolean).join(": "));
		m.setProperty("/answers", detail.answers);
		m.setProperty("/files", detail.files.map((f) => ({ ...f, icon: fileIcon(f.contentType, f.name), image: /^image\/(jpeg|png|webp)$/.test(f.contentType) ? `/api/v1/files/${f.id}/content?variant=thumb` : null })));
		m.setProperty("/entries", detail.entries.filter((e) => !isMessage(e) && e.kind !== "note").map((e) => ({ ...entryView(e), meta: meta(e) })));
		m.setProperty("/notes", detail.entries.filter((e) => e.kind === "note").map((e) => ({ text: e.text ?? "", meta: meta(e) })));
		this.showNotes();
		m.setProperty("/messageCount", String(detail.entries.filter(isMessage).length || ""));
		// Wartet der Kunde auf Antwort, zuerst die Nachrichten zeigen.
		if (!m.getProperty("/section")) m.setProperty("/section", c.awaitingReply ? "messages" : "request");
		showCustomerChat(this.getView()!, chatRows(detail.entries.filter(isMessage).map((e) => ({ fromOffice: e.kind === "messageToCustomer", author: (e.kind === "messageToCustomer" ? e.userName : caller(c)) ?? "", text: e.text ?? "", at: e.at }))));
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
		if (await this.run(() => post(`calls/${this.id}/status`, { status, notifyCustomer }), text)) { this.changed(); await this.reload(); }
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
		await this.run(async () => { await del(`calls/${this.id}`); this.changed(); this.toast("Anfrage gelöscht"); this.nav("/anfragen", true); });
	}

	/** Absender sperren und alles zu seinen Anfragen endgültig löschen. */
	async onSpam(): Promise<void> {
		const c = this.detail().inquiry;
		const sender = c.callerEmail ?? c.callerPhone;
		const text = `${sender ? `${sender} wird gesperrt. Weitere Anfragen dieses Absenders über Ihre Webformulare nimmt EstrichONE nicht mehr an.\n\n` : ""}`
			+ "Diese Anfrage und weitere Anfragen des Absenders werden mit Nachrichten, Dateien und E-Mails endgültig gelöscht. Das lässt sich nicht rückgängig machen.";
		if (!(await this.confirm(text, { title: "Als Spam melden", action: "Sperren und löschen", danger: true }))) return;
		const result = await this.run(() => post<{ deleted: number; blocked: string | null }>(`inquiries/${this.id}/spam`, {}));
		if (!result) return;
		this.changed();
		this.toast(`${result.deleted === 1 ? "Anfrage" : `${result.deleted} Anfragen`} gelöscht${result.blocked ? ", Absender gesperrt" : ""}`);
		this.nav("/anfragen", true);
	}

	/** Zahl im Seitenmenü und Liste auffrischen. */
	private changed(): void { EventBus.getInstance().publish("estrichone", "callsChanged"); }

	async onConvert(): Promise<void> {
		const result = await convertInquiry(this.detail(), this.model().getProperty("/match") as { id: string; line: string } | null);
		if (!result) return;
		this.changed();
		this.toast(`Bauakte ${result.bauakteNumber ?? ""} angelegt`);
		if (result.filesFailed) this.toast(`${result.filesFailed} Dateien konnten nicht übernommen werden. Sie bleiben in der Anfrage.`, { type: "warning" });
		this.nav(`/bauakten/${result.bauakteId}`);
	}

	onBauakte(): void { this.nav(`/bauakten/${this.detail().inquiry.convertedBauakteId}`); }

	async onAssign(event: Event): Promise<void> {
		const box = event.getSource() as unknown as ComboBox;
		const userId = box.getSelectedKey();
		if (!userId) { box.setSelectedKey(this.detail().inquiry.handledByUserId ?? CENTRAL); return; }
		const detail = await this.run(() => put<InquiryDetail>(`inquiries/${this.id}/responsible`, { userId: userId === CENTRAL ? null : userId }), "Zuständigkeit geändert");
		if (detail) this.show(detail);
	}

	private showNotes(): void {
		const m = this.model();
		const notes = m.getProperty("/notes") as unknown[];
		m.setProperty("/shownNotes", m.getProperty("/allNotes") ? notes : notes.slice(0, 3));
	}

	onAllNotes(): void {
		this.model().setProperty("/allNotes", !this.model().getProperty("/allNotes"));
		this.showNotes();
	}

	async onAddNote(): Promise<void> {
		const detail = await openForm<InquiryDetail>({
			title: "Interne Notiz", width: "36rem", initial: { text: "" },
			fields: [{ key: "text", label: "Notiz", type: "textarea", rows: 5, required: true, maxLength: 3500, help: "Nur im Betrieb sichtbar, nicht für den Kunden." }],
			submit: (v) => post<InquiryDetail>(`inquiries/${this.id}/notes`, { text: String(v.text).trim() }),
		});
		if (detail) { this.toast("Notiz gespeichert"); this.show(detail); }
	}

	onSection(): void { scrollCustomerChat(this.getView()!); }

	async onSend(): Promise<void> {
		const m = this.model();
		const text = String(m.getProperty("/text")).trim();
		const detail = await this.run(() => post<InquiryDetail>(`inquiries/${this.id}/messages`, { text, byMail: !!m.getProperty("/byMail") }), "Nachricht gesendet");
		if (detail) { m.setProperty("/text", ""); this.changed(); this.show(detail); }
	}

	onFile(event: Event): void {
		openAttachment(this.detail().files, ((event.getSource() as Control).getBindingContext("view")?.getObject() as { id: string }).id);
	}

	onCall(): void { window.location.href = `tel:${this.detail().inquiry.callerPhone!.replace(/[^\d+]/g, "")}`; }
	onMail(): void { window.location.href = `mailto:${this.detail().inquiry.callerEmail}`; }

	onMore(event: Event): void {
		const key = (event.getParameter("item" as never) as unknown as { getKey(): string }).getKey();
		if (key === "cancel") void this.onCancel();
		else if (key === "spam") void this.onSpam();
		else if (key === "delete") void this.onDelete();
	}

	/** Ohne Vorschaubild (Dateien aus Webformularen) das Original zeigen; fehlt auch das, bleibt der Name. */
	onThumbMissing(event: Event): void {
		const context = (event.getSource() as Control).getBindingContext("view")!;
		const image = context.getProperty("image") as string | null;
		this.model().setProperty(`${context.getPath()}/image`, image?.includes("?variant=thumb") ? image.replace("?variant=thumb", "") : null);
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

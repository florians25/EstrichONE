import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Table from "sap/m/Table";
import type ColumnListItem from "sap/m/ColumnListItem";
import type { RouteMatch } from "../../util/router";
import { del, get, post, put } from "../../util/api";
import { openForm } from "../../util/forms";
import { dateTime } from "../../util/format";
import { uuidv7 } from "../../util/ids";
import { bauaktePhase } from "../../util/labels";
import {
	consentText, mailCategories, mailStates, progressText, purposes, takeSelection,
	type Audience, type AudienceRow, type MailingDetail, type MailingPurpose, type MailingSummary, type MailingTemplate, type OutboxEntry, type OutboxPage,
} from "../../util/mailings";
import type { BauaktePhase, ContactKind } from "../../util/models";

type Tab = "postausgang" | "rundschreiben" | "vorlagen";
interface Compose { id: string; purpose: MailingPurpose; kind: string; phases: string[]; activeSince: string; postalCode: string; templateId: string; subject: string; body: string; contactIds: string[] | null }

const emptyCompose = (): Compose => ({
	id: uuidv7(), purpose: "information", kind: "", phases: [], activeSince: "", postalCode: "", templateId: "", subject: "", body: "{Anrede},\n\n\n\nMit freundlichen Grüßen", contactIds: null,
});

/** Kundenmailings: Postausgang aller Kundenmails, Rundschreiben und Vorlagen. @namespace estrichone.controller.office */
export default class Mailings extends BaseController {
	private timer?: ReturnType<typeof setTimeout>;
	private audienceRequest = 0;

	onInit(): void {
		this.local({
			tab: "postausgang", busy: false, state: "", category: "", search: "", page: 1, pages: 1, total: 0, open: 0, failed: 0, outbox: [], mailings: [], detail: null, templates: [],
			composing: false, compose: emptyCompose(), rows: [], selected: 0, selectable: 0, max: 500, sending: false, purposeHint: purposes.information.hint, selectionText: "",
			categories: [{ key: "", text: "Alle Arten" }, ...Object.entries(mailCategories).map(([key, text]) => ({ key, text }))],
			phases: Object.entries(bauaktePhase).map(([key, p]) => ({ key, text: p.text })),
		});
	}

	onRouteMatched(match: RouteMatch): void {
		const tab = (match.query.get("reiter") ?? "postausgang") as Tab;
		this.model().setProperty("/tab", ["postausgang", "rundschreiben", "vorlagen"].includes(tab) ? tab : "postausgang");
		const selection = takeSelection();
		if (selection) void this.startCompose(selection);
		else void this.load();
	}

	onTab(): void {
		this.model().setProperty("/detail", null);
		this.setQuery({ reiter: String(this.model().getProperty("/tab")) });
		void this.load();
	}

	onReload(): void {
		void this.load();
	}

	private async load(): Promise<void> {
		const m = this.model();
		const tab = m.getProperty("/tab") as Tab;
		m.setProperty("/busy", true);
		if (tab === "postausgang") {
			const data = await this.run(() => get<OutboxPage>("customer-outbox", {
				state: m.getProperty("/state") || null, category: m.getProperty("/category") || null, search: m.getProperty("/search") || null, page: m.getProperty("/page"),
			}));
			if (data) {
				m.setProperty("/outbox", data.items.map((e) => ({
					...e, at: dateTime(e.sentAt ?? e.createdAt), stateText: mailStates[e.state].text, stateValue: mailStates[e.state].state,
					categoryText: mailCategories[e.category ?? ""] ?? "Nachricht", senderText: e.automatic ? "Automatisch" : e.senderName ?? "",
				})));
				m.setProperty("/total", data.total);
				m.setProperty("/pages", Math.max(1, Math.ceil(data.total / data.pageSize)));
				m.setProperty("/open", data.open);
				m.setProperty("/failed", data.failed);
			}
		} else if (tab === "rundschreiben") {
			const list = await this.run(() => get<MailingSummary[]>("mailings"));
			if (list) m.setProperty("/mailings", list.map((x) => ({ ...x, at: dateTime(x.createdAt), purposeText: purposes[x.purpose].text, progress: progressText(x) })));
		} else await this.loadTemplates();
		m.setProperty("/busy", false);
	}

	private async loadTemplates(): Promise<void> {
		const list = await this.run(() => get<MailingTemplate[]>("mailings/templates"));
		if (list) this.model().setProperty("/templates", list.map((t) => ({ ...t, purposeText: purposes[t.purpose].text })));
	}

	private item<T>(event: Event): T {
		return (event.getSource() as Control).getBindingContext("view")?.getObject() as T;
	}

	// Postausgang

	onFilter(): void {
		this.model().setProperty("/page", 1);
		void this.load();
	}

	onFailedOnly(): void {
		this.model().setProperty("/state", "failed");
		this.onFilter();
	}

	onPrevious(): void {
		this.model().setProperty("/page", Number(this.model().getProperty("/page")) - 1);
		void this.load();
	}

	onNext(): void {
		this.model().setProperty("/page", Number(this.model().getProperty("/page")) + 1);
		void this.load();
	}

	async onRetry(event: Event): Promise<void> {
		const mail = this.item<OutboxEntry>(event);
		await this.run(() => post(`customer-outbox/${mail.id}/retry`), "Die E-Mail wird erneut gesendet.");
		void this.load();
	}

	// Rundschreiben

	async onMailing(event: Event): Promise<void> {
		const mailing = this.item<MailingSummary>(event);
		const detail = await this.run(() => get<MailingDetail>(`mailings/${mailing.id}`));
		if (!detail) return;
		this.model().setProperty("/detail", {
			...detail, at: dateTime(detail.summary.createdAt), purposeText: purposes[detail.summary.purpose].text, progress: progressText(detail.summary),
			recipients: detail.recipients.map((r) => {
				const s = mailStates[r.state ?? "notSent"];
				return { ...r, stateText: s.text, stateValue: s.state };
			}),
		});
	}

	onDetailBack(): void {
		this.model().setProperty("/detail", null);
	}

	/** Text eines früheren Rundschreibens als Grundlage. */
	onReuse(): void {
		const detail = this.model().getProperty("/detail") as MailingDetail;
		void this.startCompose(null, { subject: detail.summary.subject, body: detail.body, purpose: detail.summary.purpose });
	}

	onCompose(): void {
		void this.startCompose(null);
	}

	private async startCompose(contactIds: string[] | null, initial: Partial<Compose> = {}): Promise<void> {
		const m = this.model();
		m.setProperty("/tab", "rundschreiben");
		m.setProperty("/detail", null);
		m.setProperty("/compose", { ...emptyCompose(), ...initial, contactIds });
		m.setProperty("/composing", true);
		this.onPurpose();
		await this.loadTemplates();
	}

	async onCancel(): Promise<void> {
		const c = this.model().getProperty("/compose") as Compose;
		if ((c.subject.trim() || c.body !== emptyCompose().body) && !(await this.confirm("Der Text wurde noch nicht gesendet und geht verloren.", { title: "Rundschreiben verwerfen?", action: "Verwerfen", danger: true }))) return;
		this.model().setProperty("/composing", false);
		void this.load();
	}

	onPurpose(): void {
		this.model().setProperty("/purposeHint", purposes[this.model().getProperty("/compose/purpose") as MailingPurpose].hint);
		void this.findAudience();
	}

	onAudience(): void {
		clearTimeout(this.timer);
		this.timer = setTimeout(() => void this.findAudience(), 300);
	}

	onAllCustomers(): void {
		this.model().setProperty("/compose/contactIds", null);
		void this.findAudience();
	}

	private async findAudience(): Promise<void> {
		const m = this.model();
		const c = m.getProperty("/compose") as Compose;
		const request = ++this.audienceRequest;
		const data = await this.run(() => post<Audience>("mailings/audience", {
			purpose: c.purpose, kind: (c.kind || null) as ContactKind | null, phases: c.phases.length ? (c.phases as BauaktePhase[]) : null, activeSince: c.activeSince || null,
			postalCode: c.postalCode.trim() || null, contactIds: c.contactIds,
		}));
		// Eine spätere Suche ist schon unterwegs: Ergebnis der früheren nicht mehr anzeigen.
		if (!data || request !== this.audienceRequest) return;
		m.setProperty("/rows", data.rows.map((r) => ({ ...r, hint: r.excluded ?? (r.consent === "allowed" ? consentText("allowed") : ""), selectable: !r.excluded })));
		m.setProperty("/selectable", data.selectable);
		m.setProperty("/max", data.maxRecipients);
		const table = this.byId("audienceTable") as Table;
		table.removeSelections(true);
		if (data.selectable <= data.maxRecipients) for (const item of table.getItems()) table.setSelectedItem(item, this.rowOf(item).excluded === null);
		this.onSelection();
	}

	private rowOf(item: Control): AudienceRow {
		return item.getBindingContext("view")?.getObject() as AudienceRow;
	}

	/** Ausgeschlossene Kunden bleiben sichtbar, lassen sich aber nicht auswählen (auch nicht über „Alle auswählen“). */
	onSelection(): void {
		const table = this.byId("audienceTable") as Table;
		for (const item of table.getSelectedItems()) if (this.rowOf(item).excluded) table.setSelectedItem(item as ColumnListItem, false);
		const m = this.model();
		const count = table.getSelectedItems().length;
		const max = Number(m.getProperty("/max"));
		m.setProperty("/selected", count);
		m.setProperty("/selectionText", count > max ? `${count} ausgewählt, höchstens ${max} je Rundschreiben` : `${count} von ${m.getProperty("/selectable")} ausgewählt`);
	}

	onTemplate(): void {
		const m = this.model();
		const template = (m.getProperty("/templates") as MailingTemplate[]).find((t) => t.id === m.getProperty("/compose/templateId"));
		if (!template) return;
		m.setProperty("/compose/subject", template.subject);
		m.setProperty("/compose/body", template.body);
		m.setProperty("/compose/purpose", template.purpose);
		this.onPurpose();
	}

	private selectedIds(): string[] {
		return (this.byId("audienceTable") as Table).getSelectedItems().map((i) => this.rowOf(i).contactId);
	}

	private complete(): Compose | null {
		const c = this.model().getProperty("/compose") as Compose;
		if (c.subject.trim() && c.body.trim()) return c;
		this.toast("Bitte Betreff und Text angeben.");
		return null;
	}

	async onPreview(): Promise<void> {
		const c = this.complete();
		if (!c) return;
		const preview = await this.run(() => post<{ subject: string; text: string; recipient: string | null }>("mailings/preview",
			{ subject: c.subject, body: c.body, purpose: c.purpose, contactId: this.selectedIds()[0] ?? null }));
		if (!preview) return;
		await openForm({
			title: "Vorschau", width: "44rem", readOnly: true,
			intro: `${preview.recipient ? `So erhält es ${preview.recipient}. ` : ""}Beim Versand kommt Ihre E-Mail-Signatur dazu.`,
			initial: { subject: preview.subject, text: preview.text },
			fields: [{ key: "subject", label: "Betreff" }, { key: "text", label: "Text", type: "textarea", rows: 14 }],
			submit: () => Promise.resolve(null),
		});
	}

	async onSend(): Promise<void> {
		const c = this.complete();
		const ids = this.selectedIds();
		if (!c) return;
		const max = Number(this.model().getProperty("/max"));
		if (!ids.length || ids.length > max) {
			this.toast(ids.length ? `Bitte höchstens ${max} Kunden auswählen.` : "Bitte mindestens einen Kunden auswählen.");
			return;
		}
		if (!(await this.confirm(`„${c.subject.trim()}“ wird an ${ids.length === 1 ? "1 Kunden" : `${ids.length} Kunden`} gesendet. Jeder erhält eine eigene E-Mail und sieht die anderen Empfänger nicht.`,
			{ title: "Rundschreiben senden?", action: "Senden" }))) return;
		// Dieselbe Kennung bei einem erneuten Versuch: Der Server setzt fort und sendet nichts doppelt.
		const sent = await this.run(() => post<MailingSummary>("mailings", { id: c.id, subject: c.subject, body: c.body, purpose: c.purpose, contactIds: ids }));
		if (!sent) return;
		this.toast(sent.recipients === 1 ? "Rundschreiben an 1 Kunden in den Versand gegeben." : `Rundschreiben an ${sent.recipients} Kunden in den Versand gegeben.`);
		this.model().setProperty("/composing", false);
		void this.load();
	}

	async onSaveAsTemplate(): Promise<void> {
		const c = this.complete();
		if (c && await this.templateForm(null, c)) await this.loadTemplates();
	}

	// Vorlagen

	private templateForm(template: MailingTemplate | null, initial?: Partial<MailingTemplate>): Promise<MailingTemplate | null | undefined> {
		return openForm<MailingTemplate>({
			title: template ? "Vorlage bearbeiten" : "Neue Vorlage", width: "44rem",
			intro: "Platzhalter: {Anrede}, {Name}, {Kundennummer}, {Ort}.",
			initial: { purpose: "information", body: "{Anrede},\n\n\n\nMit freundlichen Grüßen", ...initial, ...template },
			fields: [
				{ key: "name", label: "Name der Vorlage", required: true, maxLength: 100 },
				{ key: "purpose", label: "Zweck", type: "select", required: true, options: Object.entries(purposes).map(([key, p]) => ({ key, text: p.text })) },
				{ key: "subject", label: "Betreff", required: true, maxLength: 200 },
				{ key: "body", label: "Text", type: "textarea", rows: 12, required: true, maxLength: 20000 },
			],
			submit: (v) => put<MailingTemplate>(`mailings/templates/${template?.id ?? uuidv7()}`, { name: v.name, subject: v.subject, body: v.body, purpose: v.purpose }),
		});
	}

	async onNewTemplate(): Promise<void> {
		if (await this.templateForm(null)) await this.loadTemplates();
	}

	async onEditTemplate(event: Event): Promise<void> {
		if (await this.templateForm(this.item<MailingTemplate>(event))) await this.loadTemplates();
	}

	async onDeleteTemplate(event: Event): Promise<void> {
		const template = this.item<MailingTemplate>(event);
		if (!(await this.confirm(`Vorlage „${template.name}“ löschen?`, { title: "Vorlage löschen", action: "Löschen", danger: true }))) return;
		await this.run(() => del(`mailings/templates/${template.id}`), "Vorlage gelöscht.");
		await this.loadTemplates();
	}
}

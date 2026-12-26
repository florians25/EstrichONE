import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type HTML from "sap/ui/core/HTML";
import type Select from "sap/m/Select";
import type HBox from "sap/m/HBox";
import type VBox from "sap/m/VBox";
import type MenuItem from "sap/m/MenuItem";
import { del, get, put } from "../../util/api";
import { showEmbedCode } from "../../util/embedDialog";
import { uuidv7 } from "../../util/ids";
import { CENTRAL, checkForm, fieldKinds, formPresets, lines, move, newKey, presetFields, toField, toRow, unusedStandard, withCentral, type FieldRow, type PresetKey } from "../../util/inquiryForms";
import { allowInquiryMails, inquiryMailsAllowed } from "../../util/inquiryMails";
import { snapshotOf } from "../../util/snapshot";
import { session } from "../../util/session";
import type { RouteMatch } from "../../util/router";
import type { InquiryFormDto } from "../../util/models";

type Draft = Omit<InquiryFormDto, "fields"> & { fields: FieldRow[]; sitesText: string; notifyText: string };

/** Webformular zusammenstellen: Felder, Eingang im Betrieb, Rückmeldung, Website, Vorschau. @namespace estrichone.controller.office */
export default class InquiryForm extends BaseController {
	private saved: InquiryFormDto | null = null;
	private snapshot = "";

	onInit(): void {
		this.local({ f: null, isNew: false, kinds: fieldKinds, unused: [], people: [], previewUrl: "", mailsOff: false, busy: false });
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const m = this.model();
		const isNew = match.params.id === "neu";
		m.setProperty("/f", null);
		m.setProperty("/busy", true);
		try {
			const [people, allowed, form, company] = await Promise.all([session.people(), inquiryMailsAllowed(), isNew ? null : get<InquiryFormDto>(`inquiries/forms/${match.params.id}`),
				isNew ? get<{ email?: string | null; website?: string | null }>("company").catch(() => null) : null]);
			m.setProperty("/people", withCentral(people));
			m.setProperty("/mailsOff", allowed === false);
			m.setProperty("/isNew", isNew);
			this.saved = form;
			this.show(form ?? this.blank((match.query.get("vorlage") ?? "site") as PresetKey, company));
		} catch (error) {
			this.showError(error);
			this.nav("/anfragen/formulare", true);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	/** Neues Formular aus einer Vorlage; Adressen des Betriebs aus den Firmendaten. */
	private blank(key: PresetKey, company: { email?: string | null; website?: string | null } | null): InquiryFormDto {
		const preset = formPresets.find((p) => p.key === key) ?? formPresets[0];
		const fields = presetFields(preset.key);
		const withMail = fields.some((f) => f.key === "email");
		const site = company?.website?.trim();
		return {
			id: uuidv7(), key: "", name: preset.name, title: preset.title, intro: preset.intro, submitText: "Anfrage senden", thanksText: null, consentText: "", privacyUrl: null, color: "#0f62fe",
			showLogo: true, steps: true, active: true, fields: fields.map(toField), sites: site ? [site.includes("://") ? site : `https://${site}`] : [], notifyEmails: company?.email ? [company.email] : [],
			responsibleUserId: company?.email ? null : session.data.user?.id ?? null, responsibleName: null, confirmByMail: withMail, confirmText: null, statusPage: withMail, version: 0, updatedAt: "", url: "", previewUrl: "",
			embedCode: "", inquiries: 0, lastInquiryAt: null,
		};
	}

	private show(form: InquiryFormDto): void {
		const draft: Draft = { ...form, responsibleUserId: form.responsibleUserId ?? CENTRAL, fields: form.fields.map((f) => toRow(f)), sitesText: form.sites.join("\n"), notifyText: form.notifyEmails.join("\n") };
		this.model().setProperty("/f", draft);
		this.refreshUnused();
		this.snapshot = snapshotOf(this.body());
		this.preview(form.previewUrl);
	}

	private preview(url: string): void {
		this.model().setProperty("/previewUrl", url);
		const html = this.byId("formPreview") as HTML;
		if (!url) { html.setContent("<div></div>"); return; }
		const frame = document.createElement("iframe");
		frame.src = url;
		frame.title = "Vorschau des Formulars";
		frame.className = "eoFormPreviewFrame";
		html.setContent(frame.outerHTML);
	}

	private draft(): Draft { return this.model().getProperty("/f") as Draft; }
	private rows(event: Event): { path: string; index: number } {
		const path = (event.getSource() as Control).getBindingContext("view")!.getPath();
		return { path, index: Number(path.split("/").pop()) };
	}
	private setFields(fields: FieldRow[]): void { this.model().setProperty("/f/fields", fields); this.refreshUnused(); }
	private refreshUnused(): void { this.model().setProperty("/unused", unusedStandard(this.draft().fields)); }

	onUp(event: Event): void { this.setFields(move(this.draft().fields, this.rows(event).index, -1)); }
	onDown(event: Event): void { this.setFields(move(this.draft().fields, this.rows(event).index, 1)); }
	onOpenField(event: Event): void { const { path } = this.rows(event); const m = this.model(); m.setProperty(`${path}/open`, !m.getProperty(`${path}/open`)); }
	onRemove(event: Event): void { const { index } = this.rows(event); this.setFields(this.draft().fields.filter((_, i) => i !== index)); }
	onKind(event: Event): void {
		const { path } = this.rows(event);
		const m = this.model();
		// Nur auf Auswahl des Benutzers schreiben: Eine Auswahlliste ohne passenden Eintrag (Dateien) setzt sonst selbst den ersten.
		const kind = fieldKinds.find((k) => k.key === (event.getSource() as Select).getSelectedKey());
		if (!kind) return;
		m.setProperty(`${path}/kind`, kind.key);
		m.setProperty(`${path}/kindText`, kind.text);
	}

	onAddStandard(event: Event): void {
		const key = (event.getParameter("item" as never) as unknown as MenuItem).getKey();
		const field = unusedStandard(this.draft().fields).find((f) => f.key === key);
		if (field) this.setFields([...this.draft().fields, toRow(field)]);
	}

	onAddOwn(): void { this.setFields([...this.draft().fields, toRow({ key: newKey(this.draft().fields), label: "", kind: "text" }, true)]); this.focusLast(); }

	/** Cursor in die Bezeichnung des neuen Feldes. */
	private focusLast(): void {
		const rows = (this.byId("fieldList") as VBox).getItems();
		const input = (rows[rows.length - 1] as VBox | undefined)?.getItems()[0] as HBox | undefined;
		setTimeout(() => input?.getItems()[0]?.focus());
	}
	onColor(event: Event): void { this.model().setProperty("/f/color", String(event.getParameter("key" as never)).toLowerCase()); }

	private body(): Record<string, unknown> {
		const d = this.draft();
		const text = (v: string | null) => v?.trim() || null;
		return {
			name: d.name.trim(), title: d.title.trim(), intro: text(d.intro), submitText: text(d.submitText), thanksText: text(d.thanksText), consentText: text(d.consentText), privacyUrl: text(d.privacyUrl),
			color: d.color.trim(), showLogo: d.showLogo, steps: d.steps, active: d.active, fields: d.fields.map(toField), sites: lines(d.sitesText), notifyEmails: lines(d.notifyText),
			responsibleUserId: d.responsibleUserId === CENTRAL ? null : d.responsibleUserId, confirmByMail: d.confirmByMail, confirmText: text(d.confirmText), statusPage: d.statusPage,
		};
	}

	async onSave(): Promise<void> {
		const m = this.model();
		const problem = checkForm(this.draft());
		if (problem) { this.toast(problem, { type: "error" }); return; }
		const isNew = m.getProperty("/isNew") as boolean;
		const form = await this.run(() => put<InquiryFormDto>(`inquiries/forms/${this.draft().id}`, { ...this.body(), version: isNew ? null : this.draft().version }), "Formular gespeichert");
		if (!form) return;
		this.saved = form;
		m.setProperty("/isNew", false);
		this.show(form);
		if (isNew) { window.history.replaceState(window.history.state, "", `/anfragen/formulare/${form.id}`); showEmbedCode(form); }
	}

	async onClose(): Promise<void> {
		if (snapshotOf(this.body()) !== this.snapshot && !(await this.confirm("Änderungen verwerfen?", { action: "Verwerfen" }))) return;
		this.nav("/anfragen/formulare");
	}

	async onDelete(): Promise<void> {
		if (!(await this.confirm("Formular löschen? Auf Ihrer Website erscheint dann ein Hinweis. Eingegangene Anfragen bleiben erhalten.", { action: "Löschen", danger: true }))) return;
		await this.run(async () => { await del(`inquiries/forms/${this.draft().id}`); this.toast("Formular gelöscht"); this.nav("/anfragen/formulare", true); });
	}

	onEmbed(): void { if (this.saved) showEmbedCode(this.saved); }
	onPreviewTab(): void { window.open(this.model().getProperty("/previewUrl") as string, "_blank", "noopener"); }

	async onAllowMails(): Promise<void> {
		if (await allowInquiryMails((t, o) => this.confirm(t, o))) { this.toast("Eingangsbestätigungen freigegeben"); this.model().setProperty("/mailsOff", false); }
	}
}

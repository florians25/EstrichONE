import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Switch from "sap/m/Switch";
import { del, get, put } from "../../util/api";
import { callTime } from "../../util/callForm";
import { showEmbedCode } from "../../util/embedDialog";
import { formPresets } from "../../util/inquiryForms";
import { allowInquiryMails, inquiryMailsAllowed } from "../../util/inquiryMails";
import type { InquiryFormDto } from "../../util/models";

interface BlockedSender { id: string; hint: string; blockedAt: string }

/** Webformulare: Übersicht, Link, Einbettungscode, Vorlagen. @namespace estrichone.controller.office */
export default class InquiryForms extends BaseController {
	onInit(): void {
		this.local({ forms: [], presets: formPresets, busy: false, canEdit: false, mailsOff: false, blocked: [], canWrite: false });
	}

	onRouteMatched(): void { void this.load(); }

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/canEdit", this.has("settings.manage"));
		m.setProperty("/canWrite", this.has("contacts.edit"));
		m.setProperty("/busy", true);
		try {
			const [forms, allowed, blocked] = await Promise.all([get<InquiryFormDto[]>("inquiries/forms"), inquiryMailsAllowed(), get<BlockedSender[]>("inquiries/blocked")]);
			m.setProperty("/blocked", blocked.map((b) => ({ ...b, at: callTime(b.blockedAt) })));
			m.setProperty("/forms", forms.map((f) => ({ ...f, last: f.lastInquiryAt ? `zuletzt ${callTime(f.lastInquiryAt)}` : "" })));
			m.setProperty("/mailsOff", allowed === false && forms.some((f) => f.active && f.confirmByMail));
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private form(event: Event): InquiryFormDto {
		return (event.getSource() as Control).getBindingContext("view")?.getObject() as InquiryFormDto;
	}

	onOpen(event: Event): void { this.nav(`/anfragen/formulare/${this.form(event).id}`); }
	onPreset(event: Event): void {
		this.nav(`/anfragen/formulare/neu?vorlage=${((event.getSource() as Control).getBindingContext("view")?.getObject() as { key: string }).key}`);
	}

	onShow(event: Event): void {
		const f = this.form(event);
		window.open(f.active ? f.url : f.previewUrl, "_blank", "noopener");
	}

	onCopyLink(event: Event): void { void navigator.clipboard?.writeText(this.form(event).url).then(() => this.toast("Link kopiert")); }
	onEmbed(event: Event): void { showEmbedCode(this.form(event)); }

	async onUnblock(event: Event): Promise<void> {
		const b = (event.getSource() as Control).getBindingContext("view")?.getObject() as BlockedSender;
		if (!(await this.confirm(`Sperre für ${b.hint} aufheben? Der Absender kann dann wieder Anfragen senden.`, { action: "Aufheben" }))) return;
		await this.run(() => del(`inquiries/blocked/${b.id}`), "Sperre aufgehoben");
		await this.load();
	}

	async onToggle(event: Event): Promise<void> {
		const f = this.form(event);
		const active = (event.getSource() as unknown as Switch).getState();
		await this.run(() => put(`inquiries/forms/${f.id}`, { ...f, active }), active ? "Formular eingeschaltet" : "Formular ausgeschaltet");
		await this.load();
	}

	async onAllowMails(): Promise<void> {
		if (await allowInquiryMails((t, o) => this.confirm(t, o))) { this.toast("Eingangsbestätigungen freigegeben"); await this.load(); }
	}
}

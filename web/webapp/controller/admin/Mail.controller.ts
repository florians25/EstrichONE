import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type ListItemBase from "sap/m/ListItemBase";
import MessageBox from "sap/m/MessageBox";
import { del, get, post, put } from "../../util/api";
import { dateTime } from "../../util/format";
import { mailStatus, sandboxedFrame } from "../../util/customerMail";
import type {
	GraphConnectionTestResult, MailLogItem, MailSecurity, MailSettingsDto, MailSignatureDto, MailSignaturePreview, MailTemplateDto, TestMailResult,
} from "../../util/infraModels";

const defaultPort: Record<MailSecurity, number> = { startTls: 587, sslOnConnect: 465, none: 25 };

/** System › E-Mail: Konto (SMTP oder Microsoft 365), automatische E-Mails, Signatur, Vorlagen, Versandprotokoll. @namespace estrichone.controller.admin */
export default class Mail extends BaseController {
	private previewTimer: ReturnType<typeof setTimeout> | undefined;

	onInit(): void {
		this.local({
			s: null, loaded: false, busy: false, password: "", graphSecret: "", graphCertificate: "", testTo: "", templates: [], t: null, log: [],
			sig: null, sigPreview: { text: "", html: "" }, sigPreviewFrame: "", exchangeSmtp: false,
		});
	}

	onRouteMatched(): void { void this.load(); }

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		const [s, templates, sig] = await Promise.all([
			this.run(() => get<MailSettingsDto>("mail/settings")),
			this.run(() => get<MailTemplateDto[]>("mail/templates")),
			this.run(() => get<MailSignatureDto>("mail/signature")),
		]);
		m.setProperty("/busy", false);
		if (s) this.applySettings(s);
		if (sig) this.applySignature(sig);
		m.setProperty("/templates", templates ?? []);
		await this.loadLog();
	}

	private applySettings(s: MailSettingsDto): void {
		const m = this.model();
		m.setProperty("/s", { ...s, automaticTypes: s.automaticTypes.map((t) => ({ ...t })) });
		m.setProperty("/loaded", true);
		m.setProperty("/password", "");
		m.setProperty("/graphSecret", "");
		m.setProperty("/graphCertificate", "");
		this.onHost();
		this.mailStatus(s);
	}

	private async loadLog(): Promise<void> {
		const log = await this.run(() => get<MailLogItem[]>("mail/log", { take: 300 }));
		this.model().setProperty("/log", (log ?? []).map((l) => {
			const st = mailStatus[l.status] ?? mailStatus.queued;
			return {
				...l, time: dateTime(l.createdAt),
				statusText: `${st.text}${l.attempts > 1 ? ` (${l.attempts} Versuche)` : ""}${l.sentAt ? `, ${dateTime(l.sentAt)}` : ""}${l.attachmentNames ? `, Anhang: ${l.attachmentNames}` : ""}`,
				statusState: st.state,
			};
		}));
	}

	onRefreshLog(): void { void this.loadLog(); }

	onTab(e: Event): void {
		if (e.getParameter("key" as never) === "signature") void this.refreshPreview();
		if (e.getParameter("key" as never) === "log") void this.loadLog();
	}

	onSecurity(): void {
		const s = this.model().getProperty("/s") as MailSettingsDto;
		if ([25, 465, 587].includes(Number(s.port))) this.model().setProperty("/s/port", defaultPort[s.security]);
	}

	onHost(): void {
		const host = String(this.model().getProperty("/s/host") ?? "").toLowerCase();
		this.model().setProperty("/exchangeSmtp", host.includes("office365") || host.includes("outlook.com"));
	}

	onTransport(): void { this.mailStatus(this.model().getProperty("/s") as MailSettingsDto); }

	private mailStatus(s: MailSettingsDto): void {
		this.statusLine([
			!s.configured && { text: "Kein E-Mail-Konto eingerichtet. Es werden keine E-Mails versendet; Benachrichtigungen erscheinen nur im Postfach.", level: "warning" },
			s.configured && !s.enabled && "E-Mail-Versand ist ausgeschaltet",
			s.lastTestOk === false && { text: "Letzte Testmail fehlgeschlagen (Details unter „Konto“)", level: "error" },
			s.configured && s.lastTestAt === null && { text: "Noch keine Testmail gesendet", level: "info" },
			s.configured && !s.automaticCustomerMails && { text: "Automatische E-Mails an Kunden sind ausgeschaltet", level: "info" },
		], s.transport === "graph" ? `Versand über Microsoft 365 aus ${s.graphMailbox ?? ""}` : `Versand über ${s.host}`);
	}

	private async save(): Promise<MailSettingsDto | undefined> {
		const m = this.model();
		const s = m.getProperty("/s") as MailSettingsDto;
		const text = (v: unknown): string | null => String(v ?? "").trim() || null;
		const saved = await this.run(() => put<MailSettingsDto>("mail/settings", {
			enabled: s.enabled, host: s.host?.trim() ?? "", port: Math.round(Number(s.port)), security: s.security,
			userName: text(s.userName), password: text(m.getProperty("/password")), clearPassword: false,
			fromAddress: s.fromAddress?.trim() ?? "", fromName: text(s.fromName), replyTo: text(s.replyTo),
			transport: s.transport, graphTenantId: text(s.graphTenantId), graphClientId: text(s.graphClientId), graphAuth: s.graphAuth,
			graphSecret: text(m.getProperty("/graphSecret")), graphCertificate: text(m.getProperty("/graphCertificate")),
			graphMailbox: text(s.graphMailbox), graphSaveToSentItems: s.graphSaveToSentItems,
		}));
		if (saved) this.applySettings(saved);
		return saved;
	}

	async onSave(): Promise<void> {
		if (await this.save()) this.toast("Gespeichert");
	}

	async onTest(): Promise<void> {
		const to = String(this.model().getProperty("/testTo") ?? "").trim();
		if (!to) { this.toast("Bitte einen Empfänger eingeben."); return; }
		if (!await this.save()) return;
		const result = await this.run(() => post<TestMailResult>("mail/test", { to }));
		if (!result) return;
		const via = (this.model().getProperty("/s/transport") as string) === "graph" ? "Microsoft 365" : "Mailserver";
		if (result.ok) MessageBox.success(`Testmail an ${to} wurde von ${via} angenommen. Bitte den Posteingang (ggf. Spam) prüfen.`, { title: "Testmail gesendet" });
		else MessageBox.error(result.error ?? "Unbekannter Fehler", { title: "Testmail fehlgeschlagen" });
		void this.load();
	}

	async onTestConnection(): Promise<void> {
		if (!await this.save()) return;
		const result = await this.run(() => post<GraphConnectionTestResult>("mail/test-connection"));
		if (!result) return;
		if (result.ok) MessageBox.success(`Anmeldung bei Microsoft erfolgreich, Berechtigung Mail.Send vorhanden.\n\n${result.hint ?? ""}`, { title: "Verbindung in Ordnung" });
		else MessageBox.error(result.error ?? "Unbekannter Fehler", { title: "Verbindung fehlgeschlagen" });
	}

	async onSaveAutomatic(): Promise<void> {
		const s = this.model().getProperty("/s") as MailSettingsDto;
		const saved = await this.run(() => put<MailSettingsDto>("mail/automatic", {
			enabled: s.automaticCustomerMails, types: s.automaticTypes.filter((t) => t.enabled).map((t) => t.key),
		}), "Gespeichert");
		if (saved) this.applySettings(saved);
	}

	// ---------- Signatur ----------

	private applySignature(sig: MailSignatureDto): void {
		this.model().setProperty("/sig", { ...sig, placeholderText: sig.placeholders.map((p) => `{{${p.key}}}`).join(", ") });
	}

	onSigChanged(): void {
		clearTimeout(this.previewTimer);
		this.previewTimer = setTimeout(() => void this.refreshPreview(), 600);
	}

	onSigPreview(): void { void this.refreshPreview(); }

	private async refreshPreview(): Promise<void> {
		const sig = this.model().getProperty("/sig") as MailSignatureDto | null;
		if (!sig) return;
		const preview = await post<MailSignaturePreview>("mail/signature/preview", { text: sig.text, html: sig.html, logo: sig.logo }).catch(() => null);
		if (!preview) return;
		this.model().setProperty("/sigPreview", preview);
		this.model().setProperty("/sigPreviewFrame", sandboxedFrame(preview.html, "20rem"));
	}

	async onSaveSignature(): Promise<void> {
		const sig = this.model().getProperty("/sig") as MailSignatureDto;
		const saved = await this.run(() => put<MailSignatureDto>("mail/signature", {
			enabled: sig.enabled, text: sig.text, html: sig.html, logo: sig.logo, allowUserSignatures: sig.allowUserSignatures,
		}), "Signatur gespeichert");
		if (saved) { this.applySignature(saved); void this.refreshPreview(); }
	}

	onResetSignature(): void {
		const sig = this.model().getProperty("/sig") as MailSignatureDto;
		this.model().setProperty("/sig/text", sig.defaultText);
		this.model().setProperty("/sig/html", sig.defaultHtml);
		void this.refreshPreview();
	}

	// ---------- Vorlagen ----------

	onTemplate(e: Event): void {
		const item = e.getParameter("listItem" as never) as unknown as ListItemBase;
		const t = item.getBindingContext("view")?.getObject() as MailTemplateDto;
		this.model().setProperty("/t", { ...t, placeholderText: t.placeholders.map((p) => `{{${p}}}`).join(", ") });
	}

	private current(): MailTemplateDto {
		return this.model().getProperty("/t") as MailTemplateDto;
	}

	private applyTemplate(saved: MailTemplateDto): void {
		const list = (this.model().getProperty("/templates") as MailTemplateDto[]).map((t) => (t.key === saved.key ? saved : t));
		this.model().setProperty("/templates", list);
		this.model().setProperty("/t", { ...saved, placeholderText: saved.placeholders.map((p) => `{{${p}}}`).join(", ") });
	}

	async onSaveTemplate(): Promise<void> {
		const t = this.current();
		const saved = await this.run(() => put<MailTemplateDto>(`mail/templates/${t.key}`, { subject: t.subject, body: t.body }), "Vorlage gespeichert");
		if (saved) this.applyTemplate(saved);
	}

	async onResetTemplate(): Promise<void> {
		const t = this.current();
		if (!await this.confirm("Eigenen Text verwerfen und den Standardtext wiederherstellen?", { action: "Wiederherstellen" })) return;
		const saved = await this.run(() => del<MailTemplateDto>(`mail/templates/${t.key}`), "Standardtext wiederhergestellt");
		if (saved) this.applyTemplate(saved);
	}

	async onRetry(e: Event): Promise<void> {
		const l = (e.getSource() as Control).getBindingContext("view")?.getObject() as MailLogItem;
		await this.run(() => post(`mail/log/${l.id}/retry`), "Wird erneut gesendet");
		setTimeout(() => void this.loadLog(), 3000);
	}
}

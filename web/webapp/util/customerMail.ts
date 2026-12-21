/**
 * E-Mail an Kunden und Beteiligte aus Bauakte und Kundenseite: Empfänger (Kunde, Ansprechpartner, Beteiligte, freie Adresse),
 * Vorlage, Betreff und Text, Anhänge aus der Bauakte, Vorschau mit Signatur und Versand über das E-Mail-Konto.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Input from "sap/m/Input";
import TextArea from "sap/m/TextArea";
import Text from "sap/m/Text";
import Select from "sap/m/Select";
import CheckBox from "sap/m/CheckBox";
import MultiInput from "sap/m/MultiInput";
import Token from "sap/m/Token";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import GroupHeaderListItem from "sap/m/GroupHeaderListItem";
import MessageStrip from "sap/m/MessageStrip";
import Link from "sap/m/Link";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import FlexBox from "sap/m/FlexBox";
import Title from "sap/m/Title";
import HTML from "sap/ui/core/HTML";
import Item from "sap/ui/core/Item";
import ListItem from "sap/ui/core/ListItem";
import MessageBox from "sap/m/MessageBox";
import { ApiError, del, get, post, put, problemMessage } from "./api";
import { dateTime, fileSize } from "./format";
import { showToast } from "./toast";
import type {
	CustomerMailCompose, CustomerMailPreview, CustomerMailSendResponse, MailRecipientOption, MailSenderOption, MailSignaturePreview, MailStatus,
	MyMailSignatureDto,
} from "./infraModels";

/** Status im Versandprotokoll und im Verlauf. */
export const mailStatus: Record<MailStatus, { text: string; state: string }> = {
	queued: { text: "Wird gesendet", state: "Information" },
	sent: { text: "Gesendet", state: "Success" },
	failed: { text: "Fehlgeschlagen", state: "Error" },
	skipped: { text: "Nicht gesendet", state: "Warning" },
};

const escapeAttr = (value: string) => value.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);

/** HTML einer Mail bzw. Signatur abgeschottet anzeigen (iframe ohne Skripte, ohne Zugriff auf die Anwendung). */
export function sandboxedFrame(html: string, height = "24rem"): string {
	return `<iframe class="eoMailFrame" title="Vorschau" sandbox="" referrerpolicy="no-referrer" srcdoc="${escapeAttr(html)}" `
		+ `style="width:100%;height:${height};border:1px solid var(--sapGroup_TitleBorderColor, #d9d9d9);border-radius:0.25rem;background:#fff"></iframe>`;
}

const validAddress = (value: string) => /^[^@\s,;<>"]+@[^@\s,;<>"]+\.[^@\s,;<>"]+$/.test(value.trim());

export interface CustomerMailOptions {
	/** Bauakte bzw. Kunde, aus dem gesendet wird. */
	scope: { kind: "bauakte" | "contact"; id: string };
	/** Vorausgewählte Anhänge (z. B. „file:{id}“ beim Senden eines Dokuments). */
	attachments?: string[];
	/** Vorlage (sonst die Vorgabe des Servers). */
	templateKey?: string;
	onSent?: () => void;
}

function recipientToken(r: { address: string; name?: string | null }): Token {
	const text = r.name && r.name !== r.address ? `${r.name} <${r.address}>` : r.address;
	return new Token({ key: r.address, text });
}

function recipientInput(id: string, options: MailRecipientOption[]): MultiInput {
	const input = new MultiInput(id, {
		width: "100%", showValueHelp: false, showSuggestion: true, placeholder: "Name oder Adresse, mit Enter übernehmen",
		suggestionItems: options.map((o) => new ListItem({ key: o.address, text: `${o.name} <${o.address}>`, additionalText: o.source })),
	});
	input.addValidator((args: { text: string; suggestedToken?: Token; suggestionObject?: ListItem }) => {
		if (args.suggestionObject) {
			const o = options.find((x) => x.address === args.suggestionObject!.getKey());
			if (o) return recipientToken(o);
		}
		const text = args.text.trim();
		const match = options.find((o) => o.address.toLowerCase() === text.toLowerCase());
		if (match) return recipientToken(match);
		if (validAddress(text)) return recipientToken({ address: text });
		// Feldhinweis statt Meldung: der Validator läuft je Eingabe mehrfach (Enter und Verlassen des Felds).
		input.setValueState("Error");
		input.setValueStateText(`„${text}“ ist keine gültige E-Mail-Adresse.`);
		return undefined as unknown as Token;
	});
	input.attachLiveChange(() => { if (input.getValueState() !== "None") input.setValueState("None"); });
	input.attachTokenUpdate(() => input.setValueState("None"));
	return input;
}

const tokens = (input: MultiInput) => input.getTokens().map((t) => {
	const text = t.getText();
	const address = t.getKey();
	const name = text.endsWith(`<${address}>`) ? text.slice(0, -address.length - 2).trim() : null;
	return { address, name: name || null };
});

/** Größe aller Mailfenster: groß, auf schmalen Fenstern (Telefon, kleines Tablet) Vollbild. */
export function mailDialogSize(): { contentWidth?: string; contentHeight?: string; stretch: boolean } {
	// Schmal: Vollbild (siehe .eoMailDialog im Stylesheet), ohne feste Inhaltsgröße.
	if (window.innerWidth < 760) return { stretch: true };
	// Entspricht min(1100px, 92vw); als Pixelwert, weil die Dialoggröße nur einfache CSS-Größen annimmt.
	return { contentWidth: `${Math.min(1100, Math.round(window.innerWidth * 0.92))}px`, contentHeight: "85vh", stretch: false };
}

const senderKinds: Record<MailSenderOption["kind"], string> = { account: "Postfach des Kontos", list: "Firmenadresse", own: "Ihre Adresse" };

/**
 * Feld „Senden als“ mit Anzeige, wohin Antworten gehen. Auswahl nur aus den erlaubten Absendern des Servers.
 * Mit <code>locked</code> (Sign and Confirm) gesperrt und erklärt.
 */
export function senderField(idPrefix: string, senders: MailSenderOption[] | null | undefined, preferred: string | null | undefined,
	options: { locked?: string; replyOverride?: () => string | null } = {}): { control: VBox; value: () => string | null; refresh: () => void } {
	const list = senders ?? [];
	const select = new Select(`${idPrefix}From`, {
		width: "100%", enabled: !options.locked && list.length > 1, forceSelection: true,
		items: list.map((o) => new ListItem({ key: o.address, text: `${o.name} <${o.address}>`, additionalText: senderKinds[o.kind] ?? "" })),
		showSecondaryValues: true,
	});
	const start = list.find((o) => o.address === preferred) ?? list.find((o) => o.isDefault) ?? list[0];
	if (start) select.setSelectedKey(start.address);
	const reply = new Text(`${idPrefix}ReplyTo`).addStyleClass("eoMuted");
	const current = () => list.find((o) => o.address === select.getSelectedKey()) ?? null;
	const refresh = () => {
		const o = current();
		const override = options.replyOverride?.();
		const via = o && !o.sendAs ? " Gesendet wird über das Postfach des E-Mail-Kontos." : "";
		reply.setText(options.locked ?? (o ? `Antworten gehen an: ${override ?? o.replyTo}.${override ? "" : via}` : ""));
	};
	select.attachChange(refresh);
	refresh();
	const control = new VBox({ width: "100%", items: [select, reply] });
	return { control, value: () => (options.locked ? null : select.getSelectedKey() || null), refresh };
}

/** Dialog „Per E-Mail senden“: großes Fenster mit Senden als, Empfängern, Betreff, Text und Anhängen. */
export async function openCustomerMail(options: CustomerMailOptions): Promise<void> {
	const base = options.scope.kind === "bauakte" ? `bauakten/${options.scope.id}` : `contacts/${options.scope.id}`;
	let compose: CustomerMailCompose;
	try {
		compose = await get<CustomerMailCompose>(`${base}/mail/compose`);
	} catch (error) {
		MessageBox.error(problemMessage(error), { title: "E-Mail" });
		return;
	}

	const hint = new MessageStrip({ text: compose.hint ?? "", type: "Warning", showIcon: true, visible: !compose.configured }).addStyleClass("sapUiSmallMarginBottom");
	const to = recipientInput("cmTo", compose.recipients);
	for (const r of compose.recipients.filter((x) => x.preselected)) to.addToken(recipientToken(r));
	const cc = recipientInput("cmCc", compose.recipients);
	const bcc = recipientInput("cmBcc", compose.recipients);
	const template = new Select("cmTemplate", { width: "100%", items: compose.templates.map((t) => new Item({ key: t.key, text: t.name })) });
	const subject = new Input("cmSubject", { width: "100%", maxLength: 300 });
	const body = new TextArea("cmBody", { width: "100%", rows: 14, maxLength: 50000, growing: true }).addStyleClass("eoMailBody");
	const copy = new CheckBox("cmCopy", { text: "Kopie an mich", enabled: !!compose.userEmail });
	const replyMe = new CheckBox("cmReplyMe", { text: "Antworten an mich", enabled: !!compose.userEmail });
	const sender = senderField("cm", compose.senders, compose.defaultSender, {
		replyOverride: () => (replyMe.getSelected() && compose.userEmail ? compose.userEmail : null),
	});
	replyMe.attachSelect(() => sender.refresh());
	const selected = new Set(options.attachments ?? []);
	const list = new List("cmAttachments", { mode: "MultiSelect", includeItemInSelection: true, noDataText: "Keine Dokumente in dieser Bauakte." });
	let group = "";
	for (const a of compose.attachments) {
		if (a.group !== group) { group = a.group; list.addItem(new GroupHeaderListItem({ title: group })); }
		const item = new StandardListItem({
			title: a.name, description: [a.sizeBytes != null ? fileSize(a.sizeBytes) : null, a.createdAt ? dateTime(a.createdAt) : null].filter(Boolean).join(", "),
			icon: a.key.startsWith("report:") ? "sap-icon://pdf-attachment" : "sap-icon://document", selected: selected.has(a.key),
		});
		item.data("key", a.key);
		list.addItem(item);
	}
	const chosen = () => list.getSelectedItems().map((i) => String(i.data("key")));
	const chosenNames = () => compose.attachments.filter((a) => chosen().includes(a.key)).map((a) => a.name);
	const attachmentCount = new Text("cmAttachmentCount").addStyleClass("eoMuted");
	const countAttachments = () => {
		const n = chosen().length;
		attachmentCount.setText(n === 0 ? "Keine Anhänge gewählt" : n === 1 ? "1 Anhang gewählt" : `${n} Anhänge gewählt`);
	};
	list.attachSelectionChange(countAttachments);
	countAttachments();

	const applyTemplate = (key: string) => {
		const t = compose.templates.find((x) => x.key === key);
		if (!t) return;
		subject.setValue(t.subject);
		const names = chosenNames();
		body.setValue(names.length > 0 ? t.body.replace("{{dokumente}}", names.map((n) => `- ${n}`).join("\n")) : t.body);
	};
	const initial = options.templateKey ?? ((options.attachments?.length ?? 0) > 0 ? compose.defaultTemplateKey : compose.templates[0]?.key ?? compose.defaultTemplateKey);
	template.setSelectedKey(initial);
	applyTemplate(initial);
	template.attachChange(() => applyTemplate(template.getSelectedKey()));

	// Kopfzeilen wie in einem Mailprogramm: Beschriftung links, Feld rechts (auf schmalen Fenstern untereinander).
	const row = (label: string, control: import("sap/ui/core/Control").default, required = false, id?: string) =>
		new HBox({ id, width: "100%", alignItems: "Start", wrap: "Wrap", items: [
			new Label({ text: label, labelFor: control, required, width: "7.5rem" }).addStyleClass("eoMailLabel"),
			new VBox({ width: "100%", items: [control] }).addStyleClass("eoMailField"),
		] }).addStyleClass("eoMailRow");

	const bccRow = row("Blindkopie", bcc, false, "cmBccRow");
	bccRow.setVisible(false);
	const showBcc = new Link("cmShowBcc", { text: "Blindkopie (Bcc) hinzufügen", press: () => { bccRow.setVisible(true); showBcc.setVisible(false); } });
	const signatureLink = new Link({ text: "Meine Signatur bearbeiten", visible: compose.canEditOwnSignature, press: () => void openMySignature() });

	const main = new VBox({
		width: "100%",
		items: [
			hint,
			row("Senden als", sender.control),
			row("An", to, true),
			row("Kopie (Cc)", cc),
			bccRow,
			new HBox({ wrap: "Wrap", items: [showBcc, copy, replyMe] }).addStyleClass("eoMailOptions"),
			row("Vorlage", template),
			row("Betreff", subject, true),
			new Label({ text: "Text", labelFor: body, required: true }).addStyleClass("sapUiTinyMarginTop"),
			body,
			new HBox({ wrap: "Wrap", justifyContent: "SpaceBetween", items: [
				new Text({ text: "Die Signatur wird beim Senden automatisch angehängt. {{dokumente}} wird durch die Liste der Anhänge ersetzt." }).addStyleClass("eoMuted"),
				signatureLink,
			] }),
		],
	}).addStyleClass("eoMailMain");
	const side = new VBox({
		visible: options.scope.kind === "bauakte",
		items: [new Title({ text: "Anhänge aus der Bauakte", level: "H3" }), attachmentCount, list],
	}).addStyleClass("eoMailSide");
	const content = new FlexBox("cmLayout", { wrap: "Wrap", alignItems: "Stretch", width: "100%", items: [main, side] }).addStyleClass("eoMailLayout");

	const request = () => ({
		to: tokens(to), cc: tokens(cc), bcc: tokens(bcc), subject: subject.getValue().trim(), body: body.getValue(), attachments: chosen(),
		templateKey: template.getSelectedKey() || null, copyToMe: copy.getSelected(), replyToMe: replyMe.getSelected(), senderAddress: sender.value(),
	});

	const send = new Button("cmSend", {
		text: "Senden", type: "Emphasized", icon: "sap-icon://paper-plane", enabled: compose.configured,
		press: async () => {
			const r = request();
			if (r.to.length === 0) { showToast("Bitte mindestens einen Empfänger angeben.", { type: "warning" }); return; }
			if (!r.subject) { showToast("Bitte einen Betreff angeben.", { type: "warning" }); return; }
			dialog.setBusy(true);
			try {
				const result = await post<CustomerMailSendResponse>(`${base}/mail`, r);
				dialog.close();
				showToast(result.outcome === "queued" ? `E-Mail an ${r.to.map((x) => x.address).join(", ")} wird gesendet` : result.message ?? "Nicht gesendet");
				options.onSent?.();
			} catch (error) {
				MessageBox.error(problemMessage(error), { title: error instanceof ApiError && error.status === 409 ? "E-Mail nicht eingerichtet" : "E-Mail nicht gesendet" });
			} finally {
				dialog.setBusy(false);
			}
		},
	});

	const dialog: Dialog = new Dialog("customerMailDialog", {
		title: options.scope.kind === "bauakte" ? "Per E-Mail senden" : "E-Mail an den Kunden", ...mailDialogSize(), resizable: true, draggable: true,
		initialFocus: to, content: [content],
		buttons: [
			new Button("cmPreview", { text: "Vorschau", icon: "sap-icon://show", press: () => void preview() }),
			send,
			new Button({ text: "Abbrechen", press: () => dialog.close() }),
		],
		afterClose: () => dialog.destroy(),
	}).addStyleClass("sapUiContentPadding eoMailDialog");

	const preview = async () => {
		const r = request();
		const result = await post<CustomerMailPreview>(`${base}/mail/preview`, { subject: r.subject, body: r.body, attachments: r.attachments })
			.catch((error: unknown) => { MessageBox.error(problemMessage(error)); return null; });
		if (!result) return;
		const names = chosenNames();
		const from = (compose.senders ?? []).find((o) => o.address === r.senderAddress);
		const view: Dialog = new Dialog("customerMailPreview", {
			title: "Vorschau", ...mailDialogSize(),
			content: [new VBox({
				items: [
					...(from ? [new Text({ text: `Von: ${from.name} <${from.sendAs ? from.address : compose.senderAddress ?? from.address}>` })] : []),
					new Text({ text: `An: ${r.to.map((x) => x.name ? `${x.name} <${x.address}>` : x.address).join(", ") || "(noch kein Empfänger)"}` }),
					...(r.cc.length > 0 ? [new Text({ text: `Kopie: ${r.cc.map((x) => x.address).join(", ")}` })] : []),
					...(from ? [new Text({ text: `Antworten an: ${r.replyToMe && compose.userEmail ? compose.userEmail : from.replyTo}` })] : []),
					new Text({ text: `Betreff: ${result.subject}` }).addStyleClass("sapUiTinyMarginTop"),
					...(names.length > 0 ? [new Text({ text: `Anhänge: ${names.join(", ")}` }).addStyleClass("sapUiTinyMarginTop")] : []),
					new HTML({ content: sandboxedFrame(result.html, "60vh"), sanitizeContent: false }).addStyleClass("sapUiSmallMarginTop"),
				],
			})],
			endButton: new Button({ text: "Schließen", press: () => view.close() }),
			afterClose: () => view.destroy(),
		}).addStyleClass("sapUiContentPadding eoMailDialog");
		view.open();
	};

	dialog.open();
}

/** Eigene Signatur (Text und HTML) mit Vorschau; ohne eigene Signatur gilt die der Firma. */
export async function openMySignature(): Promise<void> {
	let sig: MyMailSignatureDto;
	try {
		sig = await get<MyMailSignatureDto>("mail/my-signature");
	} catch (error) {
		MessageBox.error(problemMessage(error));
		return;
	}

	const html = new TextArea("msHtml", { width: "100%", rows: 10, value: sig.html, enabled: sig.allowed });
	const text = new TextArea("msText", { width: "100%", rows: 8, value: sig.text, enabled: sig.allowed });
	const frame = new HTML({ sanitizeContent: false, content: sandboxedFrame("", "16rem") });
	let timer: ReturnType<typeof setTimeout> | undefined;
	const refresh = async () => {
		const p = await post<MailSignaturePreview>("mail/my-signature/preview", { text: text.getValue(), html: html.getValue() }).catch(() => null);
		if (p) frame.setContent(sandboxedFrame(p.html, "16rem"));
	};
	const changed = () => { clearTimeout(timer); timer = setTimeout(() => void refresh(), 600); };
	html.attachLiveChange(changed);
	text.attachLiveChange(changed);

	const dialog: Dialog = new Dialog("mySignatureDialog", {
		title: "Meine E-Mail-Signatur", contentWidth: "44rem", resizable: true,
		content: [new VBox({
			items: [
				new MessageStrip({ type: "Information", showIcon: true, text: sig.allowed
					? (sig.customized ? "Sie verwenden eine eigene Signatur." : "Sie verwenden die Signatur der Firma. Änderungen hier gelten nur für Ihre E-Mails.")
					: "Eigene Signaturen sind ausgeschaltet. Es gilt die Signatur der Firma." }).addStyleClass("sapUiSmallMarginBottom"),
				new Label({ text: "Signatur (HTML)", labelFor: html }), html,
				new Label({ text: "Signatur (Text)", labelFor: text }).addStyleClass("sapUiSmallMarginTop"), text,
				new Text({ text: `Platzhalter: ${sig.placeholders.map((p) => `{{${p.key}}}`).join(", ")}` }).addStyleClass("eoMuted sapUiTinyMarginTop"),
				new Label({ text: "Vorschau" }).addStyleClass("sapUiSmallMarginTop"), frame,
			],
		})],
		buttons: [
			new Button({ text: "Speichern", type: "Emphasized", enabled: sig.allowed, press: async () => {
				try {
					await put("mail/my-signature", { text: text.getValue(), html: html.getValue() });
					showToast("Signatur gespeichert");
					dialog.close();
				} catch (error) { MessageBox.error(problemMessage(error)); }
			} }),
			new Button({ text: "Signatur der Firma verwenden", enabled: sig.allowed && sig.customized, press: async () => {
				try {
					await del("mail/my-signature");
					showToast("Es gilt wieder die Signatur der Firma");
					dialog.close();
				} catch (error) { MessageBox.error(problemMessage(error)); }
			} }),
			new Button({ text: "Abbrechen", press: () => dialog.close() }),
		],
		afterClose: () => dialog.destroy(),
	}).addStyleClass("sapUiContentPadding");
	dialog.open();
	void refresh();
}

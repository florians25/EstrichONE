/**
 * Beschreibung mit einfacher Formatierung: fett, kursiv, unterstrichen, Aufzählung, Nummerierung und Link. Eingefügt wird nur
 * Text (keine fremden Formate); der Server bereinigt das HTML zusätzlich (Positivliste) und speichert daneben den reinen Text.
 */
import VBox from "sap/m/VBox";
import OverflowToolbar from "sap/m/OverflowToolbar";
import Button from "sap/m/Button";
import Dialog from "sap/m/Dialog";
import Input from "sap/m/Input";
import Label from "sap/m/Label";
import HTML from "sap/ui/core/HTML";

export interface RichTextField {
	control: VBox;
	/** Bearbeitetes HTML (leer: null). */
	html(): string | null;
	setEnabled(enabled: boolean): void;
}

const escape = (text: string) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

/** Bisherigen reinen Text als HTML übernehmen (Zeilenumbrüche bleiben). */
export const textAsHtml = (text: string | null | undefined): string => escape(text ?? "").replace(/\r?\n/g, "<br>");

export function richTextField(id: string, html: string | null | undefined, plain: string | null | undefined, placeholder = "Beschreibung hinzufügen",
	label = "Beschreibung"): RichTextField {
	const initial = html || textAsHtml(plain);
	let editor: HTMLDivElement | null = null;
	let saved: Range | null = null;
	let enabled = true;
	let pending = initial;
	const area = new HTML(`${id}-area`, {
		preferDOM: true, sanitizeContent: false,
		content: `<div id="${id}-editor" class="eoRichText" contenteditable="true" role="textbox" aria-multiline="true" aria-label="${escape(label)}" data-placeholder="${escape(placeholder)}"></div>`,
		afterRendering: () => {
			const element = document.getElementById(`${id}-editor`) as HTMLDivElement | null;
			if (!element || element === editor) return;
			editor = element;
			editor.innerHTML = pending;
			editor.contentEditable = String(enabled);
			const remember = () => {
				const selection = window.getSelection();
				if (selection?.rangeCount && editor?.contains(selection.anchorNode)) saved = selection.getRangeAt(0).cloneRange();
			};
			editor.addEventListener("keyup", remember);
			editor.addEventListener("mouseup", remember);
			editor.addEventListener("blur", remember);
			editor.addEventListener("input", () => { pending = editor?.innerHTML ?? ""; });
			// Nur Text einfügen: fremde Formate (Word, Webseiten) bleiben draußen.
			editor.addEventListener("paste", (e) => {
				e.preventDefault();
				document.execCommand("insertText", false, e.clipboardData?.getData("text/plain") ?? "");
			});
		},
	});
	const run = (command: string, value?: string) => {
		if (!editor || !enabled) return;
		editor.focus();
		if (saved) {
			const selection = window.getSelection();
			selection?.removeAllRanges();
			selection?.addRange(saved);
		}
		document.execCommand(command, false, value);
		pending = editor.innerHTML;
	};
	const link = () => {
		const address = new Input({ width: "100%", placeholder: "https://…", type: "Url" });
		const dialog = new Dialog({
			title: "Link einfügen", contentWidth: "24rem",
			content: [new VBox({ items: [new Label({ text: "Adresse", labelFor: address }), address] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({
				text: "Einfügen", type: "Emphasized",
				press: () => {
					let url = address.getValue().trim();
					if (url && !/^(https?:|mailto:)/i.test(url)) url = url.includes("@") && !url.includes("/") ? `mailto:${url}` : `https://${url}`;
					dialog.close();
					if (url) run("createLink", url);
				},
			}),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			initialFocus: address,
			afterClose: () => dialog.destroy(),
		});
		dialog.open();
	};
	const tool = (icon: string, tooltip: string, press: () => void) => new Button({ icon, tooltip, type: "Transparent", press });
	const toolbar = new OverflowToolbar({
		content: [
			tool("sap-icon://bold-text", "Fett", () => run("bold")),
			tool("sap-icon://italic-text", "Kursiv", () => run("italic")),
			tool("sap-icon://underline-text", "Unterstrichen", () => run("underline")),
			tool("sap-icon://bullet-text", "Aufzählung", () => run("insertUnorderedList")),
			tool("sap-icon://numbered-text", "Nummerierung", () => run("insertOrderedList")),
			tool("sap-icon://chain-link", "Link einfügen", link),
			tool("sap-icon://text-formatting", "Formatierung entfernen", () => run("removeFormat")),
		],
	}).addStyleClass("eoRichTextBar");
	const control = new VBox({ width: "100%", items: [toolbar, area] }).addStyleClass("eoRichTextField");
	return {
		control,
		html: () => {
			const value = (editor?.innerHTML ?? pending).trim();
			const text = value.replace(/<[^>]*>/g, "").replace(/&nbsp;/g, " ").trim();
			return text ? value : null;
		},
		setEnabled: (value: boolean) => {
			enabled = value;
			toolbar.setVisible(value);
			if (editor) editor.contentEditable = String(value);
		},
	};
}

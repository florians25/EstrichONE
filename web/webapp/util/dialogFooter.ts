/**
 * Zentral für alle Dialoge (Component.init): Knöpfe zum Schließen oder Abbrechen und die Hauptaktion bleiben in der
 * Fußleiste sichtbar und wandern nie in das Überlaufmenü „…“ (Regeln: dialogFooterRules). Gesetzt wird das beim
 * Öffnen, nur für Knöpfe ohne eigene Layoutdaten.
 *
 * Außerdem behält der Cursor nach dem Öffnen seinen Platz: UI5 setzt den Anfangsfokus nach der Öffnungsanimation ein
 * zweites Mal. Wer in dieser Zeit schon in ein anderes Feld gewechselt ist, schriebe sonst im ersten Feld weiter.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import OverflowToolbarLayoutData from "sap/m/OverflowToolbarLayoutData";
import { keepsVisible } from "./dialogFooterRules";

let installed = false;

/** Fußleiste eines Dialogs: Schließen, Abbrechen und Hauptaktion nie im Überlauf. */
export function pinDialogFooter(dialog: Dialog): void {
	const buttons = dialog.getButtons();
	buttons.forEach((button, index) => {
		if (!(button instanceof Button) || button.getLayoutData()) return;
		if (keepsVisible(button.getText(), button.getType(), index === buttons.length - 1)) {
			button.setLayoutData(new OverflowToolbarLayoutData({ priority: "NeverOverflow" }));
		}
	});
}

/** Steht der Cursor schon in einem Eingabefeld innerhalb dieses Elements? */
export function writesIn(root: Element | null): boolean {
	const active = document.activeElement;
	return active !== null && active.matches("input, textarea, [contenteditable=true]") && root !== null && root.contains(active);
}

export function installDialogFooter(): void {
	if (installed) return;
	installed = true;
	const proto = Dialog.prototype as unknown as {
		open: (this: Dialog, ...args: unknown[]) => unknown; _setInitialFocus: (this: Dialog) => void;
	};
	const open = proto.open;
	const setInitialFocus = proto._setInitialFocus;
	proto._setInitialFocus = function (this: Dialog) {
		if (this.isOpen() && writesIn(this.getDomRef())) return;
		setInitialFocus.call(this);
	};
	proto.open = function (this: Dialog, ...args: unknown[]) {
		try {
			pinDialogFooter(this);
		} catch {
			// Die Fußleiste ist Komfort; das Öffnen darf daran nie scheitern.
		}
		return open.apply(this, args);
	};
}

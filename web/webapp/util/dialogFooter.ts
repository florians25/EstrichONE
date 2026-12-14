/**
 * Zentral für alle Dialoge (Component.init): Knöpfe zum Schließen oder Abbrechen und die Hauptaktion bleiben in der
 * Fußleiste sichtbar und wandern nie in das Überlaufmenü „…“ (Regeln: dialogFooterRules). Gesetzt wird das beim
 * Öffnen, nur für Knöpfe ohne eigene Layoutdaten.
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

export function installDialogFooter(): void {
	if (installed) return;
	installed = true;
	const proto = Dialog.prototype as unknown as { open: (this: Dialog, ...args: unknown[]) => unknown };
	const open = proto.open;
	proto.open = function (this: Dialog, ...args: unknown[]) {
		try {
			pinDialogFooter(this);
		} catch {
			// Die Fußleiste ist Komfort; das Öffnen darf daran nie scheitern.
		}
		return open.apply(this, args);
	};
}

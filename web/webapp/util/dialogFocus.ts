/**
 * Eingaben vor dem Ende der Öffnungsanimation nicht unterbrechen. sap.m.Dialog setzt den Fokus erst, wenn das Öffnen
 * abgeschlossen ist, auf sein Startfeld (initialFocus). Wer schneller ist und schon in ein anderes Feld tippt, sprang sonst
 * mitten in der Eingabe ins Startfeld zurück, und der Rest des Textes landete dort (z. B. „Wohnbau Süd GmbHBauleitung“ im
 * Feld Firma). Steht der Fokus vor dem Ende des Öffnens schon in einem Feld des Dialogs, wird dieses Feld zum Startfeld:
 * Der Dialog fokussiert dann dasselbe Feld, und nichts springt.
 */
import type Dialog from "sap/m/Dialog";
import Element from "sap/ui/core/Element";

export function keepEarlyFocus(dialog: Dialog): void {
	let opened = false;
	dialog.attachBeforeOpen(() => { opened = false; });
	dialog.attachAfterOpen(() => { opened = true; });
	dialog.attachBrowserEvent("focusin", (event: FocusEvent) => {
		if (opened || !(event.target instanceof HTMLElement)) return;
		const control = Element.closestTo(event.target);
		// Ohne Neuzeichnen: nur die Zuordnung ändern.
		if (control && control !== dialog) dialog.setAssociation("initialFocus", control, true);
	});
}

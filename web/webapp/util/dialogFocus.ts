/**
 * Eingaben vor dem Ende der Öffnungsanimation behalten. sap.m.Dialog setzt den Fokus erst, wenn das Öffnen abgeschlossen ist,
 * auf das Startfeld (initialFocus). Wer schneller tippt (oder ein automatischer Test), landet sonst mitten in der Eingabe
 * wieder im Startfeld, und der Rest des Textes wird dort angehängt (z. B. „Wohnbau Süd GmbHBauleitung“ im Feld Firma).
 * Hat jemand vor dem Ende des Öffnens schon in ein Feld getippt, bleibt der Fokus dort.
 */
import type Dialog from "sap/m/Dialog";

export function keepEarlyInputFocus(dialog: Dialog): void {
	let opened = false;
	let typedIn: HTMLElement | null = null;
	dialog.attachBrowserEvent("input", (event: Event) => {
		if (!opened && event.target instanceof HTMLElement) typedIn = event.target;
	});
	dialog.attachBeforeOpen(() => {
		opened = false;
		typedIn = null;
	});
	dialog.attachAfterOpen(() => {
		opened = true;
		const target = typedIn;
		typedIn = null;
		if (target && target.isConnected && document.activeElement !== target) {
			target.focus();
			if (target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement) {
				const end = target.value.length;
				try {
					target.setSelectionRange(end, end);
				} catch {
					// Nicht jedes Eingabefeld kennt eine Auswahl (z. B. type="email").
				}
			}
		}
	});
}

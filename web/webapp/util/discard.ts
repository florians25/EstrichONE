/** Rückfrage, bevor ein Fenster mit geänderten Angaben geschlossen wird (Abbrechen und Escape). */
import type Dialog from "sap/m/Dialog";
import MessageBox from "sap/m/MessageBox";

export interface DiscardGuard {
	/** Schließt sofort, wenn nichts geändert wurde, sonst nach Rückfrage. */
	cancel(): void;
	/** Aktueller Stand gilt als gespeichert. */
	saved(): void;
}

/**
 * `snapshot` liefert den Stand der Eingaben. Gefragt wird nur, wenn er sich geändert hat und die Person im Fenster selbst etwas
 * getippt oder angeklickt hat (nachgeladene Vorgaben allein zählen nicht).
 */
export function guardDiscard(dialog: Dialog, snapshot: () => string): DiscardGuard {
	let start = snapshot();
	let touched = false;
	let asking = false;
	const touch = () => { touched = true; };
	dialog.attachBrowserEvent("input", touch);
	dialog.attachBrowserEvent("mousedown", (event: Event) => {
		if (!(event.target as Element | null)?.closest?.(".sapMDialogFooter")) touch();
	});
	dialog.attachBrowserEvent("keydown", (event: KeyboardEvent) => {
		if (!["Escape", "Tab", "Shift"].includes(event.key)) touch();
	});
	const guard: DiscardGuard = {
		cancel: () => {
			if (asking) return;
			if (!touched || snapshot() === start) {
				dialog.close();
				return;
			}
			asking = true;
			MessageBox.warning("Ihre Eingaben sind noch nicht gespeichert. Trotzdem schließen?", {
				title: "Eingaben verwerfen", actions: ["Verwerfen", "Weiter bearbeiten"], emphasizedAction: "Weiter bearbeiten", initialFocus: "Weiter bearbeiten",
				onClose: (action: string) => {
					asking = false;
					if (action === "Verwerfen") dialog.close();
				},
			});
		},
		saved: () => {
			start = snapshot();
			touched = false;
		},
	};
	dialog.setEscapeHandler((escape) => {
		// Das Fenster selbst nie direkt schließen; darüber entscheidet die Rückfrage.
		escape.reject();
		guard.cancel();
	});
	return guard;
}

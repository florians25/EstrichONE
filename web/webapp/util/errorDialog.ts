import MessageBox from "sap/m/MessageBox";
import { ApiError, errorDetails, problemMessage, shortRequestId } from "./api";
import { showToast } from "./toast";

const COPY = "Details kopieren";

/**
 * Fehlermeldung als Dialog (gemeinsam für alle Seiten, BaseController.showError). Serverfehler (5xx) nennen die Fehlernummer
 * und bieten „Details kopieren“ an: Zeitpunkt, Status, Fehlernummer und Seite, damit die Administration den Eintrag im
 * Server-Log findet. Keine technischen Einzelheiten im Text.
 */
export function showProblem(error: unknown, title: string): void {
	const message = problemMessage(error);
	if (!(error instanceof ApiError) || error.status < 500 || error.code === "MAINTENANCE") {
		MessageBox.error(message, { title });
		return;
	}
	const number = shortRequestId(error.requestId);
	const text = number ? `${message}\n\nFehlernummer: ${number}` : message;
	MessageBox.error(text, {
		title,
		actions: [COPY, MessageBox.Action.CLOSE],
		emphasizedAction: MessageBox.Action.CLOSE,
		onClose: (action: string | null) => {
			if (action !== COPY) return;
			const details = errorDetails(error, window.location.pathname);
			// Ohne Zwischenablage (unsicherer Ursprung, Rechte verweigert): Details zum Abschreiben zeigen.
			const fallback = () => MessageBox.information(details, { title: "Details zum Fehler" });
			if (!navigator.clipboard) {
				fallback();
				return;
			}
			navigator.clipboard.writeText(details).then(() => showToast("Details kopiert"), fallback);
		},
	});
}

/**
 * Angaben einer Materialanforderung für die Anzeige (Bauakte und Disposition): Lieferart, Verlauf des Stands, Foto.
 * Ohne UI5-Abhängigkeit, in Vitest geprüft.
 */
import type { MaterialDeliveryMode, MaterialRequestLine } from "./models";

export const deliveryModes: { key: MaterialDeliveryMode; text: string }[] = [
	{ key: "site", text: "Lieferung auf die Baustelle" },
	{ key: "pickup", text: "Abholung im Lager" },
];

export function deliveryModeText(mode: MaterialDeliveryMode | null | undefined): string {
	return mode === "pickup" ? "Abholung im Lager" : "Lieferung auf die Baustelle";
}

/** Verlauf je Eintrag in einer Zeile: „21.12.2026, 07:42: Angefordert (Name)“, Vermerk dahinter. Leer ohne Verlauf. */
export function historyLines(line: Pick<MaterialRequestLine, "history">): string[] {
	return (line.history ?? []).map((e) => {
		const at = new Intl.DateTimeFormat("de-DE", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" }).format(new Date(e.at));
		const who = e.byName ? ` (${e.byName})` : "";
		return `${at}: ${e.statusText}${who}${e.note ? `, ${e.note}` : ""}`;
	});
}

/** Vorschau des Fotos (Anzeigegröße) bzw. leer. */
export function photoUrl(line: Pick<MaterialRequestLine, "photoFileId">): string {
	return line.photoFileId ? `/api/v1/files/${line.photoFileId}/content?variant=display` : "";
}

/** Stundenzettel: Dateien laden (PDF, Excel) mit Fehlermeldung statt leerer Seite. */
import { getBlob, type Query } from "./api";

/** Datei vom Server laden und unter dem angegebenen Namen speichern. */
export async function downloadBlob(path: string, query: Query, fileName: string): Promise<void> {
	const blob = await getBlob(path, query);
	const url = URL.createObjectURL(blob);
	const link = document.createElement("a");
	link.href = url;
	link.download = fileName;
	document.body.appendChild(link);
	link.click();
	link.remove();
	setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

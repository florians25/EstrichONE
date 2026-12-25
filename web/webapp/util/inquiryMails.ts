/** Freigabe der Eingangsbestätigung an Kunden (automatische E-Mails sind ab Werk aus). */
import { get, put } from "./api";

interface Availability { configured: boolean; automaticEnabled: boolean; automaticTypes: string[] }
const TYPE = "inquiries";

/** true = Bestätigungen gehen hinaus, false = noch gesperrt, null = nicht feststellbar. */
export async function inquiryMailsAllowed(): Promise<boolean | null> {
	const a = await get<Availability>("mail/availability").catch(() => null);
	return a && a.configured && a.automaticEnabled && a.automaticTypes.includes(TYPE);
}

/** Welche Arten nach der Freigabe eingeschaltet sind: War der Hauptschalter aus, nur die Eingangsbestätigung, nie weitere Arten nebenbei. */
export function typesAfterAllowing(a: Pick<Availability, "automaticEnabled" | "automaticTypes">): string[] {
	return a.automaticEnabled ? [...new Set([...a.automaticTypes, TYPE])] : [TYPE];
}

export async function allowInquiryMails(confirm: (text: string, options: { title: string; action: string }) => Promise<boolean>): Promise<boolean> {
	const a = await get<Availability>("mail/availability");
	if (!a.configured) {
		await confirm("Es ist noch kein E-Mail-Konto eingerichtet. Richten Sie es zuerst unter System, E-Mail ein.", { title: "E-Mail-Konto fehlt", action: "Verstanden" });
		return false;
	}
	if (!(await confirm("Kunden erhalten dann automatisch eine Bestätigung, sobald sie ein Webformular absenden. Andere automatische E-Mails bleiben unverändert. Ausschalten können Sie es jederzeit unter System, E-Mail.",
		{ title: "Eingangsbestätigung freigeben", action: "Freigeben" }))) return false;
	await put("mail/automatic", { enabled: true, types: typesAfterAllowing(a) });
	return true;
}

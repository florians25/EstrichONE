/** Freigabe von Eingangsbestätigung und Nachricht bei neuem Stand an Kunden (automatische E-Mails sind ab Werk aus). */
import { get, put } from "./api";

interface Availability { configured: boolean; automaticEnabled: boolean; automaticTypes: string[] }
export type InquiryMailType = "inquiries" | "inquiryUpdates";
const TYPE = "inquiries";
const texts: Record<InquiryMailType, { title: string; text: string }> = {
	inquiries: { title: "Eingangsbestätigung freigeben", text: "Kunden erhalten dann automatisch eine Bestätigung, sobald sie ein Webformular absenden." },
	inquiryUpdates: { title: "Benachrichtigung freigeben", text: "Kunden erhalten dann automatisch eine E-Mail, wenn ihre Anfrage in Bearbeitung, übernommen oder abgeschlossen ist. Das gilt für alle Anfragen aus Webformularen und mit Kundenportal." },
};

/** true = Bestätigungen gehen hinaus, false = noch gesperrt, null = nicht feststellbar. */
export async function inquiryMailsAllowed(): Promise<boolean | null> {
	const a = await get<Availability>("mail/availability").catch(() => null);
	return a && a.configured && a.automaticEnabled && a.automaticTypes.includes(TYPE);
}

/** Welche Arten nach der Freigabe eingeschaltet sind: War der Hauptschalter aus, nur die freigegebene, nie weitere Arten nebenbei. */
export function typesAfterAllowing(a: Pick<Availability, "automaticEnabled" | "automaticTypes">, type: InquiryMailType = TYPE): string[] {
	return a.automaticEnabled ? [...new Set([...a.automaticTypes, type])] : [type];
}

export async function allowInquiryMails(confirm: (text: string, options: { title: string; action: string }) => Promise<boolean>, type: InquiryMailType = TYPE): Promise<boolean> {
	const a = await get<Availability>("mail/availability");
	if (!a.configured) {
		await confirm("Es ist noch kein E-Mail-Konto eingerichtet. Richten Sie es zuerst unter System, E-Mail ein.", { title: "E-Mail-Konto fehlt", action: "Verstanden" });
		return false;
	}
	if (!(await confirm(`${texts[type].text} Andere automatische E-Mails bleiben unverändert. Ausschalten können Sie es jederzeit unter System, E-Mail.`,
		{ title: texts[type].title, action: "Freigeben" }))) return false;
	await put("mail/automatic", { enabled: true, types: typesAfterAllowing(a, type) });
	return true;
}

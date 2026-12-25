import JSONModel from "sap/ui/model/json/JSONModel";
import type View from "sap/ui/core/mvc/View";

/** Kontaktdaten des Betriebs, wie sie Kunden und Subunternehmer sehen. */
export interface CompanyContact {
	name: string; street: string | null; postalCode: string | null; city: string | null; phone: string | null; email: string | null; website?: string | null;
}

/** Anzeige der Kontaktdaten: Anschrift in Zeilen, Telefon und E-Mail als Verweis. */
export function contactView(c: CompanyContact | null | undefined, subject = ""): Record<string, string | boolean> {
	const place = [c?.postalCode, c?.city].filter(Boolean).join(" ");
	return {
		visible: !!c?.name, name: c?.name ?? "", address: [c?.street, place].filter(Boolean).join("\n"),
		phone: c?.phone ?? "", phoneHref: c?.phone ? `tel:${c.phone.replace(/[^\d+]/g, "")}` : "",
		email: c?.email ?? "", emailHref: c?.email ? `mailto:${c.email}${subject ? `?subject=${encodeURIComponent(subject)}` : ""}` : "",
	};
}

/** Setzt das Modell „kontakt“ für das Fragment CompanyContact. */
export function setCompanyContact(view: View, c: CompanyContact | null | undefined, subject = ""): void {
	view.setModel(new JSONModel(contactView(c, subject)), "kontakt");
}

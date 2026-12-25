import JSONModel from "sap/ui/model/json/JSONModel";
import type View from "sap/ui/core/mvc/View";
import { contactView, type CompanyContact } from "./contactView";

export type { CompanyContact };

/** Setzt das Modell „kontakt“ für das Fragment CompanyContact. */
export function setCompanyContact(view: View, c: CompanyContact | null | undefined, subject = ""): void {
	view.setModel(new JSONModel(contactView(c, subject)), "kontakt");
}

import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get, post, put } from "../../util/api";
import { openForm } from "../../util/forms";
import { decimals, normStatus, type NormEdition } from "../../util/measurements";

/** Verwaltung, Normenverzeichnis: Ausgaben mit Stand (gültig, Entwurf, zurückgezogen) und Abrechnungsregeln. @namespace estrichone.controller.admin */
export default class Norms extends BaseController {
	onInit(): void {
		this.local({ busy: false, norms: [] });
	}

	onRouteMatched(): void {
		void this.load();
	}

	private async load(): Promise<void> {
		this.model().setProperty("/busy", true);
		const norms = await this.run(() => get<NormEdition[]>("norms"));
		this.model().setProperty("/busy", false);
		this.model().setProperty("/norms", (norms ?? []).map((n) => ({
			...n, statusText: normStatus[n.status].text, statusState: normStatus[n.status].state,
			limits: n.openingLimit === null || n.interruptionLimit === null ? "" : `Aussparung bis ${decimals(n.openingLimit)} m², Unterbrechung bis ${decimals(n.interruptionLimit)} m`,
		})));
	}

	private async form(norm: NormEdition | null): Promise<void> {
		const fixed = norm?.builtIn === true;
		const saved = await openForm<NormEdition>({
			title: norm ? `${norm.standard}:${norm.edition}` : "Neue Ausgabe aufnehmen",
			intro: norm ? undefined : "Jede Ausgabe ist ein eigener Eintrag. Eine neue Ausgabe ändert bestehende Aufmaße nicht.",
			initial: norm ? { ...norm } : { status: "valid" },
			fields: [
				{ key: "standard", label: "Norm", required: true, maxLength: 60, placeholder: "ATV DIN 18353", editable: !norm },
				{ key: "edition", label: "Ausgabe", required: true, maxLength: 7, placeholder: "2026-12", editable: !norm,
					validate: (v) => (/^\d{4}(-\d{2})?$/.test(String(v ?? "")) ? null : "Bitte als Jahr und Monat angeben, z. B. 2026-12.") },
				{ key: "title", label: "Titel", required: true, maxLength: 200 },
				{ key: "status", label: "Stand", type: "select", required: true, options: Object.entries(normStatus).map(([key, s]) => ({ key, text: s.text })) },
				{ key: "openingLimit", label: "Aussparung übermessen bis (m²)", type: "number", unit: "m²", min: 0, max: 100, editable: !fixed,
					help: "Nur für Abrechnungsnormen ausfüllen, je einzelner Aussparung." },
				{ key: "interruptionLimit", label: "Unterbrechung übermessen bis (m)", type: "number", unit: "m", min: 0, max: 100, editable: !fixed },
				{ key: "note", label: "Hinweis und Quelle", type: "textarea", rows: 3, maxLength: 1000 },
			],
			submit: (v) => {
				const body = { standard: v.standard, edition: v.edition, title: v.title, status: v.status, note: v.note || null, openingLimit: v.openingLimit ?? null, interruptionLimit: v.interruptionLimit ?? null };
				return norm ? put<NormEdition>(`norms/${norm.id}`, body) : post<NormEdition>("norms", body);
			},
		});
		if (saved) {
			this.toast("Normenverzeichnis gespeichert.");
			await this.load();
		}
	}

	onNew(): void {
		void this.form(null);
	}

	onEdit(event: Event): void {
		void this.form((event.getSource() as Control).getBindingContext("view")?.getObject() as NormEdition);
	}
}

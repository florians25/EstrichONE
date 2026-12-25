import { describe, expect, it } from "vitest";
import { closedView, closureState } from "../webapp/util/portalClosure";

const base = { message: null, isMaintenance: true, forms: true, inquiries: true, approvals: true, subcontractors: false };
const now = Date.parse("2026-02-02T10:00:00Z");

describe("Sperre des Kundenportals", () => {
	it("unterscheidet geöffnet, geplant, gesperrt und abgelaufen", () => {
		expect(closureState(null, now)).toMatchObject({ has: false, running: false, text: "Geöffnet", detail: "" });
		expect(closureState({ ...base, startsAt: "2026-02-02T11:00:00Z", endsAt: null }, now)).toMatchObject({ has: true, running: false, text: "Sperre geplant" });
		const active = closureState({ ...base, message: "Betriebsurlaub", startsAt: "2026-02-02T09:00:00Z", endsAt: null }, now);
		expect(active).toMatchObject({ running: true, text: "Gesperrt" });
		expect(active.detail).toContain("bis auf Weiteres. Bereiche: Webformulare, Kundenportal, Freigabelinks. Betriebsurlaub");
		expect(closureState({ ...base, startsAt: "2026-02-01T09:00:00Z", endsAt: "2026-02-02T09:00:00Z" }, now).has).toBe(false);
	});

	it("zeigt Kunden Titel, Nachricht, Ende und Kontakt", () => {
		const view = closedView({ title: "Wartungsarbeiten", detail: "Wir sind bald zurück.", endsAt: "2026-02-02T12:00:00Z",
			contact: { name: "Estrichbau Muster", street: null, postalCode: null, city: null, phone: "0871 12345", email: "info@firma.example" } });
		expect(view).toMatchObject({ page: true, title: "Wartungsarbeiten", text: "Wir sind bald zurück." });
		expect(view.until).toMatch(/^Voraussichtlich wieder verfügbar ab 0?2\./);
		expect(view.contact.phoneHref).toBe("tel:087112345");
		expect(closedView(undefined)).toMatchObject({ title: "Vorübergehend geschlossen", until: "" });
	});
});

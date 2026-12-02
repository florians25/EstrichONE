import { describe, expect, it } from "vitest";
import {
	appointmentText, areasText, day, periodText, portalFileUrl, shareableDocument, shareState, siteAddress,
} from "../webapp/util/subcontractors";
import { modulesOfPath, filterPermissions } from "../webapp/util/modules";

const share = {
	showPlans: true, showDocuments: false, showInfo: true, showAppointments: true, showPhotos: false, allowUpload: true, allowMessages: false,
	documentFileIds: [] as string[],
};

describe("Subunternehmerportal", () => {
	it("beschreibt den Zeitraum einer Freigabe", () => {
		expect(periodText(null, null)).toBe("unbefristet");
		expect(periodText("2026-12-01", null)).toBe("ab 01.12.2026");
		expect(periodText(null, "2027-01-31")).toBe("bis 31.01.2027");
		expect(periodText("2026-12-01", "2027-01-31")).toBe("01.12.2026 bis 31.01.2027");
		expect(day("2026-03-05T10:00:00Z")).toBe("05.03.2026");
	});

	it("nennt die freigegebenen Bereiche", () => {
		expect(areasText(share)).toBe("Pläne, Infos und Hinweise, Termine, Upload");
		expect(areasText({ ...share, showDocuments: true, documentFileIds: ["a", "b"] })).toContain("Dokumente (2)");
		expect(areasText({ ...share, showPlans: false, showInfo: false, showAppointments: false, allowUpload: false }))
			.toBe("nur Adresse und Ansprechpartner");
	});

	it("unterscheidet geplante, aktive und abgelaufene Freigaben", () => {
		const today = new Date(2026, 11, 2);
		expect(shareState({ validFrom: "2026-12-10", validUntil: null, active: false }, today).text).toBe("Geplant");
		expect(shareState({ validFrom: null, validUntil: "2026-12-01", active: false }, today).text).toBe("Abgelaufen");
		expect(shareState({ validFrom: "2026-12-02", validUntil: "2026-12-02", active: true }, today)).toEqual({ text: "Aktiv", state: "Success" });
	});

	it("formatiert Termine und Adressen", () => {
		expect(appointmentText({ date: "2026-12-07", endDate: null, startTime: "07:30:00", endTime: "16:00:00" })).toBe("Mo. 07.12.2026, 07:30 bis 16:00 Uhr");
		expect(appointmentText({ date: "2026-12-07", endDate: "2026-12-09", startTime: "07:30:00", endTime: null })).toBe("07.12.2026 bis 09.12.2026, ab 07:30 Uhr");
		expect(siteAddress({ street: "Hauptstraße 1", postalCode: "84028", city: "Landshut" })).toBe("Hauptstraße 1, 84028 Landshut");
		expect(siteAddress({ street: null, postalCode: null, city: null })).toBe("");
	});

	it("gibt Belege mit Preisen nicht frei und baut Dateiadressen", () => {
		expect(shareableDocument("invoice")).toBe(false);
		expect(shareableDocument("offer")).toBe(false);
		expect(shareableDocument("order")).toBe(false);
		expect(shareableDocument("plan")).toBe(true);
		expect(shareableDocument(null)).toBe(true);
		expect(portalFileUrl("s", "f", "thumb")).toBe("/api/v1/portal/sites/s/files/f/content?variant=thumb");
		expect(portalFileUrl("s", "f", "download")).toBe("/api/v1/portal/sites/s/files/f/content?download=true");
	});

	it("blendet die Verwaltung aus, solange das Modul aus ist", () => {
		expect(modulesOfPath("/verwaltung/subunternehmer/123")).toEqual(["subcontractors"]);
		expect(filterPermissions({ subcontractors: false }, ["subcontractors.manage", "bauakten.read"])).toEqual(["bauakten.read"]);
		expect(filterPermissions({ subcontractors: true }, ["subcontractors.manage"])).toEqual(["subcontractors.manage"]);
	});
});

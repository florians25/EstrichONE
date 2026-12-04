import { describe, expect, it } from "vitest";
import { pdfFrame, reportUrl } from "../webapp/util/serverPdf";

describe("Druckseiten mit Server-PDF", () => {
	it("Baustellenbericht mit Zeitraum, ohne Fotos", () => {
		const url = reportUrl("b1", "bericht", new URLSearchParams("von=2026-11-01&bis=2026-11-30&fotos=0"));
		expect(url).toBe("/api/v1/bauakten/b1/report.pdf?parts=uebersicht%2Craeume%2Ctagebuch%2Cpruefungen%2Cmaengel&from=2026-11-01&to=2026-11-30");
	});

	it("Abnahme-Vordruck und Bauaktenblatt", () => {
		expect(reportUrl("b1", "abnahme", new URLSearchParams())).toBe("/api/v1/bauakten/b1/acceptance-form.pdf");
		expect(reportUrl("b1", "blatt", new URLSearchParams())).toBe("/api/v1/bauakten/b1/report.pdf?parts=uebersicht,raeume&maxPhotos=0");
	});

	it("maskiert Titel und Adresse im eingebetteten PDF", () => {
		expect(pdfFrame("/x?a=1&b=2", "Bestellung <1>")).toBe('<iframe class="eoPrintPdf" title="Bestellung &lt;1&gt;" src="/x?a=1&amp;b=2"></iframe>');
	});
});

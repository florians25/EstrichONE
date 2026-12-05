import { afterEach, describe, expect, it, vi } from "vitest";
import { openPdf, pdfFrame, reportUrl } from "../webapp/util/serverPdf";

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

describe("PDF im neuen Tab", () => {
	afterEach(() => vi.unstubAllGlobals());

	const fakeTab = () => ({ opener: {} as unknown, location: { replace: vi.fn() }, close: vi.fn() });

	it("öffnet den Tab sofort im Klick und lädt das PDF erst mit frischer Sitzung", async () => {
		const tab = fakeTab();
		const open = vi.fn(() => tab);
		vi.stubGlobal("open", open);
		let ready!: () => void;
		const session = new Promise<void>((resolve) => { ready = resolve; });

		expect(openPdf("/api/v1/purchases/vouchers/v1/document", () => session)).toBe(true);
		expect(open).toHaveBeenCalledWith("", "_blank"); // synchron, damit kein Popup-Blocker greift
		expect(tab.opener).toBeNull();
		expect(tab.location.replace).not.toHaveBeenCalled();

		ready();
		await session;
		await Promise.resolve();
		expect(tab.location.replace).toHaveBeenCalledWith("/api/v1/purchases/vouchers/v1/document");
	});

	it("schließt den Tab, wenn die Sitzung nicht erneuert werden kann", async () => {
		const tab = fakeTab();
		vi.stubGlobal("open", vi.fn(() => tab));
		openPdf("/api/v1/x.pdf", () => Promise.reject(new Error("abgemeldet")));
		await new Promise((resolve) => setTimeout(resolve, 0));
		expect(tab.close).toHaveBeenCalled();
		expect(tab.location.replace).not.toHaveBeenCalled();
	});

	it("meldet einen blockierten Tab", () => {
		vi.stubGlobal("open", vi.fn(() => null));
		expect(openPdf("/api/v1/x.pdf", () => Promise.resolve())).toBe(false);
	});
});

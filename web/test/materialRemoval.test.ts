import { describe, expect, it } from "vitest";
import { bulkRemoveDetails, bulkRemoveQuestion, bulkRemoveSummary, chunks } from "../webapp/util/materialRemoval";

describe("Artikel mehrfach löschen", () => {
	it("nennt die Anzahl in der Bestätigung", () => {
		expect(bulkRemoveQuestion(25, false)).toMatch(/^25 Artikel löschen\?/);
		expect(bulkRemoveQuestion(1, false)).toMatch(/^1 Artikel löschen\?/);
		expect(bulkRemoveQuestion(312, true)).toMatch(/^Alle 312 Artikel der Liste löschen\?/);
		expect(bulkRemoveQuestion(3, false)).toContain("inaktiv gesetzt");
	});

	it("fasst gelöschte und inaktiv gesetzte Artikel zusammen", () => {
		expect(bulkRemoveSummary({ deleted: 20, deactivated: 5, notFound: 0 })).toBe("20 Artikel gelöscht, 5 Artikel inaktiv gesetzt (in Verwendung)");
		expect(bulkRemoveSummary({ deleted: 3, deactivated: 0, notFound: 1 })).toBe("3 Artikel gelöscht, 1 Artikel nicht mehr vorhanden");
		expect(bulkRemoveSummary({ deleted: 0, deactivated: 0, notFound: 0 })).toBe("0 Artikel gelöscht");
	});

	it("listet inaktiv gesetzte Artikel mit Grund, gekürzt", () => {
		const items = Array.from({ length: 4 }, (_, i) => ({ id: String(i), name: `Artikel ${i}`, action: "deactivated" as const, reason: "Verwendet in Bestellungen" }));
		expect(bulkRemoveDetails([...items, { id: "x", name: "Weg", action: "deleted", reason: null }], 2))
			.toBe("Artikel 0: Verwendet in Bestellungen\nArtikel 1: Verwendet in Bestellungen\nund 2 weitere");
	});

	it("teilt große Auswahlen", () => {
		expect(chunks([1, 2, 3, 4, 5], 2)).toEqual([[1, 2], [3, 4], [5]]);
		expect(chunks([], 2)).toEqual([]);
	});
});

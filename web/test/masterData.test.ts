import { describe, expect, it } from "vitest";
import { dropIndex, hitText, keyOf, masterDataEntries, moveTo, renumber, searchMasterData, uniqueKey } from "../webapp/util/masterData";

const base = { lists: ["screedType", "objectType", "bodenbelag"], inspections: true, has: () => true, reachable: () => true };

describe("Stammdaten: Übersicht", () => {
	it("zeigt bekannte und eigene Wertelisten, Formulare, Vorlagen und Verweise in Gruppen", () => {
		const entries = masterDataEntries(base);
		expect(entries.filter((e) => e.group === "lists").map((e) => e.title)).toContain("Estricharten");
		expect(entries.find((e) => e.list === "bodenbelag")).toMatchObject({ title: "bodenbelag", description: "Eigene Werteliste" });
		expect(entries.filter((e) => e.group === "forms").map((e) => e.key)).toEqual(["formular-basisdaten", "wichtigste-angaben", "formular-erstbegehung"]);
		expect(entries.find((e) => e.key === "material")).toMatchObject({ kind: "link", path: "/material" });
	});

	it("blendet das Formular Erstbegehung ohne Modul und Verweise ohne Recht oder Modul aus", () => {
		const entries = masterDataEntries({ ...base, inspections: false, has: (p) => p !== "materials.read", reachable: (p) => !p.startsWith("/planung") });
		expect(entries.some((e) => e.key === "formular-erstbegehung")).toBe(false);
		expect(entries.some((e) => e.key === "material" || e.key === "kolonnen")).toBe(false);
		expect(entries.some((e) => e.key === "module")).toBe(true);
	});
});

describe("Stammdaten: Suche über alle Stammdaten", () => {
	const entries = masterDataEntries(base);
	it("findet Namen, Beschreibungen und Inhalte ohne Rücksicht auf Groß- und Kleinschreibung und Umlaute", () => {
		const contents = { "liste-screedType": ["Zementestrich (CT) CT", "Calciumsulfat-Fließestrich (CAF) CAF"] };
		const hits = searchMasterData(entries, "caf", contents);
		expect(hits.map((h) => h.key)).toEqual(["liste-screedType"]);
		expect(hitText(hits[0])).toBe("1 Treffer: Calciumsulfat-Fließestrich (CAF) CAF");
		expect(searchMasterData(entries, "dammung").map((h) => h.key)).toContain("liste-insulation");
		expect(searchMasterData(entries, "").length).toBe(entries.length);
	});

	it("kürzt viele Treffer", () => {
		const hits = searchMasterData(entries, "a", { "liste-objectType": ["a1", "a2", "a3", "a4", "a5"] });
		expect(hitText(hits.find((h) => h.key === "liste-objectType")!)).toBe("5 Treffer: a1, a2, a3 und 2 weitere");
	});
});

describe("Stammdaten: Sortieren und Schlüssel", () => {
	it("verschiebt per Pfeil und per Drag and Drop", () => {
		expect(moveTo(["a", "b", "c"], 0, 2)).toEqual(["b", "c", "a"]);
		expect(moveTo(["a", "b", "c"], 0, 5)).toEqual(["a", "b", "c"]);
		expect(dropIndex(0, 2, "After")).toBe(2);
		expect(dropIndex(0, 2, "Before")).toBe(1);
		expect(dropIndex(2, 0, "Before")).toBe(0);
		expect(dropIndex(2, 0, "After")).toBe(1);
	});

	it("zählt die Reihenfolge neu und meldet nur geänderte Einträge", () => {
		const items = [{ id: 1, sortOrder: 10 }, { id: 2, sortOrder: 5 }, { id: 3, sortOrder: 30 }];
		expect(renumber(items).map((i) => i.id)).toEqual([2]);
		expect(items.map((i) => i.sortOrder)).toEqual([10, 20, 30]);
	});

	it("bildet eindeutige Schlüssel aus der Bezeichnung", () => {
		expect(keyOf("Magnesia-Estrich (MA)")).toBe("magnesia_estrich_ma");
		expect(uniqueKey("ct", ["ct", "ct_2"])).toBe("ct_3");
		expect(uniqueKey("neu", ["ct"])).toBe("neu");
	});
});

describe("Modul Erstbegehung: Terminarten in der Planung", () => {
	it("bietet „Erstbegehung“ nur mit eingeschaltetem Modul an, ein vorhandener Termin behält seine Art", async () => {
		const { offeredAssignmentKinds } = await import("../webapp/util/labels");
		const off = (key: string) => key !== "inspections";
		expect(offeredAssignmentKinds(() => true).map(([k]) => k)).toContain("initialInspection");
		expect(offeredAssignmentKinds(off).map(([k]) => k)).not.toContain("initialInspection");
		expect(offeredAssignmentKinds(off).map(([k]) => k)).toContain("secondInspection");
		expect(offeredAssignmentKinds(off, "initialInspection").map(([k]) => k)).toContain("initialInspection");
	});
});

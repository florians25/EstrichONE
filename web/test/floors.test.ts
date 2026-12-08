import { describe, expect, it } from "vitest";
import { floorChoices, floorRank, joinFloors, normalizeFloor, parseFloors, standardFloors } from "../webapp/util/floors";

describe("Geschosse", () => {
	it("vereinheitlicht Schreibweisen", () => {
		expect(normalizeFloor(" eg ")).toBe("EG");
		expect(normalizeFloor("1.og")).toBe("1. OG");
		expect(normalizeFloor("Erdgeschoss")).toBe("EG");
		expect(normalizeFloor("TG")).toBe("Tiefgarage");
		expect(normalizeFloor(" Haus  B ")).toBe("Haus B");
		expect(normalizeFloor("  ")).toBeNull();
	});

	it("sortiert in der Reihenfolge des Baus", () => {
		const list = ["DG", "Haus B", "Außenbereich", "2. OG", "EG", "OG", "1. OG", "Spitzboden", "KG", "Tiefgarage", "Garage"];
		expect([...list].sort((a, b) => floorRank(a) - floorRank(b)))
			.toEqual(["Tiefgarage", "KG", "EG", "Garage", "OG", "1. OG", "2. OG", "DG", "Spitzboden", "Außenbereich", "Haus B"]);
	});

	it("zerlegt den Kennwert Geschosse, auch Bereiche", () => {
		expect(parseFloors("KG, EG, OG")).toEqual(["KG", "EG", "OG"]);
		expect(parseFloors("eg/og und dg")).toEqual(["EG", "OG", "DG"]);
		expect(parseFloors("EG bis 3. OG")).toEqual(["EG", "1. OG", "2. OG", "3. OG"]);
		expect(parseFloors(null)).toEqual([]);
	});

	it("bietet Geschosse der Bauakte zuerst, dann die übliche Liste, freie Werte bleiben", () => {
		expect(floorChoices("EG, OG", ["KG", "og", null], "Haus B"))
			.toEqual(["KG", "EG", "OG", "Haus B", "1. OG", "2. OG", "3. OG", "DG", "Spitzboden", "Tiefgarage", "Garage", "Außenbereich"]);
		expect(floorChoices(null, [])).toEqual(standardFloors);
		expect(joinFloors(["OG", "kg", "EG", "eg"])).toBe("KG, EG, OG");
		expect(joinFloors([])).toBeNull();
	});
});

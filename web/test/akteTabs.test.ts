import { describe, expect, it } from "vitest";
import { akteTabGroups, groupStarts, tabVariables } from "../webapp/util/akteTabs";

describe("Reiterleiste der Bauakte", () => {
	it("trennt vor dem ersten sichtbaren Reiter jeder weiteren Gruppe", () => {
		expect(groupStarts(["uebersicht", "aufgaben", "fotos", "material"])).toEqual(["aufgaben", "material"]);
	});
	it("führt jeden Reiter genau einmal, Kontakte an zweiter und Subunternehmer an letzter Stelle", () => {
		const keys = akteTabGroups.flat();
		expect(new Set(keys).size).toBe(keys.length);
		expect(keys[1]).toBe("kontakte");
		expect(keys[keys.length - 1]).toBe("subunternehmer");
	});
	it("zeigt Zähler nur ab eins und kürzt über 99", () => {
		const v = tabVariables(["fotos"], { fotos: 120, dokumente: 0, aufgaben: 3 });
		expect(v["--eoCount-fotos"]).toBe('"99+"');
		expect(v["--eoCount-dokumente"]).toBe("none");
		expect(v["--eoCount-aufgaben"]).toBe('"3"');
	});
});

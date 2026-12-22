import { describe, expect, it } from "vitest";
import { newArea, newLine, parsePoints, toAreas, withResult, type AreaResult } from "../webapp/util/measurements";

const result = (lines: AreaResult["lines"]): AreaResult => ({ id: "a", lines, gross: 20, deduction: 0, net: 20, averageThickness: 65, minThickness: null, maxThickness: null, volume: 1.3 });

describe("Aufmaß", () => {
	it("liest Messpunkte mit beliebigen Trennzeichen", () => expect(parsePoints("62; 65 70,71 / x 0")).toEqual([62, 65, 70, 71]));

	it("sendet Anzahl mit Komma und nur passende Zusatzangaben", () => {
		const area = { ...newArea(" Bad ", "OG"), thickness: "65", lines: [{ ...newLine("area"), count: "1,5", expression: " 4*3 ", perimeter: "3" }, { ...newLine("interruption"), expression: "1,2" }] };
		const [sent] = toAreas([area]);
		expect(sent).toMatchObject({ name: "Bad", floor: "OG", thicknessMillimeters: 65 });
		expect(sent.lines[0]).toMatchObject({ count: 1.5, expression: "4*3", perimeter: null, target: null });
		expect(sent.lines[1].target).toBe("edgeStrip");
	});

	it("zeigt übermessene und abgezogene Aussparungen verständlich", () => {
		const area = { ...newArea("Bad", "OG"), lines: [{ ...newLine("opening"), expression: "0,1" }, { ...newLine("opening"), expression: "1*1" }, newLine("area")] };
		const shown = withResult(area, result([
			{ quantity: 0.1, deducted: false, workingLength: null, problem: null }, { quantity: 1, deducted: true, workingLength: 4, problem: null },
			{ quantity: null, deducted: null, workingLength: null, problem: "Der Rechenansatz fehlt." }]));
		expect(shown.title).toBe("OG, Bad");
		expect(shown.lines[0]).toMatchObject({ resultText: "0,00 m²", remark: "0,10 m² übermessen", askPerimeter: false });
		expect(shown.lines[1]).toMatchObject({ resultText: "-1,00 m²", remark: "Abzug, Anarbeiten 4,00 m", askPerimeter: true });
		expect(shown.lines[2].state).toBe("Warning");
	});
});

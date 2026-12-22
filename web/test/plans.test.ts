import { describe, expect, it } from "vitest";
import {
	measure, metersPerPoint, nextName, parseMeters, polygonArea, selfIntersecting, snapAngle, toMeasurementAreas, type PlanData, type PlanPoint, type PlanShape,
} from "../webapp/util/plans";

const square: PlanPoint[] = [[0, 0], [100, 0], [100, 50], [0, 50]];
const shape = (kind: PlanShape["kind"], points: PlanPoint[], extra: Partial<PlanShape> = {}): PlanShape => ({ id: extra.id ?? "a", page: 1, kind, points, name: "Halle", ...extra });

describe("Baupläne messen", () => {
	it("rechnet Fläche und Umfang über den Maßstab", () => {
		expect(polygonArea(square)).toBe(5000);
		expect(polygonArea([...square].reverse())).toBe(5000);
		const value = measure(shape("area", square), 0.1);
		expect(value.area).toBeCloseTo(50);
		expect(value.length).toBeCloseTo(30);
		expect(value.text).toBe("50,00 m²");
	});

	it("misst Strecken über mehrere Punkte", () => {
		expect(measure(shape("length", [[0, 0], [30, 40], [30, 140]]), 0.02).text).toBe("3,00 m");
	});

	it("liefert ohne Maßstab und bei gekreuzten Kanten keinen Wert", () => {
		expect(measure(shape("area", square), null)).toEqual({ area: null, length: null, text: "Maßstab fehlt" });
		const bow: PlanPoint[] = [[0, 0], [100, 50], [100, 0], [0, 50]];
		expect(selfIntersecting(bow)).toBe(true);
		expect(selfIntersecting(square)).toBe(false);
		expect(measure(shape("area", bow), 0.1).area).toBeNull();
	});

	it("rechnet 1:100 bei PDF in Originalgröße", () => {
		// A4 quer ist 841,89 Punkt breit, also 29,7 m bei 1:100.
		expect(841.89 * metersPerPoint(100)).toBeCloseTo(29.7, 2);
	});

	it("rastet auf 45 Grad ein", () => {
		const [x, y] = snapAngle([0, 0], [100, 6]);
		expect(x).toBeCloseTo(100);
		expect(y).toBeCloseTo(0);
	});

	it("liest Längen mit Komma", () => {
		expect(parseMeters("5,25")).toBe(5.25);
		expect(parseMeters("3 m")).toBe(3);
		expect(parseMeters("0")).toBeNull();
		expect(parseMeters("abc")).toBeNull();
		expect(parseMeters("")).toBeNull();
	});

	it("vergibt freie Namen", () => {
		expect(nextName([shape("area", square, { name: "Fläche 1" })], "area")).toBe("Fläche 2");
	});

	it("übergibt nur gewählte Flächen mit Maßstab an das Aufmaß", () => {
		const data: PlanData = {
			scales: [{ page: 1, metersPerUnit: 0.1, label: "1:100" }],
			shapes: [shape("area", square, { floor: "EG" }), shape("area", square, { id: "b" }), shape("area", square, { id: "c", page: 2 }), shape("length", square, { id: "d" })],
		};
		const areas = toMeasurementAreas(data, ["a", "c", "d"], true);
		expect(areas).toHaveLength(1);
		expect(areas[0]).toMatchObject({ floor: "EG", name: "Halle", lines: [{ kind: "area", expression: "50,00" }, { kind: "edgeStrip", expression: "30,00" }] });
		expect(toMeasurementAreas(data, ["a"], false)[0].lines).toHaveLength(1);
	});
});

import { describe, expect, it } from "vitest";
import { clientText, lastSeenText, onlineSummary } from "../webapp/util/userActivity";

const now = new Date(2026, 5, 10, 14, 0);
const user = (at: Date | null, more = {}) => ({ isActive: true, lastLoginAt: null, lastSeenAt: at?.toISOString() ?? null, ...more });

describe("Zuletzt online", () => {
	it("nennt den Zeitpunkt so, wie man ihn sagt", () => {
		expect(lastSeenText(user(now, { isOnline: true }), now)).toBe("Jetzt online");
		expect(lastSeenText(user(new Date(2026, 5, 10, 13, 48)), now)).toBe("vor 12 Minuten");
		expect(lastSeenText(user(new Date(2026, 5, 10, 8, 14)), now)).toBe("heute, 08:14 Uhr");
		expect(lastSeenText(user(new Date(2026, 5, 9, 16, 2)), now)).toBe("gestern, 16:02 Uhr");
		expect(lastSeenText(user(new Date(2026, 2, 12, 9, 30)), now)).toBe("12.03.2026, 09:30 Uhr");
		expect(lastSeenText(user(null), now)).toBe("Noch nie");
	});

	it("nimmt ersatzweise die letzte Anmeldung", () => {
		expect(lastSeenText({ isActive: true, lastLoginAt: new Date(2026, 5, 9, 7, 0).toISOString() }, now)).toBe("gestern, 07:00 Uhr");
	});

	it("nennt das Programm und zählt", () => {
		expect(clientText(user(now, { lastClient: "ios" }))).toBe("iPhone oder iPad");
		expect(clientText(user(now, { lastClient: "other" }))).toBe("");
		expect(onlineSummary([user(now, { isOnline: true }), user(now)])).toBe("1 gerade online");
	});
});

import { describe, expect, it } from "vitest";
import { accountRisks, accountRiskTexts } from "../webapp/util/accountRisks";
import type { RoleResponse, UserListItem } from "../webapp/util/models";
import { RECENT_LIMIT, withRecent } from "../webapp/util/recentAkten";
import { snapshotOf } from "../webapp/util/snapshot";

const roles = [
	{ id: "admin", permissions: ["users.manage", "bauakten.read"] },
	{ id: "bau", permissions: ["bauakten.read"] },
] as RoleResponse[];
const now = new Date("2026-06-01T12:00:00Z");
const user = (displayName: string, more: Partial<UserListItem>) =>
	({ id: displayName, displayName, isActive: true, roleIds: ["bau"], twoFactorEnabled: false, lastLoginAt: "2026-05-30T06:00:00Z", ...more }) as UserListItem;

describe("Kontosicherheit", () => {
	it("nennt Verwaltungskonten ohne zweiten Faktor und lange unbenutzte Konten", () => {
		const risks = accountRisks([
			user("Anna", { roleIds: ["admin"] }),
			user("Bernd", { roleIds: ["admin"], twoFactorEnabled: true }),
			user("Clara", { roleIds: ["admin"], isActive: false }),
			user("Dirk", { lastLoginAt: "2025-10-01T06:00:00Z" }),
			// Dauerhaft angemeldet, lange keine neue Anmeldung: nicht unbenutzt.
			user("Gerd", { lastLoginAt: "2025-10-01T06:00:00Z", lastSeenAt: "2026-05-31T06:00:00Z" }),
			user("Eva", { lastLoginAt: null }),
			user("Fremdfirma", { lastLoginAt: "2025-01-01T06:00:00Z", isPortalUser: true }),
		], roles, now);
		expect(risks).toEqual({ adminsWithoutSecondFactor: ["Anna"], unused: ["Dirk"] });
		expect(accountRiskTexts(risks)).toEqual(["Verwaltungsrechte ohne Zwei-Faktor-Anmeldung: Anna", "seit über 180 Tagen nicht online: Dirk"]);
	});

	it("bleibt ohne Befund still und kürzt lange Listen", () => {
		expect(accountRiskTexts(accountRisks([user("Bernd", { roleIds: ["admin"], twoFactorEnabled: undefined })], roles, now))).toEqual([]);
		expect(accountRiskTexts({ adminsWithoutSecondFactor: ["A", "B", "C", "D", "E"], unused: [] })[0]).toContain("A, B, C und 2 weitere");
	});
});

describe("Zuletzt geöffnet und Eingabestand", () => {
	it("neueste zuerst, ohne Doppelte, begrenzt", () => {
		expect(withRecent(["a", "b"], "b")).toEqual(["b", "a"]);
		expect(withRecent(["1", "2", "3", "4", "5", "6"], "7")).toHaveLength(RECENT_LIMIT);
	});

	it("erkennt eine andere Datei als Änderung", () => {
		expect(snapshotOf({ file: new File(["a"], "a.pdf") })).not.toBe(snapshotOf({ file: new File(["ab"], "a.pdf") }));
	});
});

import { describe, expect, it } from "vitest";
import { accountState, filesByKind, newsLine, shareHint, siteSummary, sortAppointments, type CustomerAccount, type CustomerShareFile } from "../webapp/util/customerPortal";

const account: CustomerAccount = { id: "1", name: "Markus Huber", email: "huber@example.org", isActive: true, hasPassword: true, lastLoginAt: null, linkExpiresAt: null, lockedUntil: null, mailUpdates: true };
const file = (name: string, kind: string, createdAt: string): CustomerShareFile => ({ id: name, name, kind, category: null, createdAt, hasPreview: false, shared: false });

describe("Kundenportal", () => {
	it("nennt den Stand eines Zugangs, Sperre vor allem anderen", () => {
		expect(accountState(account).text).toBe("Aktiv");
		expect(accountState({ ...account, isActive: false, lockedUntil: "2026-01-01T10:00:00Z" }).text).toBe("Gesperrt");
		expect(accountState({ ...account, lockedUntil: "2026-01-01T10:00:00Z" }).text).toBe("Vorübergehend gesperrt");
		expect(accountState({ ...account, hasPassword: false, linkExpiresAt: "2026-01-01T10:00:00Z" }).text).toBe("Eingeladen");
		expect(accountState({ ...account, hasPassword: false }).text).toBe("Einladung abgelaufen");
	});
	it("sagt, ob der Kunde E-Mails erhält", () => {
		expect(accountState(account).detail).toBe("Noch nicht angemeldet");
		expect(accountState({ ...account, mailUpdates: false }).detail).toBe("Noch nicht angemeldet, E-Mails über Neues abbestellt");
		expect(newsLine({ createdAt: "2026-01-01T10:00:00Z", mailed: true })).toContain("per E-Mail gesendet");
		expect(newsLine({ createdAt: "2026-01-01T10:00:00Z", mailed: false })).toContain("nur im Portal");
	});
	it("fasst eine Freigabe zusammen", () => {
		expect(siteSummary(1, 0)).toBe("1 Datei, 0 Termine");
		expect(siteSummary(3, 1, 2)).toBe("3 Dateien, 1 Termin, 2 ungelesene Nachrichten");
	});
	it("sagt, was noch fehlt", () => {
		expect(shareHint({ customerId: null, accounts: 0, activeAccounts: 0 })).toContain("noch keinen Kunden");
		expect(shareHint({ customerId: "1", accounts: 0, activeAccounts: 0 })).toContain("keinen Zugang");
		expect(shareHint({ customerId: "1", accounts: 1, activeAccounts: 0 })).toContain("noch nicht eingerichtet");
		expect(shareHint({ customerId: "1", accounts: 1, activeAccounts: 1 })).toBe("");
	});
	it("ordnet Termine und Dateien", () => {
		const day = (date: string, startTime: string | null) => ({ date, startTime, endDate: null, endTime: null, title: "x", note: null });
		expect(sortAppointments([day("2026-03-02", null), day("2026-03-01", "10:00:00"), day("2026-03-01", "08:00:00")]).map((a) => a.startTime)).toEqual(["08:00:00", "10:00:00", null]);
		const files = [file("Alt.pdf", "document", "2026-01-01"), file("Neu.pdf", "document", "2026-02-01"), file("Bild.jpg", "photo", "2026-01-01")];
		expect(filesByKind(files).map((g) => [g.title, g.files.map((f) => f.name)])).toEqual([["Dokumente", ["Neu.pdf", "Alt.pdf"]], ["Fotos", ["Bild.jpg"]]]);
		expect(filesByKind(files, "bild").map((g) => g.title)).toEqual(["Fotos"]);
	});
});

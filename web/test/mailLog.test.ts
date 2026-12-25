import { describe, expect, it } from "vitest";
import type { MailLogRow } from "../webapp/util/infraModels";
import { addressText, allowed, details, sourceText, toView } from "../webapp/util/mailLog";

const row: MailLogRow = {
	id: "1", createdAt: "2026-01-01T10:00:00Z", to: "erika@example.org", cc: null, bcc: null, subject: "Termin", source: "customer.message", fromName: null, fromAddress: null,
	replyTo: null, status: "failed", attempts: 5, nextAttemptAt: null, sentAt: null, error: "Postfach voll", attachmentNames: null, automatic: false, senderName: "Markus Huber",
	bauakteId: null, contactId: null, hasContent: true,
};

describe("Versandprotokoll", () => {
	it("erlaubt nur Aktionen, die für alle gewählten Zeilen passen", () => {
		expect(allowed([])).toEqual({ retry: false, cancel: false, delete: false });
		expect(allowed([row])).toEqual({ retry: true, cancel: false, delete: true });
		expect(allowed([{ ...row, status: "queued" }])).toEqual({ retry: true, cancel: true, delete: false });
		expect(allowed([row, { ...row, status: "sent", hasContent: false }])).toEqual({ retry: false, cancel: false, delete: true });
	});
	it("zeigt Empfänger lesbar", () => {
		expect(addressText('"Erika Muster" <erika@example.org>')).toBe("Erika Muster, erika@example.org");
		expect(addressText('"Erika Muster" <erika@example.org>, max@example.org')).toBe("Erika Muster, erika@example.org; max@example.org");
		expect(addressText("max@example.org")).toBe("max@example.org");
		expect(addressText(null)).toBeNull();
	});
	it("nennt Art, Stand und Grund und lässt Leeres weg", () => {
		const v = toView(row);
		expect([v.sourceText, v.statusText, v.statusNote, v.originText]).toEqual(["Nachricht an Kunden", "Fehlgeschlagen", "5 Versuche", "Markus Huber"]);
		const shown = Object.fromEntries(details(v));
		expect(shown.Grund).toBe("Postfach voll");
		expect(shown).not.toHaveProperty("Kopie");
		expect(sourceText("unbekannt")).toBe("Benachrichtigung");
	});
});

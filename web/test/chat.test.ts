import { describe, expect, it } from "vitest";
import { dayLabel, initialsOf, listTime, mergeLoaded, previewText, startsRun, type ChatConversation, type ChatMessage } from "../webapp/util/chat";
import { healthStrips, healthTexts } from "../webapp/util/health";

const msg = (over: Partial<ChatMessage>): ChatMessage => ({
	id: "1", conversationId: "c", senderUserId: "a", senderName: "Lukas Berger", text: "Hallo", createdAt: "2026-10-28T08:00:00Z", mine: false,
	deleted: false, status: null, readBy: 0, recipients: 0, clientMessageId: null, ...over,
});

describe("Chat", () => {
	it("behält Nachrichten, die während des Ladens gesendet wurden", () => {
		const old = msg({ id: "1" });
		const sent = msg({ id: "2", createdAt: "2026-10-28T08:01:00Z", clientMessageId: "k2", mine: true });
		const other = msg({ id: "3", createdAt: "2026-10-28T08:00:30Z" });
		const waiting = { ...msg({ id: "local-k4", createdAt: "2026-10-28T08:02:00Z", clientMessageId: "k4" }), pending: true };
		const ids = (list: { id: string }[]): string[] => list.map((x) => x.id);
		expect(ids(mergeLoaded([], [sent], [], true))).toEqual(["2"]);
		expect(ids(mergeLoaded([], [sent, waiting], [old, sent], true))).toEqual(["1", "2", "local-k4"]);
		expect(ids(mergeLoaded([old], [old], [sent], true))).toEqual(["2"]);
		expect(ids(mergeLoaded([old], [old, sent, waiting], [other], false))).toEqual(["1", "3", "2", "local-k4"]);
		expect(ids(mergeLoaded([old], [old, waiting], [msg({ id: "4", clientMessageId: "k4" })], false))).toEqual(["1", "local-k4"]);
	});

	it("zeigt Zeiten wie ein Messenger", () => {
		const now = new Date(2026, 9, 28, 15, 0);
		expect(listTime(new Date(2026, 9, 28, 9, 5).toISOString(), now)).toBe("09:05");
		expect(listTime(new Date(2026, 9, 27, 9, 5).toISOString(), now)).toBe("Gestern");
		expect(listTime(new Date(2026, 9, 20, 9, 5).toISOString(), now)).toBe("20.10.26");
		expect(dayLabel(new Date(2026, 9, 28, 1).toISOString(), now)).toBe("Heute");
	});

	it("fasst Folgen desselben Absenders zusammen", () => {
		const a = msg({ createdAt: "2026-10-28T08:00:00Z" });
		expect(startsRun(undefined, a)).toBe(true);
		expect(startsRun(a, msg({ createdAt: "2026-10-28T08:03:00Z" }))).toBe(false);
		expect(startsRun(a, msg({ createdAt: "2026-10-28T08:09:00Z" }))).toBe(true);
		expect(startsRun(a, msg({ senderUserId: "b", createdAt: "2026-10-28T08:01:00Z" }))).toBe(true);
	});

	it("Vorschau und Initialen", () => {
		const c: ChatConversation = {
			id: "c", kind: "group", title: "Kolonne Nord", crewId: null, members: [], lastActivityAt: "", unreadCount: 0, muted: false, partnerUserId: null,
			lastMessage: { id: "m", senderUserId: "a", senderName: "Lukas Berger", text: "Fertig", createdAt: "", mine: false, deleted: false },
		};
		expect(previewText(c)).toBe("Lukas: Fertig");
		expect(previewText({ ...c, lastMessage: { ...c.lastMessage!, deleted: true } })).toBe("Lukas: Nachricht gelöscht");
		expect(initialsOf("Anna-Lena Müller")).toBe("AM");
		expect(initialsOf("Büro")).toBe("BÜ");
	});
});

describe("Systemstatus-Banner", () => {
	const now = Date.parse("2026-10-28T12:00:00Z");
	it("rot nur wenn Backup eingerichtet und ausgefallen oder älter als 26 h", () => {
		expect(healthTexts({ backupTarget: { configured: false, reachable: false } }, now).backup).toBe("");
		expect(healthTexts({ backupTarget: { configured: true, reachable: true, lastSuccessAt: "2026-10-28T02:00:00Z" } }, now).backup).toBe("");
		const red = healthTexts({ backupTarget: { configured: true, reachable: false, lastSuccessAt: "2026-10-28T02:00:00Z" } }, now).backup;
		expect(red).toMatch(/^Backup-Ziel nicht erreichbar\. Letzte erfolgreiche Sicherung: 28\.10\.2026, \d\d:00 Uhr\. Bitte informieren Sie umgehend die Administration\.$/);
		expect(healthTexts({ backupTarget: { configured: true, reachable: true, lastSuccessAt: "2026-10-27T08:00:00Z" } }, now).backup).not.toBe("");
	});

	it("gelb für den Archivserver", () => {
		expect(healthTexts({ archive: { configured: true, reachable: false, lastSuccessAt: null } }, now).archive)
			.toBe("Archivserver nicht erreichbar. Letzte Archivierung: unbekannt. Bitte informieren Sie die Administration.");
		expect(healthTexts({ archive: { configured: false, reachable: false } }, now).archive).toBe("");
	});
});

describe("Banner vom Server", () => {
	it("übernimmt banners unverändert (critical rot, warning gelb)", () => {
		const strips = healthStrips({ banners: [
			{ key: "backup", severity: "critical", text: "ACHTUNG: Backup-Server ausgefallen …" },
			{ key: "archive", severity: "warning", text: "Hinweis: Archiv-Server ausgefallen …" },
		] });
		expect(strips.map((s) => [s.key, s.type, s.text])).toEqual([
			["backup", "Error", "ACHTUNG: Backup-Server ausgefallen …"], ["archive", "Warning", "Hinweis: Archiv-Server ausgefallen …"],
		]);
		expect(healthStrips({ banners: [] })).toEqual([]);
	});
});

describe("Chat – Messenger-Funktionen", () => {
	it("macht Links klickbar und maskiert alles andere", async () => {
		const { richText } = await import("../webapp/util/chat");
		const html = richText('Plan: https://example.org/plan?a=1&b=2. <script>x</script>', []);
		expect(html).toContain('<a href="https://example.org/plan?a=1&amp;b=2"');
		expect(html).toContain('rel="noopener noreferrer nofollow"');
		expect(html).toContain("&lt;script&gt;");
		expect(html).not.toContain("<script>");
		expect(richText("javascript:alert(1)")).not.toContain("<a");
	});

	it("hebt @Erwähnungen hervor und findet ihre IDs", async () => {
		const { mentionIdsIn, mentionQuery, richText } = await import("../webapp/util/chat");
		expect(richText("@Lukas Berger bitte", ["Lukas Berger"])).toContain('<span class="eoChatMention">@Lukas Berger</span>');
		expect(mentionIdsIn("Hallo @Lukas Berger", [{ id: "1", name: "Lukas Berger" }, { id: "2", name: "Max Huber" }])).toEqual(["1"]);
		expect(mentionQuery("Hallo @Lu", 9)).toBe("Lu");
		expect(mentionQuery("mail@firma", 10)).toBeNull();
	});

	it("prüft Anhänge und Zeitfenster", async () => {
		const { checkFile, editMinutesLeft, formatBytes, previewText: preview } = await import("../webapp/util/chat");
		expect(checkFile({ name: "a.jpg", type: "image/jpeg", size: 1000 }, 5000)).toBeNull();
		expect(checkFile({ name: "a.exe", type: "application/x-msdownload", size: 10 }, 5000)).toContain("nur Fotos");
		expect(checkFile({ name: "b.pdf", type: "application/pdf", size: 9000 }, 5000)).toContain("größer");
		expect(formatBytes(1_572_864)).toBe("1,5 MB");
		const created = new Date(Date.now() - 5 * 60_000).toISOString();
		expect(editMinutesLeft(created, 15)).toBe(10);
		expect(editMinutesLeft(created, 3)).toBe(0);
		const c = { kind: "direct", members: [], lastMessage: { id: "m", senderUserId: "a", senderName: "A", text: null, createdAt: "", mine: false, deleted: false, attachment: "photo" } };
		expect(preview(c as unknown as ChatConversation)).toBe("Foto");
	});
});

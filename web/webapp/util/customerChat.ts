/** Nachrichten zwischen Kunde und Büro als Chat: Kunde links, Büro rechts, Trenner je Tag. Ohne UI5-Abhängigkeit (mit Vitest geprüft). */

export interface ChatMessage {
	fromOffice: boolean;
	author: string;
	text: string;
	at: string;
	/** Ohne Angabe wird kein Lesestand gezeigt. */
	readAt?: string | null;
	files?: { id: string; name: string }[];
}

export interface ChatRow {
	/** Trenner vor der ersten Nachricht eines Tages, sonst leer. */
	day: string;
	side: "office" | "customer";
	/** Nur vor der ersten Nachricht einer Folge desselben Absenders. */
	author: string;
	text: string;
	meta: string;
	isNew: boolean;
	files: { id: string; name: string }[];
}

const clock = (value: string) => new Date(value).toLocaleTimeString("de-DE", { hour: "2-digit", minute: "2-digit" });
const localDay = (d: Date) => `${d.getFullYear()}-${d.getMonth()}-${d.getDate()}`;

export function dayTitle(value: string, now = new Date()): string {
	const d = new Date(value);
	const yesterday = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1);
	if (localDay(d) === localDay(now)) return "Heute";
	if (localDay(d) === localDay(yesterday)) return "Gestern";
	return d.toLocaleDateString("de-DE", { weekday: "long", day: "numeric", month: "long", ...(d.getFullYear() === now.getFullYear() ? {} : { year: "numeric" }) });
}

export function chatRows(messages: ChatMessage[], now = new Date()): ChatRow[] {
	const sorted = [...messages].sort((a, b) => new Date(a.at).getTime() - new Date(b.at).getTime());
	return sorted.map((m, i) => {
		const before = sorted[i - 1] as ChatMessage | undefined;
		const newDay = !before || localDay(new Date(before.at)) !== localDay(new Date(m.at));
		return {
			day: newDay ? dayTitle(m.at, now) : "",
			side: m.fromOffice ? "office" : "customer",
			author: newDay || before.fromOffice !== m.fromOffice || before.author !== m.author ? m.author : "",
			text: m.text,
			meta: [`${clock(m.at)} Uhr`, m.fromOffice && m.readAt ? "gelesen" : ""].filter(Boolean).join(", "),
			isNew: !m.fromOffice && m.readAt === null,
			files: m.files ?? [],
		};
	});
}

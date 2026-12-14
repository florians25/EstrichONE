/**
 * Werkzeuge des Kalenders: Freigaben, Import einer iCalendar-Datei (z. B. Export aus Google Kalender) mit Vorschau,
 * Abonnement-Adressen (ICS) und die Verbindung zu Google Kalender je Benutzer.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Text from "sap/m/Text";
import Title from "sap/m/Title";
import Input from "sap/m/Input";
import Select from "sap/m/Select";
import CheckBox from "sap/m/CheckBox";
import MessageStrip from "sap/m/MessageStrip";
import MessageBox from "sap/m/MessageBox";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import List from "sap/m/List";
import CustomListItem from "sap/m/CustomListItem";
import StandardListItem from "sap/m/StandardListItem";
import ObjectStatus from "sap/m/ObjectStatus";
import Item from "sap/ui/core/Item";
import ListItem from "sap/ui/core/ListItem";
import { del, get, post, problemMessage, put } from "./api";
import { showToast } from "./toast";
import { session } from "./session";
import { calendarChanged, calendarKindText } from "./calendarDialog";
import type { CrewResponse } from "./models";
import type {
	CalendarAccess, CalendarFeed, CalendarImportPreview, CalendarImportResult, CalendarResponse, CalendarShareEntry, GoogleCalendarEntry,
	GoogleCalendarStatus, GoogleSyncMode,
} from "./planningModels";

const accessText: Record<CalendarAccess, string> = { none: "Kein Zugriff", read: "Lesen", edit: "Bearbeiten", manage: "Verwalten" };
const dateTime = (value: string | null) => value ? new Date(value).toLocaleString("de-DE", { dateStyle: "medium", timeStyle: "short" }) : "noch nie";

function dialogShell(title: string, width: string, content: (Text | VBox | List | MessageStrip | HBox)[], buttons: Button[], onClose?: () => void): Dialog {
	const dialog: Dialog = new Dialog({
		title, contentWidth: width, resizable: true, draggable: true, content,
		buttons: [...buttons, new Button({ text: "Schließen", press: () => dialog.close() })],
		afterClose: () => { dialog.destroy(); onClose?.(); },
	});
	dialog.addStyleClass("sapUiContentPadding");
	return dialog;
}

/** Datei wählen und als Text lesen (null = abgebrochen). */
function pickText(accept: string): Promise<{ name: string; text: string } | null> {
	return new Promise((resolve) => {
		const input = document.createElement("input");
		input.type = "file";
		input.accept = accept;
		input.addEventListener("change", async () => {
			const file = input.files?.[0];
			if (!file) return resolve(null);
			if (file.size > 10 * 1024 * 1024) {
				MessageBox.error("Die Datei ist größer als 10 MB.");
				return resolve(null);
			}
			resolve({ name: file.name, text: await file.text() });
		});
		input.click();
	});
}

// ---- Freigaben --------------------------------------------------------------------------------------------------

/** Freigaben eines Kalenders: Personen, Rollen oder Kolonnen mit „lesen“, „bearbeiten“ oder „verwalten“. */
export async function openSharesDialog(calendar: CalendarResponse): Promise<boolean> {
	const [shares, people, crews, roles] = await Promise.all([
		get<CalendarShareEntry[]>(`calendar/calendars/${calendar.id}/shares`),
		session.people(),
		get<CrewResponse[]>("planning/crews").catch(() => [] as CrewResponse[]),
		get<{ id: string; name: string }[]>("access/roles").catch(() => [] as { id: string; name: string }[]),
	]);
	const rows = shares.map((s) => ({ ...s }));
	const list = new List({ noDataText: "Noch keine Freigaben. Gemeinsame Kalender sehen alle mit dem Recht „Kalender nutzen“." });
	const principal = new Select({ width: "100%", forceSelection: false });
	for (const p of people.filter((x) => x.isActive)) principal.addItem(new ListItem({ key: `user:${p.id}`, text: p.displayName, additionalText: "Person" }));
	for (const r of roles) principal.addItem(new ListItem({ key: `role:${r.id}`, text: r.name, additionalText: "Rolle" }));
	for (const c of crews.filter((x) => x.isActive)) principal.addItem(new ListItem({ key: `crew:${c.id}`, text: c.name, additionalText: "Kolonne" }));
	const access = new Select({ width: "12rem", items: (["read", "edit", "manage"] as CalendarAccess[]).map((k) => new Item({ key: k, text: accessText[k] })) });
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const nameOf = (s: CalendarShareEntry) => s.name
		?? (s.principalType === "user" ? people.find((p) => p.id === s.principalId)?.displayName : s.principalType === "role"
			? roles.find((r) => r.id === s.principalId)?.name : crews.find((c) => c.id === s.principalId)?.name) ?? "unbekannt";
	const render = () => {
		list.destroyItems();
		for (const s of rows) {
			const select = new Select({
				selectedKey: s.access, width: "10rem",
				items: (["read", "edit", "manage"] as CalendarAccess[]).map((k) => new Item({ key: k, text: accessText[k] })),
				change: () => { s.access = select.getSelectedKey() as CalendarAccess; },
			});
			list.addItem(new CustomListItem({
				content: [new HBox({
					alignItems: "Center", justifyContent: "SpaceBetween", width: "100%",
					items: [
						new VBox({ items: [new Text({ text: nameOf(s) }), new Text({ text: s.principalType === "user" ? "Person" : s.principalType === "role" ? "Rolle" : "Kolonne" }).addStyleClass("eoMuted")] }),
						new HBox({ alignItems: "Center", items: [select, new Button({ icon: "sap-icon://decline", type: "Transparent", tooltip: `Freigabe für ${nameOf(s)} entfernen`, press: () => { rows.splice(rows.indexOf(s), 1); render(); } })] }),
					],
				}).addStyleClass("sapUiTinyMarginTopBottom sapUiSmallMarginBeginEnd")],
			}));
		}
	};
	render();
	let saved = false;
	const add = new Button({
		text: "Hinzufügen", icon: "sap-icon://add",
		press: () => {
			const key = principal.getSelectedKey();
			if (!key) return;
			const [type, id] = key.split(":");
			if (rows.some((r) => r.principalType === type && r.principalId === id)) return;
			rows.push({ principalType: type as CalendarShareEntry["principalType"], principalId: id, access: access.getSelectedKey() as CalendarAccess });
			render();
		},
	});
	const dialog = dialogShell(`Freigaben: ${calendar.name}`, "36rem", [
		error,
		new Text({ text: calendar.kind === "personal"
			? "Persönliche Kalender sehen nur Sie und die hier Freigegebenen."
			: "Gemeinsame Kalender sehen alle mit „Kalender nutzen“ (außer „nur für Freigegebene“). Freigaben erweitern die Rechte, z. B. Bearbeiten für eine Kolonne." }),
		new VBox({ items: [new Label({ text: "Person, Rolle oder Kolonne", labelFor: principal }), principal,
			new HBox({ alignItems: "End", items: [new VBox({ items: [new Label({ text: "Zugriff", labelFor: access }), access] }), add.addStyleClass("sapUiSmallMarginBegin")] })] }).addStyleClass("sapUiSmallMarginTopBottom"),
		list,
	], [new Button({
		text: "Speichern", type: "Emphasized",
		press: async () => {
			try {
				await put(`calendar/calendars/${calendar.id}/shares`, { shares: rows.map(({ principalType, principalId, access: a }) => ({ principalType, principalId, access: a })) });
				saved = true;
				calendarChanged();
				showToast("Freigaben gespeichert");
				dialog.close();
			} catch (e) {
				error.setText(problemMessage(e));
				error.setVisible(true);
			}
		},
	})]);
	return new Promise((resolve) => {
		dialog.attachAfterClose(() => resolve(saved));
		dialog.open();
	});
}

// ---- Import ------------------------------------------------------------------------------------------------------

const importStatus: Record<string, { text: string; state: "Success" | "Information" | "None" | "Warning" }> = {
	new: { text: "Neu", state: "Success" }, update: { text: "Wird aktualisiert", state: "Information" },
	unchanged: { text: "Unverändert", state: "None" }, skipped: { text: "Übersprungen", state: "Warning" },
};

/**
 * iCalendar-Datei (.ics) importieren, z. B. den Export aus Google Kalender (Einstellungen › Importieren und exportieren).
 * Vorschau mit Dubletten über die UID: bereits importierte Termine werden aktualisiert statt doppelt angelegt.
 */
export async function openImportDialog(all: CalendarResponse[], preselect?: string): Promise<boolean> {
	const writable = all.filter((c) => c.canEdit && c.isActive);
	if (!writable.length) {
		MessageBox.information("Sie haben keinen Kalender, in den Sie Termine eintragen dürfen.");
		return false;
	}
	const target = new Select({ width: "100%" });
	for (const c of writable) target.addItem(new ListItem({ key: c.id, text: c.name, additionalText: calendarKindText(c) }));
	target.setSelectedKey(preselect && writable.some((c) => c.id === preselect) ? preselect : writable.find((c) => c.kind === "personal")?.id ?? writable[0].id);
	const updateExisting = new CheckBox({ text: "Bereits importierte Termine aktualisieren", selected: true });
	const fileText = new Text({ text: "Noch keine Datei gewählt." });
	const summary = new MessageStrip({ type: "Information", showIcon: true, visible: false });
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const list = new List({ growing: true, growingThreshold: 50, visible: false, headerText: "Vorschau" });
	let content: string | null = null;
	let imported = false;
	const preview = async () => {
		if (!content) return;
		error.setVisible(false);
		dialog.setBusy(true);
		try {
			const p = await post<CalendarImportPreview>(`calendar/calendars/${target.getSelectedKey()}/import/preview`, { content });
			summary.setText(`${p.name ? `Kalender in der Datei: ${p.name}. ` : ""}${p.new} neu, ${p.update} zu aktualisieren, ${p.unchanged} unverändert, ${p.skipped} übersprungen.`
				+ (p.warnings.length ? ` Hinweise: ${p.warnings.slice(0, 3).join(" ")}` : ""));
			summary.setType(p.warnings.length ? "Warning" : "Information");
			summary.setVisible(true);
			list.destroyItems();
			for (const i of p.items.slice(0, 500)) {
				const when = new Date(i.start).toLocaleString("de-DE", i.allDay ? { dateStyle: "medium" } : { dateStyle: "medium", timeStyle: "short" });
				list.addItem(new StandardListItem({
					title: i.title, description: [when, i.recurrence, i.location, i.warning].filter(Boolean).join(", "),
					info: importStatus[i.status]?.text, infoState: importStatus[i.status]?.state ?? "None", wrapping: true,
				}));
			}
			list.setVisible(true);
			apply.setEnabled(p.new + p.update > 0);
		} catch (e) {
			error.setText(problemMessage(e));
			error.setVisible(true);
		} finally {
			dialog.setBusy(false);
		}
	};
	target.attachChange(() => void preview());
	const choose = new Button({
		text: "Datei wählen", icon: "sap-icon://upload",
		press: async () => {
			const file = await pickText(".ics,text/calendar");
			if (!file) return;
			if (!file.text.includes("BEGIN:VCALENDAR")) {
				error.setText("Das ist keine iCalendar-Datei (.ics).");
				error.setVisible(true);
				return;
			}
			content = file.text;
			fileText.setText(file.name);
			await preview();
		},
	});
	const apply = new Button({
		text: "Importieren", type: "Emphasized", enabled: false,
		press: async () => {
			if (!content) return;
			dialog.setBusy(true);
			try {
				const r = await post<CalendarImportResult>(`calendar/calendars/${target.getSelectedKey()}/import`, { content, updateExisting: updateExisting.getSelected() });
				imported = true;
				calendarChanged();
				showToast(`${r.created} Termine importiert, ${r.updated} aktualisiert`);
				dialog.close();
			} catch (e) {
				error.setText(problemMessage(e));
				error.setVisible(true);
			} finally {
				dialog.setBusy(false);
			}
		},
	});
	const dialog = dialogShell("Termine importieren", "44rem", [
		error,
		new Text({ text: "iCalendar-Datei (.ics) wählen, z. B. aus Google Kalender: Einstellungen, Importieren und exportieren, Exportieren (ZIP entpacken). Termine mit derselben UID werden nicht doppelt angelegt." }),
		new VBox({ items: [new Label({ text: "In Kalender", labelFor: target }), target, updateExisting,
			new HBox({ alignItems: "Center", items: [choose, fileText.addStyleClass("sapUiSmallMarginBegin")] })] }).addStyleClass("sapUiSmallMarginTopBottom"),
		summary, list,
	], [apply]);
	return new Promise((resolve) => {
		dialog.attachAfterClose(() => resolve(imported));
		dialog.open();
	});
}

// ---- Abonnements ---------------------------------------------------------------------------------------------------

/**
 * Abonnierbare Adressen (ICS) für andere Kalender-Apps (Apple Kalender, Google Kalender, Outlook): je Kalender oder
 * „Meine Einsätze“. Die Adresse ist geheim und jederzeit widerrufbar.
 */
export async function openFeedsDialog(all: CalendarResponse[]): Promise<void> {
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const fresh = new MessageStrip({ type: "Success", showIcon: true, visible: false });
	const list = new List({ noDataText: "Noch keine Adresse angelegt." });
	const source = new Select({ width: "100%" });
	source.addItem(new ListItem({ key: "layer:planning", text: "Meine Einsätze (Baustellenplanung)" }));
	for (const c of all.filter((x) => x.isActive)) source.addItem(new ListItem({ key: c.id, text: c.name, additionalText: calendarKindText(c) }));
	const load = async () => {
		const feeds = await get<CalendarFeed[]>("calendar/feeds");
		list.destroyItems();
		for (const f of feeds) {
			list.addItem(new CustomListItem({
				content: [new HBox({
					alignItems: "Center", justifyContent: "SpaceBetween", width: "100%",
					items: [
						new VBox({ items: [new Text({ text: f.name }), new Text({ text: `Angelegt ${dateTime(f.createdAt)}, zuletzt abgerufen ${dateTime(f.lastAccessAt)}` }).addStyleClass("eoMuted")] }),
						new Button({
							text: "Widerrufen", type: "Reject",
							press: async () => {
								try {
									await del(`calendar/feeds/${f.id}`);
									showToast("Adresse widerrufen");
									await load();
								} catch (e) {
									error.setText(problemMessage(e));
									error.setVisible(true);
								}
							},
						}),
					],
				}).addStyleClass("sapUiTinyMarginTopBottom sapUiSmallMarginBeginEnd")],
			}));
		}
	};
	const create = new Button({
		text: "Adresse erzeugen", icon: "sap-icon://chain-link", type: "Emphasized",
		press: async () => {
			const key = source.getSelectedKey();
			try {
				const feed = await post<CalendarFeed>("calendar/feeds", key === "layer:planning" ? { layer: "planning" } : { calendarId: key });
				fresh.setText(`Neue Adresse (nur jetzt sichtbar, bitte kopieren): ${feed.url ?? ""}`);
				fresh.setVisible(true);
				if (feed.url) await navigator.clipboard?.writeText(feed.url).then(() => showToast("Adresse kopiert")).catch(() => undefined);
				await load();
			} catch (e) {
				error.setText(problemMessage(e));
				error.setVisible(true);
			}
		},
	});
	await load().catch((e: unknown) => { error.setText(problemMessage(e)); error.setVisible(true); });
	dialogShell("Kalender abonnieren", "44rem", [
		error,
		new Text({ text: "Mit der Adresse zeigen andere Kalender-Apps (iPhone, Android, Google Kalender, Outlook) die Termine an, nur lesend und mit etwas Verzögerung. Wer die Adresse kennt, sieht die Termine: nicht weitergeben, bei Bedarf widerrufen." }),
		new HBox({ alignItems: "End", items: [new VBox({ width: "100%", items: [new Label({ text: "Kalender", labelFor: source }), source] }), create.addStyleClass("sapUiSmallMarginBegin")] }).addStyleClass("sapUiSmallMarginTopBottom"),
		fresh, list,
	], []).open();
}

// ---- Google Kalender ------------------------------------------------------------------------------------------------

/**
 * Google Kalender verbinden (OAuth beim Benutzer), Kalender auswählen und als Import (nur lesen) oder in beide
 * Richtungen abgleichen. Der Administrator richtet die Verbindung unter Verwaltung › Google Kalender ein.
 */
export async function openGoogleDialog(all: CalendarResponse[]): Promise<void> {
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const body = new VBox();
	const buttons: Button[] = [];
	const dialog = dialogShell("Google Kalender", "46rem", [error, body], buttons, () => calendarChanged());
	const fail = (e: unknown) => {
		error.setText(problemMessage(e));
		error.setVisible(true);
	};
	const render = async () => {
		body.destroyItems();
		const status = await get<GoogleCalendarStatus>("calendar/google/status");
		if (!status.available) {
			body.addItem(new MessageStrip({
				type: "Information", showIcon: true,
				text: session.has("calendar.admin")
					? "Die Verbindung zu Google ist noch nicht eingerichtet. Unter Verwaltung, Google Kalender die OAuth-Zugangsdaten eintragen. Bis dahin: Termine als .ics importieren."
					: "Die Verbindung zu Google ist noch nicht eingerichtet (Verwaltung). Bis dahin können Sie Termine als .ics-Datei importieren.",
			}));
			return;
		}
		if (!status.connected) {
			body.addItem(new Text({ text: "Melden Sie sich bei Google an und erlauben Sie EstrichONE den Zugriff auf Ihre Kalender. Danach wählen Sie, welche Kalender übernommen werden." }));
			body.addItem(new Button({
				text: "Google Kalender verbinden", type: "Emphasized", icon: "sap-icon://connected",
				press: async () => {
					try {
						const r = await post<{ authorizationUrl: string }>("calendar/google/connect");
						window.location.assign(r.authorizationUrl);
					} catch (e) {
						fail(e);
					}
				},
			}).addStyleClass("sapUiSmallMarginTop"));
			return;
		}
		body.addItem(new Title({ text: `Verbunden mit ${status.email ?? "Google"}`, level: "H3" }));
		body.addItem(new Text({ text: `Letzter Abgleich: ${dateTime(status.lastSyncAt)}${status.lastError ? `. Fehler: ${status.lastError}` : ""}` }).addStyleClass("eoMuted"));
		const entries = await get<GoogleCalendarEntry[]>("calendar/google/calendars").catch((e: unknown) => { fail(e); return [] as GoogleCalendarEntry[]; });
		const writable = all.filter((c) => c.canEdit && c.isActive);
		const rows = entries.map((g) => {
			const link = status.links.find((l) => l.googleCalendarId === g.id);
			const on = new CheckBox({ selected: !!link, text: g.name + (g.primary ? " (Hauptkalender)" : "") });
			const mode = new Select({ width: "14rem", selectedKey: link?.mode ?? "import", items: [
				new Item({ key: "import", text: "Nur übernehmen" }), new Item({ key: "twoWay", text: "In beide Richtungen", enabled: g.writable }),
			] });
			const targetSelect = new Select({ width: "16rem", forceSelection: false });
			targetSelect.addItem(new ListItem({ key: "", text: `Neu: „Google: ${g.name}“` }));
			for (const c of writable) targetSelect.addItem(new ListItem({ key: c.id, text: c.name, additionalText: calendarKindText(c) }));
			targetSelect.setSelectedKey(link?.targetCalendarId ?? "");
			const info = link ? new ObjectStatus({ text: `${link.imported} übernommen, ${link.exported} gesendet${link.lastError ? `, Fehler: ${link.lastError}` : ""}`, state: link.lastError ? "Error" : "None" }) : null;
			body.addItem(new VBox({ items: [on, new HBox({ wrap: "Wrap", items: [mode, targetSelect.addStyleClass("sapUiSmallMarginBegin")] }), ...(info ? [info] : [])] }).addStyleClass("sapUiSmallMarginTop eoGoogleRow"));
			return { g, on, mode, targetSelect };
		});
		if (!entries.length) body.addItem(new Text({ text: "Im Google-Konto wurden keine Kalender gefunden." }));
		buttons.length = 0;
		dialog.removeAllButtons();
		dialog.addButton(new Button({
			text: "Übernehmen und abgleichen", type: "Emphasized",
			press: async () => {
				dialog.setBusy(true);
				try {
					await put("calendar/google/links", { links: rows.filter((r) => r.on.getSelected()).map((r) => ({
						googleCalendarId: r.g.id, name: r.g.name, targetCalendarId: r.targetSelect.getSelectedKey() || null,
						mode: r.mode.getSelectedKey() as GoogleSyncMode, color: r.g.color,
					})) });
					await post("calendar/google/sync");
					showToast("Google Kalender abgeglichen");
					calendarChanged();
					await render();
				} catch (e) {
					fail(e);
				} finally {
					dialog.setBusy(false);
				}
			},
		}));
		dialog.addButton(new Button({
			text: "Verbindung trennen", type: "Reject",
			press: async () => {
				const ok = await new Promise<boolean>((done) => MessageBox.confirm("Verbindung zu Google trennen? Bereits übernommene Termine bleiben erhalten.", {
					actions: ["Trennen", MessageBox.Action.CANCEL], emphasizedAction: "Trennen", onClose: (a: string) => done(a === "Trennen"),
				}));
				if (!ok) return;
				try {
					await del("calendar/google/connection");
					showToast("Verbindung getrennt");
					await render();
				} catch (e) {
					fail(e);
				}
			},
		}));
		dialog.addButton(new Button({ text: "Schließen", press: () => dialog.close() }));
	};
	dialog.open();
	dialog.setBusy(true);
	await render().catch(fail);
	dialog.setBusy(false);
}

/** Eingabefeld mit Kopierknopf (z. B. Weiterleitungs-URI). */
export function copyField(value: string): HBox {
	const input = new Input({ value, editable: false, width: "100%" });
	return new HBox({ width: "100%", items: [input, new Button({ icon: "sap-icon://copy", tooltip: "Kopieren", press: () => void navigator.clipboard?.writeText(value).then(() => showToast("Kopiert")) })] });
}

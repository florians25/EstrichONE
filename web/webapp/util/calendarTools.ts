/**
 * Werkzeuge des Kalenders: Freigaben, einmaliger Import (.ics-Datei oder einmal abgerufene Adresse) mit Vorschau und
 * Abo-Adressen (iCal) für andere Kalender-Apps.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Text from "sap/m/Text";
import Input from "sap/m/Input";
import Select from "sap/m/Select";
import CheckBox from "sap/m/CheckBox";
import MultiComboBox from "sap/m/MultiComboBox";
import MessageStrip from "sap/m/MessageStrip";
import MessageBox from "sap/m/MessageBox";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import List from "sap/m/List";
import CustomListItem from "sap/m/CustomListItem";
import StandardListItem from "sap/m/StandardListItem";
import Item from "sap/ui/core/Item";
import ListItem from "sap/ui/core/ListItem";
import { del, get, post, problemMessage, put } from "./api";
import { showToast } from "./toast";
import { session } from "./session";
import { calendarChanged, calendarKindText } from "./calendarDialog";
import type { CrewResponse } from "./models";
import type {
	CalendarAccess, CalendarFeed, CalendarImportFetch, CalendarImportPreview, CalendarImportResult, CalendarResponse, CalendarShareEntry,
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
	unchanged: { text: "Schon vorhanden", state: "None" }, skipped: { text: "Übersprungen", state: "Warning" },
};

/**
 * Termine aus einem anderen Kalender einmalig übernehmen: iCalendar-Datei (.ics) hochladen oder eine .ics-Adresse einmal
 * abrufen. Es entsteht keine Verbindung zur Quelle. Vorschau mit Anzahl; Dubletten erkennt die UID (überspringen oder
 * aktualisieren).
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
	const updateExisting = new CheckBox({ text: "Schon vorhandene Termine (gleiche UID) mit der Quelle aktualisieren", selected: true });
	const fileText = new Text({ text: "Noch keine Datei gewählt." });
	const address = new Input({ width: "100%", type: "Url", placeholder: "https://… oder webcal://… (.ics)" });
	const summary = new MessageStrip({ type: "Information", showIcon: true, visible: false });
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const list = new List({ growing: true, growingThreshold: 50, visible: false, headerText: "Vorschau" });
	let content: string | null = null;
	let imported = false;
	const fail = (e: unknown) => {
		error.setText(typeof e === "string" ? e : problemMessage(e));
		error.setVisible(true);
	};
	const preview = async () => {
		if (!content) return;
		error.setVisible(false);
		dialog.setBusy(true);
		try {
			const p = await post<CalendarImportPreview>(`calendar/calendars/${target.getSelectedKey()}/import/preview`, { content });
			const total = p.new + p.update + p.unchanged + p.skipped;
			summary.setText(`${p.name ? `Kalender „${p.name}“: ` : ""}${total} ${total === 1 ? "Termin" : "Termine"}, davon ${p.new} neu, ${p.update} zu aktualisieren, `
				+ `${p.unchanged} schon vorhanden (werden übersprungen), ${p.skipped} übersprungen.`
				+ (p.warnings.length ? ` Hinweise: ${p.warnings.slice(0, 3).join(" ")}` : ""));
			summary.setType(p.warnings.length || p.items.some((i) => i.warning) ? "Warning" : "Information");
			summary.setVisible(true);
			list.destroyItems();
			for (const i of p.items.slice(0, 500)) {
				const when = new Date(i.start).toLocaleString("de-DE", i.allDay ? { dateStyle: "medium" } : { dateStyle: "medium", timeStyle: "short" });
				list.addItem(new StandardListItem({
					title: i.title, description: [i.allDay ? `${when}, ganztägig` : when, i.recurrence, i.location, i.warning].filter(Boolean).join(", "),
					info: importStatus[i.status]?.text, infoState: importStatus[i.status]?.state ?? "None", wrapping: true,
				}));
			}
			list.setVisible(true);
			const count = p.new + (updateExisting.getSelected() ? p.update : 0);
			apply.setText(count ? `${count} ${count === 1 ? "Termin" : "Termine"} importieren` : "Importieren");
			apply.setEnabled(count > 0);
		} catch (e) {
			fail(e);
		} finally {
			dialog.setBusy(false);
		}
	};
	target.attachChange(() => void preview());
	updateExisting.attachSelect(() => void preview());
	const choose = new Button({
		text: "Datei wählen", icon: "sap-icon://upload",
		press: async () => {
			const file = await pickText(".ics,text/calendar");
			if (!file) return;
			if (!file.text.includes("BEGIN:VCALENDAR")) {
				fail("Das ist keine iCalendar-Datei (.ics).");
				return;
			}
			content = file.text;
			fileText.setText(file.name);
			await preview();
		},
	});
	const fetchButton = new Button({
		text: "Einmal abrufen", icon: "sap-icon://download",
		press: async () => {
			const url = address.getValue().trim();
			if (!url) {
				fail("Bitte die Adresse einer .ics-Datei eingeben.");
				return;
			}
			error.setVisible(false);
			dialog.setBusy(true);
			try {
				const r = await post<CalendarImportFetch>("calendar/import/fetch", { url });
				content = r.content;
				fileText.setText(`Abgerufen: ${r.events} ${r.events === 1 ? "Termin" : "Termine"}${r.name ? ` aus „${r.name}“` : ""}`);
			} catch (e) {
				fail(e);
				return;
			} finally {
				dialog.setBusy(false);
			}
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
				showToast(`${r.created} ${r.created === 1 ? "Termin" : "Termine"} importiert, ${r.updated} aktualisiert, ${r.unchanged} schon vorhanden`);
				dialog.close();
			} catch (e) {
				fail(e);
			} finally {
				dialog.setBusy(false);
			}
		},
	});
	const dialog = dialogShell("Termine importieren", "46rem", [
		error,
		new Text({ text: "Übernimmt Termine einmalig aus einem anderen Kalender, z. B. aus dem Export von Outlook, Apple Kalender oder einer anderen Kalender-App. "
			+ "Es entsteht keine Verbindung: Spätere Änderungen in der Quelle kommen nicht automatisch nach. Termine mit derselben UID werden nicht doppelt angelegt." }),
		new VBox({ items: [
			new Label({ text: "In Kalender", labelFor: target }), target,
			new Label({ text: "Datei hochladen" }).addStyleClass("sapUiSmallMarginTop"),
			new HBox({ alignItems: "Center", items: [choose, fileText.addStyleClass("sapUiSmallMarginBegin")] }),
			new Label({ text: "Oder Adresse einer .ics-Datei einmalig abrufen", labelFor: address }).addStyleClass("sapUiSmallMarginTop"),
			new HBox({ alignItems: "Center", width: "100%", items: [new VBox({ width: "100%", items: [address] }), fetchButton.addStyleClass("sapUiTinyMarginBegin")] }),
			updateExisting,
		] }).addStyleClass("sapUiSmallMarginTopBottom"),
		summary, list,
	], [apply]);
	return new Promise((resolve) => {
		dialog.attachAfterClose(() => resolve(imported));
		dialog.open();
	});
}

// ---- Abonnements ---------------------------------------------------------------------------------------------------

/** Neue Adresse anzeigen: nur jetzt sichtbar, kopieren oder direkt in der Kalender-App öffnen (webcal). */
function showFeedAddress(target: VBox, feed: CalendarFeed): void {
	target.destroyItems();
	if (!feed.url) return;
	target.addItem(new MessageStrip({
		type: "Success", showIcon: true,
		text: `Abo-Adresse für „${feed.name}“. Sie ist nur jetzt sichtbar: bitte kopieren und in der Kalender-App unter „Kalender abonnieren“ bzw. „Aus dem Internet“ eintragen.`,
	}));
	target.addItem(copyField(feed.url).addStyleClass("sapUiTinyMarginTop eoFeedUrl"));
	target.addItem(new HBox({ items: [
		new Button({ text: "Kopieren", icon: "sap-icon://copy", press: () => void navigator.clipboard?.writeText(feed.url ?? "").then(() => showToast("Adresse kopiert")) }),
		new Button({ text: "In Kalender-App öffnen", icon: "sap-icon://appointment", type: "Transparent", press: () => { if (feed.webcalUrl) window.location.href = feed.webcalUrl; } })
			.addStyleClass("sapUiTinyMarginBegin"),
	] }).addStyleClass("sapUiTinyMarginTop"));
}

const confirmAction = (text: string, action: string) => new Promise<boolean>((done) => MessageBox.confirm(text, {
	actions: [action, MessageBox.Action.CANCEL], emphasizedAction: action, onClose: (a: string) => done(a === action),
}));

/**
 * Kalender abonnieren (iCal): geheime Adresse für einen oder mehrere sichtbare Kalender und auf Wunsch die eigenen
 * Einsätze. Andere Kalender-Apps (Outlook, Apple Kalender, Android) zeigen die Termine nur lesend und mit etwas Verzögerung.
 * Die Adresse ist nur nach dem Erzeugen sichtbar und lässt sich jederzeit neu erzeugen oder widerrufen.
 */
export async function openFeedsDialog(all: CalendarResponse[], preselect?: string): Promise<void> {
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const fresh = new VBox();
	const list = new List({ noDataText: "Noch keine Abo-Adresse angelegt.", headerText: "Ihre Abo-Adressen" });
	// Kalenderliste der Seite ist eventuell noch nicht geladen: dann selbst holen, damit die Vorauswahl stimmt.
	const source = all?.length ? all : await get<CalendarResponse[]>("calendar/calendars").catch(() => [] as CalendarResponse[]);
	const visible = source.filter((x) => x.isActive);
	const calendarsBox = new MultiComboBox({ width: "100%", placeholder: "Kalender wählen" });
	for (const c of visible) calendarsBox.addItem(new Item({ key: c.id, text: `${c.name} (${calendarKindText(c)})` }));
	calendarsBox.setSelectedKeys(preselect && visible.some((c) => c.id === preselect) ? [preselect]
		: [...visible.filter((c) => c.kind === "personal" && c.access === "manage"), ...visible].map((c) => c.id).slice(0, 1));
	const planning = new CheckBox({ text: "Meine Einsätze (Baustellenplanung)", selected: false, visible: session.has("planning.read") });
	const label = new Input({ width: "100%", maxLength: 100, placeholder: "z. B. Handy oder Outlook (optional)" });
	const fail = (e: unknown) => {
		error.setText(problemMessage(e));
		error.setVisible(true);
	};
	const load = async () => {
		const feeds = await get<CalendarFeed[]>("calendar/feeds");
		list.destroyItems();
		for (const f of feeds) {
			const details = [f.label ? [...f.calendarNames, ...(f.includePlanning ? ["Meine Einsätze"] : [])].join(", ") : null,
				`Angelegt ${dateTime(f.createdAt)}`, `zuletzt abgerufen ${dateTime(f.lastAccessAt)}`].filter(Boolean).join(", ");
			list.addItem(new CustomListItem({
				content: [new HBox({
					alignItems: "Center", justifyContent: "SpaceBetween", width: "100%", wrap: "Wrap",
					items: [
						new VBox({ items: [new Text({ text: f.name }), new Text({ text: details }).addStyleClass("eoMuted")] }),
						new HBox({ items: [
							new Button({
								text: "Neue Adresse", icon: "sap-icon://refresh", type: "Transparent",
								tooltip: "Neue Adresse erzeugen; die bisherige gilt danach nicht mehr",
								press: async () => {
									if (!await confirmAction(`Neue Adresse für „${f.name}“ erzeugen? Die bisherige Adresse gilt sofort nicht mehr; Abonnements müssen mit der neuen Adresse neu eingerichtet werden.`, "Neu erzeugen")) return;
									try {
										showFeedAddress(fresh, await post<CalendarFeed>(`calendar/feeds/${f.id}/rotate`));
										await load();
									} catch (e) {
										fail(e);
									}
								},
							}),
							new Button({
								text: "Widerrufen", type: "Reject",
								press: async () => {
									if (!await confirmAction(`Adresse für „${f.name}“ widerrufen? Abonnements erhalten danach keine Termine mehr.`, "Widerrufen")) return;
									try {
										await del(`calendar/feeds/${f.id}`);
										fresh.destroyItems();
										showToast("Adresse widerrufen");
										await load();
									} catch (e) {
										fail(e);
									}
								},
							}).addStyleClass("sapUiTinyMarginBegin"),
						] }),
					],
				}).addStyleClass("sapUiTinyMarginTopBottom sapUiSmallMarginBeginEnd")],
			}));
		}
	};
	const create = new Button({
		text: "Adresse erzeugen", icon: "sap-icon://chain-link", type: "Emphasized",
		press: async () => {
			error.setVisible(false);
			const calendarIds = calendarsBox.getSelectedKeys();
			if (!calendarIds.length && !planning.getSelected()) {
				error.setText("Bitte mindestens einen Kalender oder die eigenen Einsätze wählen.");
				error.setVisible(true);
				return;
			}
			try {
				const feed = await post<CalendarFeed>("calendar/feeds", { calendarIds, includePlanning: planning.getSelected(), name: label.getValue().trim() || null });
				showFeedAddress(fresh, feed);
				if (feed.url) await navigator.clipboard?.writeText(feed.url).then(() => showToast("Adresse kopiert")).catch(() => undefined);
				label.setValue("");
				await load();
			} catch (e) {
				fail(e);
			}
		},
	});
	await load().catch(fail);
	dialogShell("Kalender abonnieren", "46rem", [
		error,
		new Text({ text: "Mit einer Abo-Adresse (iCal) zeigen andere Kalender-Apps wie Outlook, Apple Kalender oder der Kalender auf dem Handy Ihre Termine an: nur lesend, "
			+ "mit etwas Verzögerung, drei Monate zurück und zwölf Monate voraus. Wer die Adresse kennt, sieht die Termine. Bitte nicht weitergeben und bei Bedarf neu erzeugen oder widerrufen." }),
		new VBox({ items: [
			new Label({ text: "Kalender", labelFor: calendarsBox }), calendarsBox, planning,
			new Label({ text: "Bezeichnung", labelFor: label }), label,
			new HBox({ justifyContent: "End", items: [create] }).addStyleClass("sapUiTinyMarginTop"),
		] }).addStyleClass("sapUiSmallMarginTopBottom"),
		fresh, list,
	], []).open();
}

/** Eingabefeld mit Kopierknopf (z. B. Weiterleitungs-URI). */
export function copyField(value: string): HBox {
	const input = new Input({ value, editable: false, width: "100%" });
	return new HBox({ width: "100%", items: [input, new Button({ icon: "sap-icon://copy", tooltip: "Kopieren", press: () => void navigator.clipboard?.writeText(value).then(() => showToast("Kopiert")) })] });
}

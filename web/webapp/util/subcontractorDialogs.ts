/**
 * Dialoge des Subunternehmerportals in der Verwaltung und in der Bauakte: Subunternehmer anlegen, Zugang einladen,
 * Bauakte freigeben (Zeitraum, Bereiche, einzelne Dokumente), Termine pflegen und Rückmeldungen beantworten.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import MessageBox from "sap/m/MessageBox";
import MessageStrip from "sap/m/MessageStrip";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Text from "sap/m/Text";
import TextArea from "sap/m/TextArea";
import VBox from "sap/m/VBox";
import List from "sap/m/List";
import FeedListItem from "sap/m/FeedListItem";
import MultiComboBox from "sap/m/MultiComboBox";
import ListItem from "sap/ui/core/ListItem";
import { del, get, post, problemMessage, put } from "./api";
import { openForm, type Field, type FormHandle } from "./forms";
import { uuidv7 } from "./ids";
import type { ContactResponse, FileResponse } from "./models";
import { session } from "./session";
import {
	appointmentText, SHARE_AREAS, shareableDocument, type SubcontractorAccountCreated, type SubcontractorAppointment, type SubcontractorDetail,
	type SubcontractorListItem, type SubcontractorMessage, type SubcontractorShare,
} from "./subcontractors";

interface SupplierOption { id: string; name: string; email: string | null; phone: string | null; isActive: boolean }

/** Subunternehmer anlegen oder ändern; Name und Kontaktdaten lassen sich aus Kontakt oder Lieferant übernehmen. */
export async function editSubcontractor(item: SubcontractorDetail | null): Promise<SubcontractorDetail | null> {
	const suppliers = session.has("materials.read") && session.moduleOn("materials")
		? await get<SupplierOption[]>("suppliers").catch(() => [] as SupplierOption[]) : [];
	const fill = (form: FormHandle, source: { name: string; email: string | null; phone: string | null }) => {
		if (!form.get("name")) form.set("name", source.name);
		if (!form.get("email") && source.email) form.set("email", source.email);
		if (!form.get("phone") && source.phone) form.set("phone", source.phone);
	};
	const fields: Field[] = [
		{ key: "contactId", label: "Aus Kontakt übernehmen", type: "customer", displayText: undefined,
			help: "Optional: vorhandener Kontakt (z. B. Firma aus der Kundenkartei); Name und Kontaktdaten werden übernommen.",
			onChange: (value, form) => {
				if (typeof value === "string" && value) void get<ContactResponse>(`contacts/${value}`).then((c) => fill(form, c)).catch(() => undefined);
			} },
		...(suppliers.length ? [{
			key: "supplierId", label: "Aus Lieferant übernehmen", type: "combo" as const,
			options: suppliers.filter((s) => s.isActive).map((s) => ({ key: s.id, text: s.name })),
			onChange: (value: unknown, form: FormHandle) => {
				const s = suppliers.find((x) => x.id === value);
				if (s) fill(form, s);
			},
		}] : []),
		{ key: "name", label: "Firma", required: true, maxLength: 200 },
		{ key: "trade", label: "Gewerk", maxLength: 100, placeholder: "z. B. Fliesen, Bodenbelag, Heizung" },
		{ key: "email", label: "E-Mail", type: "email", maxLength: 320 },
		{ key: "phone", label: "Telefon", maxLength: 50 },
		{ key: "notes", label: "Interne Notiz", type: "textarea", rows: 2, maxLength: 2000, help: "Nur für das Büro sichtbar, nie im Portal." },
		{ key: "isActive", label: "Aktiv", type: "switch", help: "Inaktive Subunternehmer sehen im Portal nichts mehr." },
	];
	return openForm<SubcontractorDetail>({
		title: item ? "Subunternehmer bearbeiten" : "Subunternehmer anlegen", width: "40rem",
		initial: item ? { ...item } : { isActive: true },
		fields,
		submit: async (v) => {
			const id = item?.id ?? uuidv7();
			const text = (k: string) => (v[k] ? String(v[k]).trim() || null : null);
			return put<SubcontractorDetail>(`subcontractors/${id}`, {
				name: v.name, trade: text("trade"), email: text("email"), phone: text("phone"), notes: text("notes"),
				contactId: text("contactId"), supplierId: text("supplierId"), isActive: !!v.isActive, version: item?.version,
			});
		},
	});
}

/** Einmalpasswort und Einladung anzeigen (nur jetzt sichtbar). */
function showAccess(created: SubcontractorAccountCreated, title: string): void {
	const mail = created.emailed
		? `Die Einladung mit den Zugangsdaten wurde an ${created.account.email ?? "die E-Mail-Adresse"} gesendet.`
		: "Es wurde keine E-Mail gesendet (kein E-Mail-Konto eingerichtet oder Versand der Zugangsdaten abgeschaltet). Bitte geben Sie die Daten sicher weiter.";
	MessageBox.information(`${mail}\n\nAnmeldung: ${created.portalUrl}\nBenutzername: ${created.account.userName}\nEinmalpasswort: ${created.oneTimePassword}\n\n`
		+ "Das Einmalpasswort ist nur jetzt sichtbar. Bei der ersten Anmeldung vergibt der Subunternehmer ein eigenes Passwort. "
		+ "Das Portal steht auch in der App EstrichONE zur Verfügung.", { title });
}

/** Zugang (Benutzerkonto mit Rolle Subunternehmer) anlegen und einladen. */
export async function createAccount(firm: SubcontractorDetail): Promise<boolean> {
	const created = await openForm<SubcontractorAccountCreated>({
		title: "Zugang anlegen und einladen", width: "36rem",
		intro: "Der Zugang sieht nur Baustellen, die Sie dieser Firma freigeben. Er zählt nicht als Mitarbeiter (Planung, Personal, Verzeichnis).",
		initial: { email: firm.email ?? "" },
		fields: [
			{ key: "displayName", label: "Name", required: true, maxLength: 200, placeholder: "z. B. Vor- und Nachname des Bauleiters" },
			{ key: "email", label: "E-Mail", type: "email", required: true, maxLength: 320, help: "An diese Adresse geht die Einladung; sie ist auch der Anmeldename." },
		],
		submitText: "Anlegen und einladen",
		submit: (v) => post<SubcontractorAccountCreated>(`subcontractors/${firm.id}/accounts`, { displayName: v.displayName, email: v.email }),
	});
	if (created) showAccess(created, "Zugang angelegt");
	return !!created;
}

export async function resetAccount(firm: SubcontractorDetail, userId: string): Promise<void> {
	const created = await post<SubcontractorAccountCreated>(`subcontractors/${firm.id}/accounts/${userId}/reset-password`);
	showAccess(created, "Neues Einmalpasswort");
}

export async function setAccountActive(firm: SubcontractorDetail, userId: string, active: boolean): Promise<void> {
	await post(`subcontractors/${firm.id}/accounts/${userId}/${active ? "activate" : "deactivate"}`);
}

/** Dokumente der Bauakte, die freigegeben werden dürfen (ohne Angebote, Aufträge, Rechnungen). */
async function shareableDocuments(bauakteId: string): Promise<{ key: string; text: string; additionalText?: string }[]> {
	const files = await get<FileResponse[]>(`bauakten/${bauakteId}/files`, { kind: "document" }).catch(() => [] as FileResponse[]);
	const superseded = new Set(files.map((f) => f.previousVersionId).filter(Boolean));
	return files.filter((f) => f.state === "stored" && !superseded.has(f.id) && shareableDocument(f.category) && f.category !== "plan")
		.map((f) => ({ key: f.id, text: f.originalName, additionalText: f.folder ?? undefined }));
}

/**
 * Bauakte für einen Subunternehmer freigeben bzw. Freigabe ändern. Aus der Bauakte (bauakteId) wird der Subunternehmer
 * gewählt, aus der Verwaltung (firmId) die Bauakte.
 */
export async function editShare(options: { share?: SubcontractorShare; firmId?: string; bauakteId?: string; bauakteTitle?: string }):
	Promise<SubcontractorShare | null> {
	const share = options.share;
	const bauakteId = share?.bauakteId ?? options.bauakteId;
	const firms = !share && !options.firmId
		? (await get<SubcontractorListItem[]>("subcontractors")).filter((f) => f.isActive) : [];
	if (!share && !options.firmId && firms.length === 0) {
		MessageBox.information("Bitte legen Sie zuerst unter Verwaltung › Subunternehmer einen Subunternehmer an.", { title: "Kein Subunternehmer" });
		return null;
	}
	const documents = bauakteId ? await shareableDocuments(bauakteId) : [];
	const fields: Field[] = [
		...(share ? [{ key: "info0", type: "info" as const, label: `${share.subcontractorName}: ${[share.bauakteNumber, share.bauakteTitle].filter(Boolean).join(" ")}` }]
			: options.firmId
				? [{ key: "bauakteId", label: "Bauakte", type: "bauakte" as const, required: true,
					onChange: (value: unknown, form: FormHandle) => {
						const multi = form.control("documentFileIds") as MultiComboBox | undefined;
						if (!multi || typeof value !== "string" || !value) return;
						void shareableDocuments(value).then((list) => {
							multi.removeAllItems();
							for (const d of list) multi.addItem(new ListItem({ key: d.key, text: d.text, additionalText: d.additionalText }));
						});
					} }]
				: [{ key: "subcontractorId", label: "Subunternehmer", type: "select" as const, required: true,
					options: firms.map((f) => ({ key: f.id, text: f.trade ? `${f.name} (${f.trade})` : f.name })) }]),
		{ key: "validFrom", label: "Freigabe ab", type: "date", help: "Leer: ab sofort." },
		{ key: "validUntil", label: "Freigabe bis", type: "date", help: "Leer: unbefristet. Nach dem letzten Tag sieht der Subunternehmer die Baustelle nicht mehr.",
			validate: (value, values) => value && values.validFrom && String(value) < String(values.validFrom) ? "Das Ende liegt vor dem Beginn." : null },
		{ key: "areas", label: "Bereiche", type: "section" },
		...SHARE_AREAS.map((a) => ({ key: a.key, label: a.label, type: "checkbox" as const, placeholder: areaHelp(a.key) })),
		{ key: "documentFileIds", label: "Freigegebene Dokumente", type: "multi", options: documents,
			placeholder: documents.length ? "Dokumente auswählen" : "Keine freigebbaren Dokumente",
			help: "Nur mit Bereich „Dokumente“. Angebote, Aufträge und Rechnungen (Preise) lassen sich nicht freigeben; Pläne sind über „Pläne“ freigegeben." },
		{ key: "info", label: "Hinweis an den Subunternehmer", type: "textarea", rows: 3, maxLength: 3000,
			placeholder: "z. B. Leistungsumfang, Ansprechpartner, Besonderheiten. Erscheint unter „Infos und Hinweise“." },
	];
	const initial: Record<string, unknown> = share
		? { ...share }
		: { showPlans: true, showDocuments: false, showInfo: true, showAppointments: true, showPhotos: false, allowUpload: true, allowMessages: true,
			documentFileIds: [], bauakteId: options.bauakteId, subcontractorId: firms[0]?.id };
	return openForm<SubcontractorShare>({
		title: share ? "Freigabe bearbeiten" : "Für Subunternehmer freigeben", width: "42rem",
		intro: share ? undefined : "Der Subunternehmer sieht im Portal und in der App nur diese Baustelle mit den gewählten Bereichen. Keine Preise, keine internen Notizen.",
		initial, fields,
		submitText: share ? undefined : "Freigeben",
		submit: async (v) => {
			const date = (k: string) => (v[k] ? String(v[k]) : null);
			const body = {
				subcontractorId: share?.subcontractorId ?? options.firmId ?? v.subcontractorId,
				bauakteId: share?.bauakteId ?? options.bauakteId ?? v.bauakteId,
				validFrom: date("validFrom"), validUntil: date("validUntil"),
				...Object.fromEntries(SHARE_AREAS.map((a) => [a.key, !!v[a.key]])),
				info: v.info ? String(v.info) : null,
				documentFileIds: v.showDocuments ? (v.documentFileIds as string[] | undefined) ?? [] : [],
				version: share?.version,
			};
			return put<SubcontractorShare>(`subcontractors/shares/${share?.id ?? uuidv7()}`, body);
		},
	});
}

function areaHelp(key: string): string {
	switch (key) {
		case "showPlans": return "Dokumente der Art „Plan“ ansehen und herunterladen";
		case "showDocuments": return "Einzeln ausgewählte Dokumente";
		case "showInfo": return "Hinweise und Zugang der Bauakte sowie Ihr Hinweis";
		case "showAppointments": return "Termine dieser Freigabe";
		case "showPhotos": return "Fotos der Bauakte (ohne Uploads anderer Subunternehmer)";
		case "allowUpload": return "Fotos und Dokumente hochladen";
		default: return "Rückmeldungen an das Büro schreiben";
	}
}

/** Freigabe beenden (mit Rückfrage). */
export async function endShare(share: SubcontractorShare): Promise<boolean> {
	const ok = await new Promise<boolean>((resolve) => MessageBox.confirm(
		`Freigabe für „${share.subcontractorName}“ beenden? Der Subunternehmer sieht die Baustelle danach nicht mehr. Seine Uploads bleiben in der Bauakte.`,
		{ title: "Freigabe beenden", actions: ["Beenden", MessageBox.Action.CANCEL], emphasizedAction: "Beenden", onClose: (a: unknown) => resolve(a === "Beenden") }));
	if (!ok) return false;
	await del(`subcontractors/shares/${share.id}`);
	return true;
}

/** Termine einer Freigabe: Liste mit Anlegen, Ändern und Löschen. */
export function openAppointments(share: SubcontractorShare, changed: () => void): void {
	let items = [...share.appointments];
	const table = new Table({ noDataText: "Noch keine Termine.", columns: [
		new Column({ header: new Text({ text: "Termin" }) }), new Column({ header: new Text({ text: "Bezeichnung" }) }),
		new Column({ header: new Text({ text: "" }), hAlign: "End", width: "6rem" }),
	] });
	const render = () => {
		table.removeAllItems();
		for (const a of items) {
			table.addItem(new ColumnListItem({ cells: [
				new Text({ text: appointmentText(a) }),
				new Text({ text: a.note ? `${a.title}\n${a.note}` : a.title }),
				new VBox({ renderType: "Bare", items: [
					new Button({ icon: "sap-icon://edit", type: "Transparent", tooltip: "Termin bearbeiten", press: () => void edit(a) }),
					new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: "Termin löschen", press: () => void remove(a) }),
				] }),
			] }));
		}
	};
	const edit = async (a: SubcontractorAppointment | null) => {
		const saved = await openForm<SubcontractorAppointment>({
			title: a ? "Termin bearbeiten" : "Termin anlegen", width: "34rem", initial: a ? { ...a } : {},
			fields: [
				{ key: "date", label: "Datum", type: "date", required: true },
				{ key: "endDate", label: "Bis (mehrtägig)", type: "date" },
				{ key: "startTime", label: "Beginn", type: "time" },
				{ key: "endTime", label: "Ende", type: "time" },
				{ key: "title", label: "Bezeichnung", required: true, maxLength: 200, placeholder: "z. B. Fliesen Bad EG" },
				{ key: "note", label: "Hinweis", type: "textarea", rows: 2, maxLength: 2000 },
			],
			submit: (v) => put<SubcontractorAppointment>(`subcontractors/shares/${share.id}/appointments/${a?.id ?? uuidv7()}`, {
				date: v.date, endDate: v.endDate || null, startTime: v.startTime || null, endTime: v.endTime || null, title: v.title, note: v.note || null,
			}),
		});
		if (saved) {
			items = [...items.filter((x) => x.id !== saved.id), saved].sort((x, y) => x.date.localeCompare(y.date));
			render();
			changed();
		}
	};
	const remove = async (a: SubcontractorAppointment) => {
		try {
			await del(`subcontractors/shares/${share.id}/appointments/${a.id}`);
			items = items.filter((x) => x.id !== a.id);
			render();
			changed();
		} catch (error) {
			MessageBox.error(problemMessage(error));
		}
	};
	render();
	const dialog = new Dialog({
		title: `Termine: ${share.subcontractorName}`, contentWidth: "40rem", resizable: true, draggable: true,
		content: [new MessageStrip({ text: share.showAppointments ? "Termine erscheinen im Portal und in der App des Subunternehmers."
			: "Der Bereich „Termine“ ist für diese Freigabe aus; die Termine sind im Portal nicht sichtbar.", type: share.showAppointments ? "Information" : "Warning",
		showIcon: true }).addStyleClass("sapUiSmallMargin"), table],
		buttons: [new Button({ text: "Termin anlegen", icon: "sap-icon://add", type: "Emphasized", press: () => void edit(null) }),
			new Button({ text: "Schließen", press: () => dialog.close() })],
		afterClose: () => dialog.destroy(),
	});
	dialog.open();
}

/** Rückmeldungen einer Freigabe lesen (markiert sie gelesen) und beantworten. */
export async function openMessages(share: SubcontractorShare, changed: () => void): Promise<void> {
	let messages = await get<SubcontractorMessage[]>(`subcontractors/shares/${share.id}/messages`);
	changed();
	const list = new List({ noDataText: "Noch keine Nachrichten.", showSeparators: "Inner" });
	const render = () => {
		list.removeAllItems();
		for (const m of messages) {
			list.addItem(new FeedListItem({ sender: m.fromOffice ? `${m.authorName} (Büro)` : `${m.authorName} (${share.subcontractorName})`,
				text: m.text, timestamp: new Date(m.createdAt).toLocaleString("de-DE", { dateStyle: "short", timeStyle: "short" }), showIcon: false }));
		}
	};
	const reply = new TextArea({ width: "100%", rows: 3, maxLength: 4000, placeholder: "Antwort an den Subunternehmer", enabled: share.allowMessages });
	render();
	const dialog = new Dialog({
		title: `Nachrichten: ${share.subcontractorName}`, contentWidth: "40rem", resizable: true, draggable: true,
		content: [list, new VBox({ items: [reply] }).addStyleClass("sapUiSmallMargin")],
		buttons: [
			new Button({ text: "Antworten", type: "Emphasized", enabled: share.allowMessages, press: async () => {
				if (!reply.getValue().trim()) return;
				try {
					messages = await post<SubcontractorMessage[]>(`subcontractors/shares/${share.id}/messages`, { text: reply.getValue() });
					reply.setValue("");
					render();
				} catch (error) {
					MessageBox.error(problemMessage(error));
				}
			} }),
			new Button({ text: "Schließen", press: () => dialog.close() }),
		],
		afterClose: () => dialog.destroy(),
	});
	dialog.open();
}

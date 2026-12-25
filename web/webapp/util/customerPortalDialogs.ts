/** Dialoge des Kundenportals mit Anmeldung: Zugang anlegen und einladen, Bauakte für den Kunden freigeben. */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import CheckBox from "sap/m/CheckBox";
import HBox from "sap/m/HBox";
import Input from "sap/m/Input";
import Label from "sap/m/Label";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import GroupHeaderListItem from "sap/m/GroupHeaderListItem";
import CustomListItem from "sap/m/CustomListItem";
import MessageBox from "sap/m/MessageBox";
import MessageStrip from "sap/m/MessageStrip";
import MessageToast from "sap/m/MessageToast";
import SearchField from "sap/m/SearchField";
import Text from "sap/m/Text";
import TextArea from "sap/m/TextArea";
import Title from "sap/m/Title";
import VBox from "sap/m/VBox";
import FlexItemData from "sap/m/FlexItemData";
import { post, problemMessage, put } from "./api";
import { openForm } from "./forms";
import { date } from "./format";
import { appointmentText } from "./subcontractors";
import { filesByKind, sortAppointments, type CustomerAccount, type CustomerAppointment, type CustomerInvite, type CustomerShare, type CustomerShareResult } from "./customerPortal";

/** Ergebnis einer Einladung; der Link ist nur jetzt sichtbar. */
function showInvite(invite: CustomerInvite): void {
	if (!invite.link) {
		MessageToast.show(invite.message);
		return;
	}
	const link = new Input({ value: invite.link, editable: false, width: "100%" });
	const dialog = new Dialog({
		title: "Link für den Kunden", contentWidth: "36rem",
		content: [new VBox({ renderType: "Bare", items: [
			new Text({ text: invite.message }).addStyleClass("sapUiSmallMarginBottom"),
			new Label({ text: "Persönlicher Link", labelFor: link }), link,
			new Text({ text: "Der Link ist nur jetzt sichtbar. Wer ihn öffnet, kann das Passwort des Zugangs festlegen. Bitte nur an den Kunden weitergeben." }).addStyleClass("eoHelpText"),
		] }).addStyleClass("sapUiSmallMargin")],
		beginButton: new Button({ text: "Link kopieren", icon: "sap-icon://copy", type: "Emphasized", press: () => {
			void navigator.clipboard.writeText(invite.link!).then(() => MessageToast.show("Link kopiert"), () => MessageBox.information("Bitte den Link markieren und kopieren."));
		} }),
		endButton: new Button({ text: "Schließen", press: () => dialog.close() }),
		afterClose: () => dialog.destroy(),
	});
	dialog.open();
}

/** Zugang für einen Kunden anlegen; die Einladung geht nur mit gesetztem Haken per E-Mail hinaus. */
export async function createCustomerAccount(contactId: string, initial: { name: string; email: string }): Promise<boolean> {
	const invite = await openForm<CustomerInvite>({
		title: "Zugang zum Kundenportal anlegen", width: "36rem",
		intro: "Der Zugang sieht nur Baustellen dieses Kunden, die Sie freigeben. Das Passwort wählt der Kunde selbst.",
		initial: { ...initial, sendMail: true },
		fields: [
			{ key: "name", label: "Name", required: true, maxLength: 200 },
			{ key: "email", label: "E-Mail", type: "email", required: true, maxLength: 254, help: "Damit meldet sich der Kunde an." },
			{ key: "sendMail", label: "Einladung per E-Mail senden", type: "checkbox", help: "Ohne Haken erhalten Sie einen Link zum Weitergeben." },
		],
		submitText: "Zugang anlegen",
		submit: (v) => post<CustomerInvite>(`customer-portal/customers/${contactId}/accounts`, { name: v.name, email: v.email, sendMail: !!v.sendMail }),
	});
	if (invite) showInvite(invite);
	return !!invite;
}

/** Neuer Link: für die erste Einrichtung oder ein neues Passwort. */
export async function inviteCustomerAccount(account: CustomerAccount): Promise<boolean> {
	const invite = await openForm<CustomerInvite>({
		title: account.hasPassword ? "Neues Passwort ermöglichen" : "Erneut einladen", width: "34rem",
		intro: account.hasPassword ? "Der Kunde wählt über den Link ein neues Passwort. Bis dahin gilt das bisherige." : "Der Kunde erhält einen neuen Link. Der bisherige verliert seine Gültigkeit.",
		initial: { sendMail: true },
		fields: [{ key: "sendMail", label: `Per E-Mail an ${account.email} senden`, type: "checkbox", help: "Ohne Haken erhalten Sie einen Link zum Weitergeben." }],
		submitText: "Link erstellen",
		submit: (v) => post<CustomerInvite>(`customer-portal/accounts/${account.id}/invite`, { sendMail: !!v.sendMail }),
	});
	if (invite) showInvite(invite);
	return !!invite;
}

/** Bauakte für den Kunden freigeben oder Freigabe ändern: Hinweise, Termine, Dateien, Nachrichten. */
export function editCustomerShare(share: CustomerShare): Promise<CustomerShareResult | null> {
	return new Promise((resolve) => {
		let result: CustomerShareResult | null = null;
		let appointments = sortAppointments(share.appointments);
		const selected = new Set(share.files.filter((f) => f.shared).map((f) => f.id));

		const error = new MessageStrip({ type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");
		const info = new TextArea({ value: share.info ?? "", rows: 4, width: "100%", maxLength: 3000, growing: true, growingMaxLines: 12,
			placeholder: "z. B. ab wann der Estrich betreten werden darf oder was vor Beginn zu erledigen ist" });

		const dates = new List({ noDataText: "Noch kein Termin. Die Einsatzplanung wird nicht automatisch gezeigt.", showSeparators: "Inner" });
		const renderDates = () => {
			dates.destroyItems();
			appointments.forEach((a, index) => dates.addItem(new CustomListItem({ content: [new HBox({ alignItems: "Center", renderType: "Bare", items: [
				new VBox({ renderType: "Bare", layoutData: new FlexItemData({ growFactor: 1, minWidth: "0" }), items: [
					new Text({ text: a.title }).addStyleClass("eoStrong"), new Text({ text: [appointmentText(a), a.note].filter(Boolean).join(", ") }).addStyleClass("eoMuted")] }),
				new Button({ icon: "sap-icon://edit", type: "Transparent", tooltip: "Termin bearbeiten", press: () => void editDate(index) }),
				new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: "Termin entfernen", press: () => {
					appointments = appointments.filter((_, i) => i !== index);
					renderDates();
				} }),
			] }).addStyleClass("sapUiTinyMargin")] })));
		};
		const editDate = async (index: number | null) => {
			const old = index === null ? null : appointments[index];
			const saved = await openForm<CustomerAppointment>({
				title: old ? "Termin bearbeiten" : "Termin hinzufügen", width: "34rem", initial: old ? { ...old } : {},
				fields: [
					{ key: "title", label: "Bezeichnung", required: true, maxLength: 200, placeholder: "z. B. Estrich verlegen" },
					{ key: "date", label: "Datum", type: "date", required: true },
					{ key: "endDate", label: "Bis (mehrtägig)", type: "date" },
					{ key: "startTime", label: "Beginn", type: "time" },
					{ key: "endTime", label: "Ende", type: "time" },
					{ key: "note", label: "Hinweis", type: "textarea", rows: 2, maxLength: 1000 },
				],
				submitText: "Übernehmen",
				submit: (v) => Promise.resolve({ title: v.title, date: v.date, endDate: v.endDate || null, startTime: v.startTime || null, endTime: v.endTime || null, note: v.note || null } as CustomerAppointment),
			});
			if (!saved) return;
			appointments = sortAppointments([...appointments.filter((_, i) => i !== index), saved]);
			renderDates();
		};
		renderDates();

		const chosen = new Text();
		const files = new List({ mode: "MultiSelect", includeItemInSelection: true, noDataText: share.files.length ? "Keine passende Datei gefunden." : "Diese Bauakte hat noch keine Dateien, die sich freigeben lassen.", showSeparators: "Inner",
			selectionChange: (e) => {
				for (const item of e.getParameter("listItems") ?? []) {
					if (item.getSelected()) selected.add(String(item.data("id")));
					else selected.delete(String(item.data("id")));
				}
				renderCount();
			} });
		const renderCount = () => chosen.setText(`${selected.size} von ${share.files.length} ausgewählt`);
		const renderFiles = (search = "") => {
			files.destroyItems();
			for (const group of filesByKind(share.files, search)) {
				files.addItem(new GroupHeaderListItem({ title: group.title }));
				for (const f of group.files) {
					files.addItem(new StandardListItem({ title: f.name, info: date(f.createdAt), icon: f.kind === "photo" ? "sap-icon://picture" : "sap-icon://document",
						selected: selected.has(f.id) }).data("id", f.id) as StandardListItem);
				}
			}
			renderCount();
		};
		renderFiles();

		const allow = new CheckBox({ text: "Der Kunde kann Nachrichten und Dateien senden", selected: share.allowMessages, wrapping: true });
		const mails = new CheckBox({ text: "Kunden bei Neuem automatisch per E-Mail informieren", selected: share.mailUpdates, wrapping: true, select: (e) => {
			notify.setSelected(!!e.getParameter("selected"));
		} });
		const notify = new CheckBox({ text: "Auch über diese Änderung informieren", selected: share.mailUpdates, wrapping: true });
		const head = (text: string) => new Title({ text, level: "H4" }).addStyleClass("sapUiSmallMarginTop");
		const dialog = new Dialog({
			title: share.shared ? "Freigabe für den Kunden bearbeiten" : "Für den Kunden freigeben", contentWidth: "46rem", resizable: true, draggable: true,
			content: [new VBox({ renderType: "Bare", items: [
				error,
				new Text({ text: "Der Kunde sieht Bezeichnung, Anschrift und Stand der Baustelle und dazu nur, was Sie hier angeben. Preise, interne Notizen und die Planung sieht er nie." }).addStyleClass("eoHelpText"),
				new Label({ text: "Hinweise für den Kunden", labelFor: info }).addStyleClass("sapUiSmallMarginTop"), info,
				new HBox({ alignItems: "Center", justifyContent: "SpaceBetween", renderType: "Bare", items: [head("Termine"),
					new Button({ text: "Termin hinzufügen", icon: "sap-icon://add", type: "Transparent", press: () => void editDate(null) })] }), dates,
				new HBox({ alignItems: "Center", justifyContent: "SpaceBetween", renderType: "Bare", items: [head("Dokumente und Fotos"), chosen] }),
				new Text({ text: "Angebote, Aufträge und Rechnungen lassen sich nicht freigeben." }).addStyleClass("eoHelpText"),
				...(share.files.length > 8 ? [new SearchField({ placeholder: "Datei suchen", liveChange: (e) => renderFiles(e.getParameter("newValue") ?? "") })] : []), files,
				head("Nachrichten"), allow,
				head("Benachrichtigung"), mails, notify,
				new Text({ text: "Die E-Mail nennt, was neu ist: Termine, Dokumente, Fotos, Hinweise, Ihre Nachrichten und den Stand der Baustelle. Ein neuer Stand geht zehn Minuten nach der Änderung hinaus." }).addStyleClass("eoHelpText"),
			] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: share.shared ? "Speichern" : "Freigeben", type: "Emphasized", press: async () => {
				error.setVisible(false);
				dialog.setBusy(true);
				try {
					result = await put<CustomerShareResult>(`customer-portal/bauakten/${share.bauakteId}`, {
						info: info.getValue().trim() || null, allowMessages: allow.getSelected(), appointments, fileIds: [...selected], version: share.version, mailUpdates: mails.getSelected(), notifyByMail: notify.getSelected(),
					});
					dialog.close();
				} catch (e) {
					error.setText(problemMessage(e)).setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			} }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => { dialog.destroy(); resolve(result); },
		});
		dialog.open();
	});
}

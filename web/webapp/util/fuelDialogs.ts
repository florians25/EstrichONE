/**
 * Tankbelege im Web: Beleg ansehen (Foto, Angaben, Hinweise, Prüfen/Freigeben/Ablehnen/Erstatten), erfassen bzw.
 * korrigieren und die letzten Belege eines Fahrzeugs (Geräte & Fahrzeuge).
 */
import Dialog from "sap/m/Dialog";
import MessageBox from "sap/m/MessageBox";
import Button from "sap/m/Button";
import Image from "sap/m/Image";
import Text from "sap/m/Text";
import Title from "sap/m/Title";
import Label from "sap/m/Label";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import FlexBox from "sap/m/FlexBox";
import MessageStrip from "sap/m/MessageStrip";
import ObjectStatus from "sap/m/ObjectStatus";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import Link from "sap/m/Link";
import TextArea from "sap/m/TextArea";
import Input from "sap/m/Input";
import Select from "sap/m/Select";
import DatePicker from "sap/m/DatePicker";
import TimePicker from "sap/m/TimePicker";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Toolbar from "sap/m/Toolbar";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import ObjectNumber from "sap/m/ObjectNumber";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import CoreTitle from "sap/ui/core/Title";
import Item from "sap/ui/core/Item";
import InvisibleText from "sap/ui/core/InvisibleText";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Control from "sap/ui/core/Control";
import { del, get, post, problemMessage, put } from "./api";
import { date, dateTime, money } from "./format";
import { uuidv7 } from "./ids";
import { AUTO_NUMBER } from "./numberField";
import { uploadLoose, fileUrl } from "./looseUpload";
import { navTo } from "./navigation";
import { showToast } from "./toast";
import {
	allowedDecisions, checkItem, consumption, decisionTexts, fuelStatus, itemKinds, itemPrice, itemsTotal, itemUses, km, liters, monthText, parseNumber,
	paymentMethods, pricePerLiter, settleText, timeText, type FuelDecision, type FuelItemDraft, type FuelReceiptResponse, type FuelVehicleStatistics,
} from "./fuel";

export interface FuelVehicleOption {
	id: string;
	kind: string;
	name: string;
	identifier: string | null;
	tankCapacityLiters: number | null;
	lastOdometerKm: number | null;
	lastFuelType: string | null;
}

export interface FuelOptions {
	vehicles: FuelVehicleOption[];
	suggestedVehicleId: string | null;
	today: string;
	/** Tankstellen aus bisherigen Belegen, häufigste zuerst. */
	stations: string[];
	/** Letzter eigener Kilometerstand ohne Fahrzeug. */
	lastOwnOdometerKm: number | null;
	/** Uhrzeit jetzt („HH:mm:ss“). */
	now: string;
}

const vehicleText = (v: { name: string; identifier: string | null }) => v.identifier ? `${v.name} (${v.identifier})` : v.name;

/** Belege entscheiden (mehrere); beim Ablehnen wird nach dem Grund gefragt. Liefert die geänderten Belege oder null. */
export async function decideFuel(receipts: FuelReceiptResponse[], action: FuelDecision): Promise<FuelReceiptResponse[] | null> {
	let reason: string | null = null;
	if (action === "reject") {
		reason = await askReason(receipts.length);
		if (reason === null) return null;
	}
	try {
		const changed = await post<FuelReceiptResponse[]>("fuel-receipts/decisions", { ids: receipts.map((r) => r.id), action, reason });
		const texts: Record<FuelDecision, string> = {
			check: "freigegeben", reject: "abgelehnt", settle: settleText(receipts) === "Als erstattet markieren" ? "als erstattet markiert" : "als erstattet bzw. gebucht markiert",
			reopen: "wieder geöffnet",
		};
		showToast(`${changed.length === 1 ? `Beleg ${changed[0].number}` : `${changed.length} Belege`} ${texts[action]}`);
		return changed;
	} catch (error) {
		MessageBox.error(problemMessage(error), { title: "Tankbeleg" });
		return null;
	}
}

function askReason(count: number): Promise<string | null> {
	return new Promise((resolve) => {
		const area = new TextArea({ width: "100%", rows: 3, maxLength: 500, placeholder: "z. B. Betrag nicht lesbar, Fahrzeug falsch, Beleg doppelt" });
		let result: string | null = null;
		const dialog = new Dialog({
			title: count === 1 ? "Beleg ablehnen" : `${count} Belege ablehnen`, contentWidth: "28rem", type: "Message",
			content: [new Label({ text: "Grund (sieht der Erfasser in der App)", labelFor: area, required: true }), area],
			beginButton: new Button({ text: "Ablehnen", type: "Emphasized", press: () => {
				const text = area.getValue().trim();
				if (!text) { area.setValueState("Error"); area.setValueStateText("Bitte kurz begründen."); return; }
				result = text;
				dialog.close();
			} }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => { dialog.destroy(); resolve(result); },
		});
		dialog.open();
	});
}

/** Beleg ansehen: Foto groß, Angaben, Hinweise und die passenden Entscheidungen. `changed` meldet Änderungen. */
export function openFuelReceipt(receipt: FuelReceiptResponse, manage: boolean, changed: () => void): void {
	const status = fuelStatus(receipt.status, receipt.paymentMethod);
	const image: Control = receipt.imageFileId
		? new Image({ src: fileUrl(receipt.imageFileId, "display"), alt: `Belegfoto ${receipt.number}`, width: "100%", densityAware: false,
			press: () => window.open(fileUrl(receipt.imageFileId!), "_blank", "noopener") }).addStyleClass("eoFuelImage")
		: new MessageStrip({ text: "Kein Belegfoto vorhanden.", type: "Warning", showIcon: true });
	const notStored = receipt.imageFileId && !receipt.imageStored
		? [new MessageStrip({ text: "Das Belegfoto wird noch vom Gerät übertragen.", type: "Information", showIcon: true })] : [];
	const form = new SimpleForm({
		editable: false, layout: "ColumnLayout", columnsM: 1, columnsL: 1, columnsXL: 1, labelSpanM: 4,
		content: [
			new CoreTitle({ text: "Beleg" }),
			...pair("Datum", receipt.time ? `${date(receipt.date)}, ${timeText(receipt.time)} Uhr` : date(receipt.date)),
			...pair("Fahrzeug", vehicleText({ name: receipt.vehicleName, identifier: receipt.vehicleIdentifier })),
			...pair("Getankt von", receipt.userName),
			...receipt.items.flatMap((i) => pair(receipt.items.length > 1 ? `Position ${i.position}` : "Getankt", positionText(i))),
			...pair("Summe brutto", money(receipt.amountGross)),
			...pair("Zahlart", paymentMethods[receipt.paymentMethod]),
			...pair("Kilometerstand", km(receipt.odometerKm)),
			...(receipt.distanceKm ? pair("Seit letztem Tanken", `${km(receipt.distanceKm)}, ${consumption(receipt.consumptionPer100Km)}`) : []),
			...(receipt.station ? pair("Tankstelle", receipt.station) : []),
			...(receipt.notes ? pair("Notiz", receipt.notes) : []),
			new CoreTitle({ text: "Bearbeitung" }),
			new Label({ text: "Status" }), new ObjectStatus({ text: status.text, state: status.tone }),
			...(receipt.rejectionReason ? pair("Grund", receipt.rejectionReason) : []),
			...(receipt.checkedByName ? pair(receipt.status === "rejected" ? "Abgelehnt von" : "Geprüft von", `${receipt.checkedByName}, ${dateTime(receipt.checkedAt)}`) : []),
			...(receipt.settledByName ? pair(receipt.paymentMethod === "private" ? "Erstattet von" : "Gebucht von", `${receipt.settledByName}, ${dateTime(receipt.settledAt)}`) : []),
			...pair("Erfasst", `${dateTime(receipt.createdAt)}, ${sourceText(receipt.source)}`),
		],
	});
	const warnings = receipt.warnings.filter((w) => w.code !== "missing_image")
		.map((w) => new MessageStrip({ text: w.text, type: w.code === "duplicate" || w.code === "odometer_backwards" ? "Error" : "Warning", showIcon: true })
			.addStyleClass("sapUiTinyMarginBottom"));
	const layout = new FlexBox({ wrap: "Wrap", alignItems: "Start", items: [
		new VBox({ width: "22rem", items: [image, ...notStored] }).addStyleClass("sapUiSmallMarginEnd sapUiSmallMarginBottom"),
		new VBox({ width: "24rem", items: [...warnings, form] }),
	] });

	const dialog = new Dialog({
		title: `Tankbeleg ${receipt.number}`, contentWidth: "50rem", resizable: true, draggable: true,
		content: [layout], afterClose: () => dialog.destroy(),
		buttons: [
			...(manage ? allowedDecisions([receipt]).map((action) => new Button({
				text: action === "settle" ? settleText([receipt]).replace("Als ", "").replace(" markieren", "") : decisionTexts[action],
				type: action === "check" ? "Emphasized" : "Default",
				press: async () => { if (await decideFuel([receipt], action)) { dialog.close(); changed(); } },
			})) : []),
			...(receipt.canEdit ? [new Button({ text: "Bearbeiten", press: async () => {
				dialog.close();
				if (await editFuelReceipt(receipt, manage)) changed();
			} })] : []),
			...(receipt.canEdit ? [new Button({ text: "Löschen", type: "Reject", press: async () => {
				try {
					await del(`fuel-receipts/${receipt.id}`);
					showToast(`Beleg ${receipt.number} gelöscht`);
					dialog.close();
					changed();
				} catch (error) {
					MessageBox.error(problemMessage(error), { title: "Tankbeleg" });
				}
			} })] : []),
			new Button({ text: "Schließen", press: () => dialog.close() }),
		],
	});
	dialog.addStyleClass("sapUiContentPadding");
	dialog.open();
}

function pair(label: string, value: string): Control[] {
	return [new Label({ text: label }), new Text({ text: value })];
}

const sourceText = (source: string) =>
	source === "ios" ? "iPhone/iPad" : source === "android" ? "Android" : source === "import" ? "Übernahme aus der Excel-Tankliste" : "Web";

/** „40 l Diesel (Fahrzeug), 81,20 €, 2,030 €/l“. */
function positionText(i: FuelReceiptResponse["items"][number]): string {
	if (i.kind === "carWash") return `Wäsche, ${money(i.amount)}`;
	const amount = i.liters !== null ? `${liters(i.liters)} ` : "";
	const price = i.pricePerLiter !== null ? `, ${pricePerLiter(i.pricePerLiter)}` : "";
	const stated = i.statedPricePerLiter !== null && i.pricePerLiter !== null && Math.abs(i.statedPricePerLiter - i.pricePerLiter) > 0.02
		? ` (laut Beleg ${pricePerLiter(i.statedPricePerLiter)})` : "";
	return `${amount}${itemKinds[i.kind]} (${itemUses[i.use]}), ${money(i.amount)}${price}${stated}`;
}

const decimalText = (value: number | null | undefined, digits = 2) =>
	value === null || value === undefined ? "" : value.toLocaleString("de-DE", { minimumFractionDigits: digits, maximumFractionDigits: 3, useGrouping: false });

interface ItemRow extends FuelItemDraft {
	priceText: string;
	hint: string;
	state: "None" | "Warning" | "Error";
}

/**
 * Erfassen bzw. korrigieren (Büro auch für andere): Datum und Uhrzeit, Fahrzeug (falls gepflegt), Kilometerstand mit Vergleich
 * zum letzten Stand, eine oder mehrere Positionen (Fahrzeug, Kanister bzw. Maschine, AdBlue, Wäsche) mit Literpreisprüfung,
 * Tankstelle mit Vorschlägen aus bisherigen Belegen, Zahlart, Notiz und Belegfoto.
 */
export async function editFuelReceipt(receipt: FuelReceiptResponse | null, manage: boolean, preset?: { vehicleId?: string }): Promise<boolean> {
	const [opts, people] = await Promise.all([
		get<FuelOptions>("fuel-receipts/options"),
		manage ? get<{ id: string; displayName: string; isActive: boolean }[]>("directory/users").catch(() => []) : Promise.resolve([]),
	]);
	const vehicles = [...opts.vehicles];
	if (receipt?.vehicleId && !vehicles.some((v) => v.id === receipt.vehicleId)) {
		vehicles.push({ id: receipt.vehicleId, kind: "vehicle", name: receipt.vehicleName, identifier: receipt.vehicleIdentifier, tankCapacityLiters: null,
			lastOdometerKm: null, lastFuelType: null });
	}
	const initialVehicle = receipt ? receipt.vehicleId ?? "" : preset?.vehicleId ?? opts.suggestedVehicleId ?? (vehicles.length === 1 ? vehicles[0].id : "");
	const lastFuel = vehicles.find((v) => v.id === initialVehicle)?.lastFuelType;
	const draft = (kind: FuelItemDraft["kind"], use: FuelItemDraft["use"] = "vehicle"): ItemRow =>
		({ kind, use, liters: "", amount: "", stated: "", priceText: "", hint: "", state: "None" });
	const rows: ItemRow[] = receipt
		? receipt.items.map((i) => ({ kind: i.kind, use: i.use, liters: decimalText(i.liters), amount: decimalText(i.amount),
			stated: decimalText(i.statedPricePerLiter, 3), priceText: "", hint: "", state: "None" as const }))
		: [draft(lastFuel === "petrol" ? "petrol" : "diesel")];
	const model = new JSONModel({ items: rows, totalText: "", busy: false });

	const labels = ["Art", "Für", "Menge in Litern", "Betrag brutto", "Literpreis laut Beleg"].map((text) => new InvisibleText({ text }).toStatic());
	const number = new Input({ placeholder: receipt ? "" : AUTO_NUMBER, editable: false });
	// Schreibgeschützte Inputs zeigen keinen Platzhalter: „wird automatisch vergeben“ als Anzeigewert.
	number.setValue(receipt?.number ?? AUTO_NUMBER);
	const person = new Select({ width: "100%", visible: manage, items: [
		new Item({ key: "", text: receipt ? receipt.userName : "Ich selbst" }),
		...people.filter((p) => p.isActive && p.id !== receipt?.userId).map((p) => new Item({ key: p.id, text: p.displayName })),
	] });
	const day = new DatePicker({ value: receipt?.date ?? opts.today, valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", width: "100%", required: true });
	const time = new TimePicker({ value: receipt ? receipt.time ?? "" : opts.now, valueFormat: "HH:mm:ss", displayFormat: "HH:mm", width: "100%",
		placeholder: "Uhrzeit laut Beleg" });
	const vehicle = new Select({ width: "100%", selectedKey: initialVehicle, items: [
		new Item({ key: "", text: "Ohne Fahrzeug" }), ...vehicles.map((v) => new Item({ key: v.id, text: vehicleText(v) })),
	] });
	const odometer = new Input({ value: receipt?.odometerKm?.toString() ?? "", width: "100%", description: "km" });
	const station = new Input({ value: receipt?.station ?? "", width: "100%", maxLength: 200, showSuggestion: true, placeholder: "z. B. Tankstelle am Ortsausgang",
		suggestionItems: opts.stations.map((text) => new Item({ text })) });
	const payment = new Select({ width: "100%", selectedKey: receipt?.paymentMethod ?? "fuelCard",
		items: Object.entries(paymentMethods).map(([key, text]) => new Item({ key, text })) });
	const notes = new TextArea({ value: receipt?.notes ?? "", width: "100%", rows: 2, maxLength: 1000 });
	const message = new MessageStrip({ type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");

	const lastKm = () => {
		const key = vehicle.getSelectedKey();
		return key ? vehicles.find((v) => v.id === key)?.lastOdometerKm ?? null : opts.lastOwnOdometerKm;
	};
	const checkOdometer = () => {
		const last = lastKm();
		odometer.setPlaceholder(last ? `zuletzt ${km(last)}` : "Kilometerstand");
		const value = parseNumber(odometer.getValue().replace(/\./g, ""));
		if (odometer.getValue().trim() && (value === null || value < 0 || value > 5_000_000 || !Number.isInteger(value))) {
			odometer.setValueState("Error").setValueStateText("Bitte einen Kilometerstand in ganzen Kilometern angeben.");
		} else if (value !== null && last && !receipt && value < last) {
			odometer.setValueState("Warning").setValueStateText(`Kleiner als der letzte bekannte Stand (${km(last)}). Bitte prüfen.`);
		} else if (value !== null && last && value - last > 2500) {
			odometer.setValueState("Warning").setValueStateText(`Mehr als 2.500 km seit dem letzten bekannten Stand (${km(last)}). Bitte prüfen.`);
		} else {
			odometer.setValueState("None");
		}
	};
	odometer.attachLiveChange(checkOdometer);
	vehicle.attachChange(checkOdometer);
	checkOdometer();

	const refresh = () => {
		const items = model.getProperty("/items") as ItemRow[];
		items.forEach((row) => {
			const price = itemPrice(row);
			const check = row.amount || row.liters ? checkItem(row) : { error: null, hint: null };
			row.priceText = price !== null ? pricePerLiter(price) : "";
			row.hint = check.error ?? check.hint ?? "";
			row.state = check.error ? "Error" : check.hint ? "Warning" : "None";
		});
		model.setProperty("/items", items);
		model.setProperty("/totalText", money(itemsTotal(items)));
	};

	const kindSelect = new Select({ width: "100%", selectedKey: "{f>kind}", change: refresh, ariaLabelledBy: [labels[0]],
		items: Object.entries(itemKinds).map(([key, text]) => new Item({ key, text })) });
	const useSelect = new Select({ width: "100%", selectedKey: "{f>use}", enabled: "{= ${f>kind} !== 'carWash' }", ariaLabelledBy: [labels[1]],
		items: Object.entries(itemUses).map(([key, text]) => new Item({ key, text })) });
	const numberInput = (path: string, label: InvisibleText, unit: string, enabled?: `{${string}}`) => new Input({
		// Feste Feldbreite: die Einheiten (l, €, €/l) stehen in allen Zeilen bündig rechts neben dem Feld.
		value: `{f>${path}}`, width: "100%", fieldWidth: "74%", textAlign: "End", description: unit, liveChange: refresh, valueLiveUpdate: true, ariaLabelledBy: [label],
		...(enabled ? { enabled } : {}),
	});
	const table = new Table({
		items: { path: "f>/items", template: new ColumnListItem({ highlight: "{f>state}", cells: [
			kindSelect, useSelect,
			numberInput("liters", labels[2], "l", "{= ${f>kind} !== 'carWash' }"),
			numberInput("amount", labels[3], "€"),
			numberInput("stated", labels[4], "€/l", "{= ${f>kind} !== 'carWash' }"),
			new VBox({ items: [new Text({ text: "{f>priceText}" }).addStyleClass("eoTabular"),
				new ObjectStatus({ text: "{f>hint}", state: "{f>state}", visible: "{= !!${f>hint} }" })] }),
			new Button({ icon: "sap-icon://decline", type: "Transparent", tooltip: "Position entfernen", enabled: "{= ${f>/items}.length > 1 }",
				press: (e) => {
					const path = (e.getSource() as Control).getBindingContext("f")?.getPath() ?? "";
					const items = model.getProperty("/items") as ItemRow[];
					items.splice(Number(path.split("/").pop()), 1);
					model.setProperty("/items", items);
					refresh();
				} }),
		] }) },
		columns: [
			// Kurze, einzeilige Spaltenköpfe; die vollständige Bezeichnung steht im Tooltip und als Feldbeschriftung für Screenreader.
			new Column({ width: "8rem", header: new Text({ text: "Art", wrapping: false }) }),
			new Column({ width: "12.5rem", header: new Text({ text: "Für", wrapping: false }), minScreenWidth: "40rem", demandPopin: true }),
			new Column({ width: "8rem", header: new Text({ text: "Menge", wrapping: false, tooltip: "Menge in Litern" }), hAlign: "End" }),
			new Column({ width: "8.5rem", header: new Text({ text: "Brutto", wrapping: false, tooltip: "Betrag brutto laut Beleg" }), hAlign: "End" }),
			new Column({ width: "8.5rem", header: new Text({ text: "Preis/l Beleg", wrapping: false, tooltip: "Literpreis laut Beleg" }), hAlign: "End",
				minScreenWidth: "48rem", demandPopin: true }),
			new Column({ header: new Text({ text: "Preis/l", wrapping: false, tooltip: "Literpreis aus Menge und Betrag" }), minScreenWidth: "48rem", demandPopin: true }),
			new Column({ width: "3rem" }),
		],
		headerToolbar: new Toolbar({ content: [
			new Title({ text: "Positionen", level: "H3" }), new ToolbarSpacer(),
			new Button({ text: "Position hinzufügen", icon: "sap-icon://add", press: () => {
				const items = model.getProperty("/items") as ItemRow[];
				if (items.length >= 10) return;
				items.push(draft(items[0]?.kind === "petrol" ? "petrol" : "diesel", "canister"));
				model.setProperty("/items", items);
				refresh();
			} }),
		] }),
		contextualWidth: "Auto", popinLayout: "GridSmall",
	});
	refresh();

	let image: File | null = null;
	const imageButton = new Button({ text: receipt?.imageFileId ? "Belegfoto ersetzen" : "Belegfoto hinzufügen", icon: "sap-icon://add-photo", press: () => {
		const input = document.createElement("input");
		input.type = "file";
		input.accept = "image/*";
		input.addEventListener("change", () => {
			image = input.files?.[0] ?? null;
			if (image) imageButton.setText(`Belegfoto: ${image.name}`);
		});
		input.click();
	} });

	const label = (text: string, control: Control, required = false) => new Label({ text, labelFor: control, required });
	const form = new SimpleForm({
		editable: true, layout: "ColumnLayout", columnsM: 2, columnsL: 2, columnsXL: 2, labelSpanM: 12, labelSpanL: 12, labelSpanXL: 12,
		content: [
			new CoreTitle({ text: "Beleg" }),
			label("Belegnummer", number), number,
			...(manage ? [label("Getankt von", person), person] : []),
			label("Datum", day, true), day,
			label("Uhrzeit", time), time,
			new CoreTitle({ text: "Fahrzeug und Ort" }),
			...(vehicles.length ? [label("Fahrzeug", vehicle), vehicle] : []),
			label("Kilometerstand", odometer), odometer,
			label("Tankstelle", station), station,
			label("Bezahlt mit", payment), payment,
		],
	});
	const total = new HBox({ justifyContent: "End", alignItems: "Center", items: [
		new Label({ text: "Summe brutto" }).addStyleClass("sapUiSmallMarginEnd"), new ObjectNumber({ number: "{f>/totalText}", emphasized: true }),
	] }).addStyleClass("sapUiSmallMarginTop sapUiSmallMarginEnd");
	const bottom = new SimpleForm({ editable: true, layout: "ColumnLayout", columnsM: 1, columnsL: 1, labelSpanM: 12, labelSpanL: 12, content: [
		label("Notiz", notes), notes,
	] });

	return new Promise((resolve) => {
		let saved = false;
		const dialog = new Dialog({
			title: receipt ? `Tankbeleg ${receipt.number} bearbeiten` : "Tankbeleg erfassen", contentWidth: "62rem", resizable: true, draggable: true,
			content: [message, form, table, total, bottom, new HBox({ items: [imageButton] }).addStyleClass("sapUiSmallMargin"), ...labels],
			beginButton: new Button({ text: "Speichern", type: "Emphasized", press: async () => {
				refresh();
				const items = model.getProperty("/items") as ItemRow[];
				const firstError = items.findIndex((i) => i.state === "Error");
				const problem = !day.getValue() ? "Bitte das Datum angeben."
					: odometer.getValueState() === "Error" ? odometer.getValueStateText()
					: firstError >= 0 ? `Position ${firstError + 1}: ${items[firstError].hint}` : null;
				if (problem) {
					message.setText(problem).setVisible(true);
					return;
				}
				message.setVisible(false);
				dialog.setBusy(true);
				try {
					const imageFileId = image ? await uploadLoose(image) : receipt?.imageFileId ?? null;
					const result = await put<FuelReceiptResponse>(`fuel-receipts/${receipt?.id ?? uuidv7()}`, {
						number: receipt?.number ?? null, version: receipt?.version ?? null, vehicleId: vehicle.getSelectedKey() || null, date: day.getValue(),
						time: time.getValue() || null, odometerKm: parseNumber(odometer.getValue().replace(/\./g, "")),
						items: items.map((i) => ({ kind: i.kind, use: i.kind === "carWash" ? "vehicle" : i.use, liters: i.kind === "carWash" ? null : parseNumber(i.liters),
							amount: parseNumber(i.amount), statedPricePerLiter: i.kind === "carWash" ? null : parseNumber(i.stated) })),
						paymentMethod: payment.getSelectedKey(), station: station.getValue().trim() || null, notes: notes.getValue().trim() || null, imageFileId,
						userId: person.getSelectedKey() || null,
					});
					showToast(receipt ? `Beleg ${result.number} gespeichert` : `Beleg ${result.number} erfasst`);
					saved = true;
					dialog.close();
				} catch (error) {
					message.setText(problemMessage(error)).setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			} }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => { dialog.destroy(); resolve(saved); },
		});
		dialog.setModel(model, "f");
		dialog.addStyleClass("sapUiContentPadding");
		dialog.open();
	});
}

/** Geräte & Fahrzeuge › Tankbelege: Verbrauch je Monat und die letzten Belege des Fahrzeugs. */
export async function openVehicleFuel(vehicle: { id: string; name: string; identifier: string | null }, today: string): Promise<void> {
	const from = `${Number(today.slice(0, 4)) - 1}${today.slice(4, 8)}01`;
	const [stats, receipts] = await Promise.all([
		get<FuelVehicleStatistics[]>("fuel-receipts/statistics", { vehicleId: vehicle.id, from, to: today }).catch(() => []),
		get<FuelReceiptResponse[]>("fuel-receipts", { vehicleId: vehicle.id, limit: 10 }).catch(() => []),
	]);
	const s = stats[0];
	const figures = new SimpleForm({ editable: false, layout: "ColumnLayout", columnsM: 2, columnsL: 2, labelSpanM: 6, labelSpanL: 6, content: [
		...pair("Ø Verbrauch (12 Monate)", consumption(s?.averageConsumption)), ...pair("Kraftstoff", liters(s?.liters ?? 0)),
		...pair("Kosten brutto", money(s?.cost ?? 0)), ...pair("Letzter Kilometerstand", km(s?.lastOdometerKm)),
	] });
	const months = new List({ headerText: "Je Monat", noDataText: "Noch keine Tankbelege.", items: [...(s?.months ?? [])].reverse().slice(0, 6).map((m) => new StandardListItem({
		title: monthText(m.month), description: `${liters(m.liters)}, ${money(m.cost)}`, info: consumption(m.averageConsumption),
	})) });
	const list = new List({ headerText: "Letzte Belege", noDataText: "Noch keine Tankbelege.", items: receipts.map((r) => {
		const status = fuelStatus(r.status, r.paymentMethod);
		return new StandardListItem({
			title: `${date(r.date)}: ${r.items.map(positionText).join("; ")}`,
			description: [r.number, r.userName, r.odometerKm ? km(r.odometerKm) : null, r.consumptionPer100Km ? consumption(r.consumptionPer100Km) : null].filter(Boolean).join(", "),
			info: status.text, infoState: status.tone, icon: r.imageFileId ? fileUrl(r.imageFileId, "thumb") : "sap-icon://receipt",
			highlight: r.warnings.some((w) => w.code !== "missing_image") ? "Warning" : "None",
		});
	}) });
	const dialog = new Dialog({
		title: `Tankbelege: ${vehicleText(vehicle)}`, contentWidth: "40rem",
		content: [figures, months, list, new Link({ text: "Alle Tankbelege dieses Fahrzeugs", press: () => { dialog.close(); navTo(`/tankbelege?fahrzeug=${vehicle.id}`); } })
			.addStyleClass("sapUiSmallMargin")],
		buttons: [new Button({ text: "Schließen", press: () => dialog.close() })],
		afterClose: () => dialog.destroy(),
	});
	dialog.open();
}

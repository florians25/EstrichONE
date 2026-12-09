/**
 * Dialog „Lexware Office“ an einem Material: Abgleichstand, Abweichungen je Feld entscheiden, mit einer Ware verknüpfen,
 * Verknüpfung lösen oder das Material in Lexware Office anlegen. Gelöscht wird nie etwas.
 */
import Dialog from "sap/m/Dialog";
import MessageBox from "sap/m/MessageBox";
import Button from "sap/m/Button";
import Text from "sap/m/Text";
import Link from "sap/m/Link";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import ObjectStatus from "sap/m/ObjectStatus";
import Select from "sap/m/Select";
import Label from "sap/m/Label";
import Item from "sap/ui/core/Item";
import JSONModel from "sap/ui/model/json/JSONModel";
import { ApiError, del, get, post, problemMessage } from "./api";
import { showToast } from "./toast";
import { materialDeviationValue, materialStateText, type LexwareMaterialPreview, type LexwareMaterialState } from "./lexware";

const TITLE = "Lexware Office";

/** Öffnet den Dialog für ein Material. Liefert true, wenn sich am Material etwas geändert hat. */
export function openLexwareMaterialDialog(material: { id: string; name: string }, canEdit: boolean): Promise<boolean> {
	return new Promise((resolve) => {
		let changed = false;
		const model = new JSONModel({ state: null as LexwareMaterialState | null, stand: { text: "", state: "None" }, candidates: [] as { key: string; text: string }[],
			candidate: "", canEdit });
		const apply = (state: LexwareMaterialState): void => {
			model.setProperty("/state", state);
			model.setProperty("/stand", materialStateText(state));
		};
		const act = async (work: () => Promise<LexwareMaterialState | null>, done: string): Promise<void> => {
			dialog.setBusy(true);
			try {
				const state = await work();
				if (state) apply(state);
				else apply(await get<LexwareMaterialState>(`lexware/materials/${material.id}`));
				changed = true;
				showToast(done);
				if (model.getProperty("/state/state") === "none") void loadCandidates();
			} catch (error) {
				MessageBox.error(problemMessage(error), { title: TITLE });
			} finally {
				dialog.setBusy(false);
			}
		};
		const loadCandidates = async (): Promise<void> => {
			if (!canEdit) return;
			try {
				const preview = await get<LexwareMaterialPreview>("lexware/materials/import/preview");
				const items = preview.items.filter((i) => i.state !== "linked")
					.sort((a, b) => Number(b.match?.materialId === material.id) - Number(a.match?.materialId === material.id));
				model.setProperty("/candidates", items.map((i) => ({ key: i.article.id,
					text: [i.article.articleNumber, i.article.title].filter(Boolean).join(" ") + (i.match?.materialId === material.id ? " (Treffer)" : "") })));
				model.setProperty("/candidate", items[0]?.article.id ?? "");
			} catch {
				model.setProperty("/candidates", []);
			}
		};
		const create = async (): Promise<void> => {
			dialog.setBusy(true);
			let state: LexwareMaterialState | null = null;
			let conflict = "";
			try {
				state = await post<LexwareMaterialState>(`lexware/materials/${material.id}/create`, {});
			} catch (error) {
				if (error instanceof ApiError && error.status === 409) conflict = problemMessage(error);
				else MessageBox.error(problemMessage(error), { title: TITLE });
			} finally {
				dialog.setBusy(false);
			}
			if (state) {
				await act(() => Promise.resolve(state), "In Lexware Office angelegt");
				return;
			}
			if (conflict && await new Promise<boolean>((ok) => MessageBox.confirm(conflict, {
				title: TITLE, actions: ["Trotzdem anlegen", MessageBox.Action.CANCEL], emphasizedAction: "Trotzdem anlegen",
				onClose: (a: unknown) => ok(a === "Trotzdem anlegen") }))) {
				await act(() => post<LexwareMaterialState>(`lexware/materials/${material.id}/create`, { createAnyway: true }), "In Lexware Office angelegt");
			}
		};

		const deviations = new Table({
			visible: "{= ${/state/deviations}.length > 0 }", headerText: "Abweichungen", noDataText: " ",
			columns: [
				new Column({ header: new Text({ text: "Feld" }), width: "9rem" }),
				new Column({ header: new Text({ text: "EstrichONE" }) }),
				new Column({ header: new Text({ text: "Lexware Office" }) }),
				new Column({ header: new Text({ text: "" }), width: "15rem", hAlign: "End", visible: canEdit }),
			],
			items: { path: "/state/deviations", template: new ColumnListItem({ cells: [
				new Text({ text: "{label}" }),
				new Text({ text: { parts: ["field", "estrichOne"], formatter: materialDeviationValue } }),
				new Text({ text: { parts: ["field", "lexware"], formatter: materialDeviationValue } }),
				new HBox({ justifyContent: "End", renderType: "Bare", items: [
					new Button({ text: "EstrichONE", type: "Transparent", tooltip: "Wert aus EstrichONE nach Lexware Office übernehmen",
						press: (e) => void resolveField((e.getSource() as Button).getBindingContext()?.getProperty("field") as string, "estrichOne") }),
					new Button({ text: "Lexware", type: "Transparent", tooltip: "Wert aus Lexware Office übernehmen",
						press: (e) => void resolveField((e.getSource() as Button).getBindingContext()?.getProperty("field") as string, "lexware") }),
				] }),
			] }) },
		});
		const resolveField = (field: string, source: string): Promise<void> =>
			act(() => post<LexwareMaterialState>(`lexware/materials/${material.id}/resolve`, { fields: { [field]: source } }), "Abweichung entschieden");

		const dialog = new Dialog({
			title: `${TITLE}: ${material.name}`, contentWidth: "40rem", resizable: true, draggable: true, stretch: window.innerWidth < 600,
			content: [new VBox({ items: [
				new ObjectStatus({ text: "{/stand/text}", state: "{/stand/state}", inverted: false }).addStyleClass("sapUiTinyMarginBottom"),
				new Link({ text: "In Lexware Office öffnen", href: "{/state/url}", target: "_blank", visible: "{= !!${/state/url} }" }),
				deviations,
				new VBox({ visible: "{= ${/canEdit} && ${/state/state} === 'none' }", items: [
					new Label({ text: "Mit vorhandener Ware verknüpfen", labelFor: "lxMatCandidate" }).addStyleClass("sapUiSmallMarginTop"),
					new HBox({ alignItems: "Center", renderType: "Bare", items: [
						new Select("lxMatCandidate", { selectedKey: "{/candidate}", width: "24rem", forceSelection: false,
							items: { path: "/candidates", template: new Item({ key: "{key}", text: "{text}" }) } }),
						new Button({ text: "Verknüpfen", enabled: "{= !!${/candidate} }", press: () => void act(
							() => post<LexwareMaterialState>(`lexware/materials/${material.id}/link`, { lexwareArticleId: model.getProperty("/candidate") as string }),
							"Mit Lexware Office verknüpft") }).addStyleClass("sapUiTinyMarginBegin"),
					] }),
					new Text({ text: "Unterschiedliche Werte überschreibt EstrichONE beim Verknüpfen nicht; sie stehen danach als Abweichung zur Entscheidung. Leere Felder werden gefüllt." })
						.addStyleClass("eoMuted sapUiTinyMarginTop"),
				] }),
			] }).addStyleClass("sapUiSmallMargin")],
			buttons: [
				new Button({ text: "Alle aus EstrichONE", visible: "{= ${/canEdit} && ${/state/deviations}.length > 1 }",
					press: () => void act(() => post<LexwareMaterialState>(`lexware/materials/${material.id}/resolve`, { source: "estrichOne" }), "Abweichungen entschieden") }),
				new Button({ text: "Alle aus Lexware", visible: "{= ${/canEdit} && ${/state/deviations}.length > 1 }",
					press: () => void act(() => post<LexwareMaterialState>(`lexware/materials/${material.id}/resolve`, { source: "lexware" }), "Abweichungen entschieden") }),
				new Button({ text: "In Lexware Office anlegen", type: "Emphasized", visible: "{= ${/canEdit} && ${/state/state} === 'none' }", press: () => void create() }),
				new Button({ text: "Verknüpfung lösen", visible: "{= ${/canEdit} && !!${/state/lexwareArticleId} }",
					press: () => void act(async () => { await del(`lexware/materials/${material.id}/link`); return null; }, "Verknüpfung gelöst") }),
				new Button({ text: "Schließen", press: () => dialog.close() }),
			],
			afterClose: () => {
				dialog.destroy();
				model.destroy();
				resolve(changed);
			},
		});
		dialog.setModel(model);
		dialog.addStyleClass("eoLexwareMaterial sapUiSizeCompact");
		dialog.setBusyIndicatorDelay(0);
		dialog.open();
		dialog.setBusy(true);
		void get<LexwareMaterialState>(`lexware/materials/${material.id}`).then((state) => {
			apply(state);
			if (state.state === "none") void loadCandidates();
		}).catch((error: unknown) => MessageBox.error(problemMessage(error), { title: TITLE })).finally(() => dialog.setBusy(false));
	});
}

import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { del, get, put } from "../../util/api";
import { openForm } from "../../util/forms";
import { uuidv7 } from "../../util/ids";
import { materialCategories, options, units } from "../../util/labels";
import type { MaterialResponse, SupplierResponse } from "../../util/models";
import { numberField } from "../../util/numberField";
import { session } from "../../util/session";
import { materialStateText, type LexwareMaterialState } from "../../util/lexware";
import { openLexwareMaterialImportDialog } from "../../util/lexwareMaterialImportDialog";
import { openLexwareMaterialDialog } from "../../util/lexwareMaterialDialog";

/** Steuersätze für den Verkauf. */
const taxRates = [{ key: "19", text: "19 %" }, { key: "7", text: "7 %" }, { key: "0", text: "0 %" }];

/** Materialstamm. @namespace estrichone.controller.materials */
export default class Materials extends BaseController {
	private all: MaterialResponse[] = [];
	private suppliers: SupplierResponse[] = [];

	onInit(): void {
		this.local({ shown: [], search: "", category: "", inactive: false, busy: false, lexware: false, canLexware: false,
			categories: [{ key: "", text: "Alle Kategorien" }, ...options(materialCategories)] });
	}

	onRouteMatched(): void { void this.load(); }
	onInactive(): void { void this.load(); }

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			const lexware = session.moduleOn("lexware");
			m.setProperty("/lexware", lexware);
			m.setProperty("/canLexware", lexware && session.has("lexware.articles") && session.has("materials.manage"));
			let states: LexwareMaterialState[] = [];
			[this.all, this.suppliers, states] = await Promise.all([get<MaterialResponse[]>("materials", { includeInactive: m.getProperty("/inactive") || undefined }),
				get<SupplierResponse[]>("suppliers"), lexware ? get<LexwareMaterialState[]>("lexware/materials/states").catch(() => []) : Promise.resolve([])]);
			const byId = new Map(states.map((x) => [x.materialId, x]));
			this.all = this.all.map((x) => {
				const state = byId.get(x.id) ?? null;
				const shown = materialStateText(state);
				return { ...x, lexwareState: state?.state ?? "none", lexwareText: state ? shown.text : "", lexwareStatus: shown.state };
			});
			this.refresh();
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	refresh(): void {
		const m = this.model();
		const q = String(m.getProperty("/search") ?? "").trim().toLowerCase();
		const c = m.getProperty("/category") as string;
		m.setProperty("/shown", this.all.filter((x) => (!c || x.category === c) && (!q || [x.number, x.name, x.articleNumber, x.supplierName].some((v) => v?.toLowerCase().includes(q)))));
	}

	private async form(item: MaterialResponse | null): Promise<void> {
		// Lieferanten frisch laden (z. B. gerade angelegt, Seite noch beim Laden).
		this.suppliers = (await this.run(() => get<SupplierResponse[]>("suppliers"))) ?? this.suppliers;
		const saved = await openForm({
			title: item ? "Artikel bearbeiten" : "Artikel anlegen", width: "38rem",
			initial: item ? { ...item, taxRate: String(item.taxRate ?? 19) } : { category: "screed", unit: "Sack", isActive: true, taxRate: "19" },
			fields: [
				numberField("number", "Materialnummer", !item),
				{ key: "name", label: "Bezeichnung", required: true, maxLength: 200, placeholder: "z. B. Zementestrich CT-C25-F4, Sackware 40 kg" },
				{ key: "category", label: "Kategorie", type: "select", required: true, options: options(materialCategories) },
				{ key: "articleNumber", label: "Artikelnummer des Lieferanten", maxLength: 50 },
				{ key: "unit", label: "Einheit", type: "combo", required: true, options: units.map((u) => ({ key: u, text: u })) },
				{ key: "price", label: "Einkaufspreis je Einheit (netto)", type: "number", unit: "€", min: 0 },
				{ key: "supplierId", label: "Standardlieferant", type: "select", options: this.suppliers.map((s) => ({ key: s.id, text: s.name })) },
				{ key: "notes", label: "Hinweise", type: "textarea", rows: 2, placeholder: "z. B. Verbrauch ca. 20 kg/m² je cm" },
				{ key: "sSales", label: "Verkauf (abgeglichen mit Lexware Office)", type: "section" },
				{ key: "salesPrice", label: "Verkaufspreis je Einheit (netto)", type: "number", unit: "€", min: 0 },
				{ key: "taxRate", label: "Steuersatz", type: "select", options: taxRates },
				{ key: "description", label: "Beschreibung", type: "textarea", rows: 2, maxLength: 2000 },
				{ key: "isActive", label: "Aktiv (in Bestellungen auswählbar)", type: "switch" },
			],
			submit: async (v) => {
				const id = item?.id ?? uuidv7();
				await put(`materials/${id}`, { id, number: v.number || null, name: v.name, articleNumber: v.articleNumber || null, category: v.category, unit: v.unit,
					supplierId: v.supplierId || null, price: v.price ?? null, notes: v.notes || null, isActive: !!v.isActive,
					sales: { description: v.description || null, salesPrice: v.salesPrice ?? null, taxRate: Number(v.taxRate ?? 19) } });
				return true;
			},
		});
		if (saved) { this.toast("Artikel gespeichert"); void this.load(); }
	}

	/** „Aus Lexware übernehmen“: Waren aus Lexware Office als Material anlegen oder verknüpfen. */
	async onLexwareImport(): Promise<void> {
		if (await openLexwareMaterialImportDialog()) void this.load();
	}

	/** Abgleichstand eines Materials mit Lexware Office: Abweichungen, verknüpfen, anlegen. */
	async onLexware(event: Event): Promise<void> {
		const item = (event.getSource() as Control).getBindingContext("view")?.getObject() as MaterialResponse;
		if (await openLexwareMaterialDialog(item, this.model().getProperty("/canLexware") === true)) void this.load();
	}

	onNew(): void { void this.form(null); }
	onEdit(event: Event): void { void this.form((event.getSource() as Control).getBindingContext("view")?.getObject() as MaterialResponse); }

	async onDelete(event: Event): Promise<void> {
		const item = (event.getSource() as Control).getBindingContext("view")?.getObject() as MaterialResponse;
		if (await this.confirm(`Artikel „${item.name}“ löschen? Bestehende Bestellungen behalten ihre Positionen.`, { action: "Löschen", danger: true })) {
			await this.run(() => del(`materials/${item.id}`));
			void this.load();
		}
	}
}

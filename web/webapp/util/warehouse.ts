/**
 * Lager (Einstellungen › Firma › Lager) als Ausgangspunkt auf den Karten: einmal je Sitzung geladen, nach dem Speichern der Einstellungen neu.
 */
import { get } from "./api";
import type { MapMarker } from "../control/LeafletMap";
import type { WarehouseLocation } from "./systemSettings";

let loaded: Promise<WarehouseLocation | null> | null = null;

export function loadWarehouse(): Promise<WarehouseLocation | null> {
	loaded ??= get<WarehouseLocation>("company/warehouse").catch(() => {
		loaded = null;
		return null;
	});
	return loaded;
}

export function resetWarehouse(): void {
	loaded = null;
}

/** Marker des Lagers (Quadrat) mit Anschrift, Zeiten und Telefon im Popup; ohne Standort keiner. */
export function warehouseMarker(w: WarehouseLocation | null): MapMarker[] {
	if (!w || w.latitude === null || w.longitude === null) return [];
	const address = [w.street, [w.postalCode, w.city].filter(Boolean).join(" ")].filter(Boolean).join(", ");
	return [{
		id: "warehouse", kind: "warehouse", latitude: w.latitude, longitude: w.longitude, label: w.name,
		popup: [{ text: w.name, strong: true }, ...(address ? [{ text: address }] : []), ...(w.hours ? [{ text: w.hours }] : []),
			...(w.phone ? [{ text: `Tel. ${w.phone}` }] : [])],
	}];
}

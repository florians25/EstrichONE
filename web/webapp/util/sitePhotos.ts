/**
 * Fotos zu einem Feld der Basisdaten (z. B. Mischplatz): im Anlage-Assistenten vorgemerkt und nach der Anlage hochgeladen,
 * in den Basisdaten als Vorschaubilder mit Hinzufügen und Entfernen. Die Datei-IDs stehen in project.<feld>PhotoIds.
 */
import Button from "sap/m/Button";
import HBox from "sap/m/HBox";
import Image from "sap/m/Image";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import type Control from "sap/ui/core/Control";

/** Höchstzahl wie auf dem Server (BauakteProject.MaxMixingSitePhotos). */
export const MAX_FIELD_PHOTOS = 20;

/** Dateiauswahl für Fotos (Kamera auf Mobilgeräten); ruft `onFiles` mit den gewählten Bildern auf. */
export function pickImages(onFiles: (files: File[]) => void): void {
	const input = document.createElement("input");
	input.type = "file";
	input.accept = "image/*";
	input.multiple = true;
	input.addEventListener("change", () => {
		const files = [...(input.files ?? [])];
		if (files.length) onFiles(files);
	});
	input.click();
}

/** Vorgemerkte Fotos im Assistenten (noch nicht hochgeladen), mit Vorschau und Entfernen. */
export function pendingPhotos(id: string, onChange: () => void = () => undefined): { control: Control; files: () => File[] } {
	const files: { file: File; url: string }[] = [];
	const strip = new HBox({ renderType: "Bare", wrap: "Wrap" }).addStyleClass("eoFieldPhotos");
	const hint = new Text({ text: "", visible: false }).addStyleClass("eoMuted");
	const add = new Button(`${id}Add`, {
		text: "Fotos hinzufügen …", icon: "sap-icon://add-photo", type: "Transparent",
		press: () => pickImages((picked) => {
			for (const file of picked.slice(0, Math.max(0, MAX_FIELD_PHOTOS - files.length))) files.push({ file, url: URL.createObjectURL(file) });
			render();
		}),
	});
	const render = () => {
		strip.destroyItems();
		files.forEach((f, index) => {
			strip.addItem(new VBox({ renderType: "Bare", items: [
				new Image({ src: f.url, alt: f.file.name, width: "6rem", height: "4.5rem", densityAware: false }).addStyleClass("eoFieldPhoto"),
				new Button({ icon: "sap-icon://decline", type: "Transparent", tooltip: `Foto ${index + 1} entfernen`,
					press: () => { URL.revokeObjectURL(f.url); files.splice(index, 1); render(); } }),
			] }).addStyleClass("eoFieldPhotoItem"));
		});
		hint.setText(files.length === 1 ? "1 Foto wird nach dem Anlegen in der Bauakte gespeichert." : `${files.length} Fotos werden nach dem Anlegen in der Bauakte gespeichert.`);
		hint.setVisible(files.length > 0);
		add.setEnabled(files.length < MAX_FIELD_PHOTOS);
		onChange();
	};
	const control = new VBox(id, { renderType: "Bare", width: "100%", items: [add, strip, hint] });
	return { control, files: () => files.map((f) => f.file) };
}

/** Vorschau gespeicherter Fotos (Basisdaten); `onRemove` und `onAdd` nur mit Bearbeitungsrecht. */
export function storedPhotos(options: {
	id: string; ids: string[]; title: string;
	onOpen?: (fileId: string) => void; onRemove?: (fileId: string) => void; onAdd?: () => void;
}): Control {
	const strip = new HBox({ renderType: "Bare", wrap: "Wrap" }).addStyleClass("eoFieldPhotos");
	options.ids.forEach((fileId, index) => {
		const items: Control[] = [
			new Image({ src: `/api/v1/files/${fileId}/content?variant=thumb`, alt: `${options.title}, Foto ${index + 1}`, width: "6rem", height: "4.5rem",
				densityAware: false, press: options.onOpen ? () => options.onOpen!(fileId) : undefined }).addStyleClass("eoFieldPhoto"),
		];
		if (options.onRemove) {
			items.push(new Button({ icon: "sap-icon://decline", type: "Transparent", tooltip: `Foto ${index + 1} entfernen`, press: () => options.onRemove!(fileId) }));
		}
		strip.addItem(new VBox({ renderType: "Bare", items }).addStyleClass("eoFieldPhotoItem"));
	});
	const items: Control[] = [strip];
	if (!options.ids.length) items.push(new Text({ text: "Noch keine Fotos." }).addStyleClass("eoMuted"));
	if (options.onAdd) {
		items.push(new Button(`${options.id}Add`, { text: "Fotos hinzufügen …", icon: "sap-icon://add-photo", type: "Transparent",
			enabled: options.ids.length < MAX_FIELD_PHOTOS, press: options.onAdd }));
	}
	return new VBox(options.id, { renderType: "Bare", width: "100%", items });
}

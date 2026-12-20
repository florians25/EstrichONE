import Control from "sap/ui/core/Control";
import type RenderManager from "sap/ui/core/RenderManager";
import type { MetadataOptions } from "sap/ui/core/Element";
import type { PhaseStep } from "../util/labels";

/** Symbol für erledigte Schritte. */
const DONE_ICON = "sap-icon://accept";

/** Farbe des Sonderstatus: Pausiert kritisch, Angebot abgelehnt und Storniert negativ. */
const specialTone = (key: string) => (key === "paused" ? "critical" : "negative");

/**
 * Statusfluss der Bauakte als Stepper im Stil von SAP Fiori: Kreise mit Symbol bzw. Häkchen, verbunden durch Linien,
 * Beschriftung unter dem Kreis. Erledigte Schritte in Erfolgsfarbe mit Häkchen, der aktuelle gefüllt und hervorgehoben,
 * künftige gedämpft; ein Sonderstatus (Pausiert, Angebot abgelehnt, Storniert) steht abgesetzt als eigener Schritt am Ende.
 *
 * Farben ausschließlich aus Theme-Parametern (style.css, Klassen eoStepper…), daher in hellen, dunklen und
 * Hochkontrast-Themes lesbar. Bei schmaler Breite (Container-Abfrage) bleiben nur die Kreise mit Tooltip und die Beschriftung
 * des aktuellen Schritts; ganz schmal scrollt die Leiste waagerecht. Für Screenreader eine geordnete Liste mit Zustand je
 * Schritt und <code>aria-current="step"</code>.
 * @namespace estrichone.control
 */
export default class PhaseStepper extends Control {
	static readonly metadata: MetadataOptions = {
		properties: {
			/** Schritte aus <code>phaseSteps()</code>. */
			steps: { type: "object", defaultValue: [] },
			/** Name der Liste für Screenreader. */
			ariaLabel: { type: "string", defaultValue: "Statusverlauf der Bauakte" },
		},
	};

	static renderer = {
		apiVersion: 2,
		render(rm: RenderManager, control: PhaseStepper): void {
			const steps = (control.getProperty("steps") as PhaseStep[] | null) ?? [];
			const current = steps.find((s) => s.state === "current");
			const flow = steps.filter((s) => !s.special);
			const special = steps.find((s) => s.special);

			rm.openStart("div", control);
			rm.class("eoStepper");
			if (special) rm.class("eoStepperInterrupted");
			rm.openEnd();

			rm.openStart("ol");
			rm.class("eoStepperList");
			rm.attr("aria-label", String(control.getProperty("ariaLabel")));
			rm.openEnd();
			flow.forEach((step, index) => renderStep(rm, step, index, flow.length));
			if (special) renderStep(rm, special, flow.length, flow.length);
			rm.close("ol");

			// Kompakte Ansicht: Beschriftung des aktuellen Schritts (nur sichtbar, wenn die Beschriftungen fehlen); in der Bauakte
			// steht sie links in derselben Zeile wie „Nächster Schritt“.
			if (current) {
				rm.openStart("div");
				rm.class("eoStepperCurrent");
				rm.attr("aria-hidden", "true");
				rm.openEnd();
				rm.openStart("span").class("eoStepperCurrentLabel").openEnd();
				rm.text(current.special ? "Sonderstatus" : `Schritt ${flow.indexOf(current) + 1} von ${flow.length}`);
				rm.close("span");
				rm.openStart("span").class("eoStepperCurrentText").openEnd().text(current.text).close("span");
				rm.close("div");
			}
			rm.close("div");
		},
	};
}

function renderStep(rm: RenderManager, step: PhaseStep, index: number, count: number): void {
	rm.openStart("li");
	rm.class("eoStep");
	rm.attr("data-state", step.special ? "special" : step.state);
	if (step.special) rm.attr("data-tone", specialTone(step.key));
	if (index === 0) rm.class("eoStepFirst");
	if (step.state === "current") rm.attr("aria-current", "step");
	// Tooltip: Bezeichnung und Bedeutung (bei schmaler Breite der einzige sichtbare Hinweis außer beim aktuellen Schritt).
	rm.attr("title", `${step.text}: ${step.description}`);
	rm.openEnd();

	rm.openStart("span");
	rm.class("eoStepMarker");
	rm.attr("aria-hidden", "true");
	rm.openEnd();
	rm.icon(step.state === "done" ? DONE_ICON : step.icon, ["eoStepIcon"], { "aria-hidden": "true", title: null });
	rm.close("span");

	// Sichtbare Beschriftung ohne Vorlesen; Screenreader lesen Name und Zustand aus dem unsichtbaren Text (auch in der
	// kompakten Ansicht, in der die sichtbare Beschriftung entfällt).
	rm.openStart("span").class("eoStepLabel").attr("aria-hidden", "true").openEnd();
	rm.text(step.label);
	rm.close("span");
	rm.openStart("span").class("sapUiInvisibleText").openEnd();
	rm.text(step.special ? `${step.text}, ${step.stateText}` : `${step.text}, Schritt ${index + 1} von ${count}, ${step.stateText}`);
	rm.close("span");
	rm.close("li");
}

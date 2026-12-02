import BaseController from "../BaseController";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Input from "sap/m/Input";
import Label from "sap/m/Label";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import { ApiError, post, problemMessage } from "../../util/api";
import type { RouteMatch } from "../../util/router";
import { session } from "../../util/session";
import { writeRemember } from "../../util/relogin";
import { loginMessage } from "../../util/portal";

/**
 * Anmeldeseite des Subunternehmerportals (/portal/anmelden): Firmenlogo und Name des Betriebs, verständliche Fehlermeldungen,
 * „Passwort vergessen“ (Link per E-Mail) und neues Passwort über den Link (?reset=…).
 * @namespace estrichone.controller.portal
 */
export default class Login extends BaseController {
	private target = "/portal";
	private token = "";

	onInit(): void {
		this.local({ mode: "login", login: "", password: "", code: "", needCode: false, remember: false, showPassword: false, newPassword: "", repeat: "",
			error: "", info: "", busy: false, hasLogo: true });
	}

	onRouteMatched(match: RouteMatch): void {
		const ziel = match.query.get("ziel");
		this.target = ziel && ziel.startsWith("/portal") ? ziel : "/portal";
		this.token = match.query.get("reset") ?? "";
		const m = this.model();
		m.setData({ ...m.getData(), mode: this.token ? "reset" : "login", password: "", code: "", needCode: false, newPassword: "", repeat: "",
			error: "", info: match.query.get("grund") === "abgelaufen" ? "Ihre Sitzung ist abgelaufen. Bitte melden Sie sich erneut an." : "", busy: false });
		void session.loadServer();
		setTimeout(() => this.v().byId(this.token ? "portalResetNew" : "portalLoginUser")?.focus(), 200);
	}

	onCompanyLogoError(): void {
		this.model().setProperty("/hasLogo", false);
	}

	onTogglePassword(): void {
		this.model().setProperty("/showPassword", this.model().getProperty("/showPassword") !== true);
	}

	onBackToLogin(): void {
		this.token = "";
		this.setQuery({ reset: null });
		this.model().setData({ ...this.model().getData(), mode: "login", needCode: false, code: "", error: "" });
	}

	onPrimary(): void {
		void (this.model().getProperty("/mode") === "reset" ? this.onReset() : this.onSubmit());
	}

	async onSubmit(): Promise<void> {
		const m = this.model();
		const login = String(m.getProperty("/login") ?? "").trim();
		const password = String(m.getProperty("/password") ?? "");
		const needCode = m.getProperty("/needCode") === true;
		const code = String(m.getProperty("/code") ?? "").trim();
		if (!login || !password) {
			m.setProperty("/error", "Bitte E-Mail-Adresse und Passwort eingeben.");
			return;
		}
		m.setProperty("/busy", true);
		m.setProperty("/error", "");
		try {
			writeRemember(m.getProperty("/remember") === true);
			await session.signIn(login, password, m.getProperty("/remember") === true, needCode ? code : undefined);
			m.setProperty("/password", "");
			this.nav(session.isPortalUser ? (session.data.mustChangePassword ? "/portal/passwort" : this.target) : "/start", true);
		} catch (error) {
			if (error instanceof ApiError && error.code === "TWO_FACTOR_REQUIRED") {
				m.setProperty("/needCode", true);
				setTimeout(() => this.v().byId("portalLoginCode")?.focus(), 100);
			} else {
				m.setProperty("/error", loginMessage(error instanceof ApiError ? error.code : undefined, problemMessage(error)));
			}
		} finally {
			m.setProperty("/busy", false);
		}
	}

	async onReset(): Promise<void> {
		const m = this.model();
		const next = String(m.getProperty("/newPassword") ?? "");
		if (next.length < 12) {
			m.setProperty("/error", "Das Passwort muss mindestens 12 Zeichen lang sein.");
			return;
		}
		if (next !== m.getProperty("/repeat")) {
			m.setProperty("/error", "Die beiden Passwörter stimmen nicht überein.");
			return;
		}
		m.setProperty("/busy", true);
		m.setProperty("/error", "");
		try {
			await post("portal/password-reset/confirm", { token: this.token, newPassword: next });
			this.token = "";
			this.setQuery({ reset: null });
			m.setData({ ...m.getData(), mode: "login", newPassword: "", repeat: "", info: "Ihr neues Passwort ist gespeichert. Bitte melden Sie sich jetzt an." });
		} catch (error) {
			m.setProperty("/error", problemMessage(error));
		} finally {
			m.setProperty("/busy", false);
		}
	}

	/** Link zum Zurücksetzen per E-Mail; die Antwort verrät nicht, ob es den Zugang gibt. */
	onForgot(): void {
		const input = new Input({ type: "Email", width: "100%", value: String(this.model().getProperty("/login") ?? "") });
		const dialog = new Dialog({
			title: "Passwort vergessen", contentWidth: "26rem",
			content: [new VBox({ items: [
				new Text({ text: "Geben Sie die E-Mail-Adresse Ihres Zugangs ein. Sie erhalten einen Link, mit dem Sie ein neues Passwort festlegen. Der Link gilt 60 Minuten." }),
				new Label({ text: "E-Mail-Adresse", labelFor: input, required: true }).addStyleClass("sapUiSmallMarginTop"), input,
			] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: "Link senden", type: "Emphasized", press: async () => {
				const login = input.getValue().trim();
				if (!login) return;
				dialog.setBusy(true);
				try {
					await post("portal/password-reset/request", { login });
					dialog.close();
					this.model().setProperty("/info", "Wenn es zu dieser Adresse einen Zugang gibt, ist eine E-Mail mit dem Link unterwegs. Bitte prüfen Sie auch den Spam-Ordner.");
				} catch (error) {
					this.showError(error);
				} finally {
					dialog.setBusy(false);
				}
			} }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}
}

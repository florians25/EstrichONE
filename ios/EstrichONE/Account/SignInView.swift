import EstrichCore
import SwiftUI

/// Schritt 4: Anmeldung mit Anmeldename oder E-Mail und Passwort; bei Zwei-Faktor-Konten zweiter Schritt mit
/// Bestätigungscode (Authenticator-App oder Wiederherstellungscode). Gilt für persönliche Geräte und Poolgeräte.
struct SignInView: View {
    let prefilledUserName: String?

    init(prefilledUserName: String?, showsTwoFactorStep: Bool = false, shownError: APIError? = nil) {
        self.prefilledUserName = prefilledUserName
        // Screenshot-Modus: Anmeldefehler oben zeigen.
        _error = State(initialValue: shownError.map { BannerMessage(Feedback.signIn($0), retry: {}) })
        // Screenshot-Modus: Code-Abfrage direkt zeigen.
        _twoFactor = State(initialValue: showsTwoFactorStep)
        _password = State(initialValue: showsTwoFactorStep ? "demo" : "")
    }

    @Environment(AppModel.self) private var model
    @State private var login = ""
    @State private var password = ""
    /// Fehler der Anmeldung: als Banner oben unter der Navigationsleiste (nie von Tastatur oder Knöpfen verdeckt).
    @State private var error: BannerMessage?
    @State private var isWorking = false
    @State private var showsPasswordHelp = false
    @State private var showsPassword = false
    @State private var confirmsReset = false
    /// Der Server verlangt einen Bestätigungscode (401 TWO_FACTOR_REQUIRED).
    @State private var twoFactor = false
    @State private var code = ""
    @State private var usesRecoveryCode = false
    @State private var reporting = false
    @FocusState private var focus: Field?

    private enum Field {
        case login
        case password
        case code
    }

    // Für echte Benutzer: Passwort-Manager und „Passwort sichern?“. In UI-Tests nicht, weil das Systemblatt
    // zeitversetzt erscheint und Tests zufällig verdeckt.
    private static var isUITest: Bool {
        #if DEBUG
        UITestSupport.isActive
        #else
        false
        #endif
    }

    private static var loginContentType: UITextContentType? { isUITest ? nil : .username }
    private static var passwordContentType: UITextContentType? { isUITest ? nil : .password }
    private static var codeContentType: UITextContentType? { isUITest ? nil : .oneTimeCode }

    /// Was noch fehlt, in einem Satz: Der Knopf ist immer bedienbar und sagt es, statt grau zu bleiben.
    private var missingInput: (text: String, field: Field)? {
        if twoFactor {
            guard !TwoFactorLogin.isComplete(code, recovery: usesRecoveryCode) else { return nil }
            return (usesRecoveryCode ? "Bitte den Wiederherstellungscode vollständig eingeben." : "Bitte den 6-stelligen Code eingeben.", .code)
        }
        if login.trimmingCharacters(in: .whitespaces).isEmpty { return ("Bitte Anmeldename oder E-Mail eingeben.", .login) }
        return password.isEmpty ? ("Bitte das Passwort eingeben.", .password) : nil
    }

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(spacing: Space.l) {
                    header

                    VStack(alignment: .leading, spacing: Space.l) {
                        if model.hasEnrollmentCode, !twoFactor {
                            Label("Einrichtungscode erkannt. Das Gerät wird nach der Anmeldung freigegeben.", systemImage: "qrcode")
                                .font(Typo.callout)
                                .foregroundStyle(Theme.textSecondary)
                        }

                        // Im Code-Schritt ausgeblendet, aber vorhanden: Sonst fragt iOS zu früh nach „Passwort sichern“.
                        credentials
                            .frame(height: twoFactor ? 0 : nil, alignment: .top)
                            .clipped()
                            .opacity(twoFactor ? 0 : 1)
                            .accessibilityHidden(twoFactor)
                            .disabled(twoFactor)
                            .padding(.bottom, twoFactor ? -Space.l : 0)

                        if twoFactor {
                            twoFactorStep
                        }

                        Button {
                            Task { await signIn() }
                        } label: {
                            ActionLabel(isWorking ? (twoFactor ? "Wird geprüft …" : "Anmeldung läuft …") : (twoFactor ? "Bestätigen" : "Anmelden"),
                                        systemImage: twoFactor ? "checkmark.shield" : "arrow.right.circle", isBusy: isWorking)
                        }
                        .primaryActionStyle()
                        .disabled(isWorking)
                        .accessibilityIdentifier("signInButton")

                        if twoFactor {
                            quietButton("Andere Anmeldung") { leaveTwoFactor() }
                                .disabled(isWorking)
                                .accessibilityIdentifier("twoFactorBackButton")
                        } else {
                            quietButton("Passwort vergessen?") { showsPasswordHelp = true }
                        }
                    }
                    .padding(Space.l + 4)
                    .background(Theme.surface, in: RoundedRectangle(cornerRadius: Radius.xl, style: .continuous))

                    if model.isDemo, !twoFactor {
                        Text("Demo: „m.huber“ oder mit Zwei-Faktor-Anmeldung „s.berger“, Passwort „demo“, Code 246810.")
                            .font(Typo.callout)
                            .foregroundStyle(Theme.textSecondary)
                            .multilineTextAlignment(.center)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("demoSignInHint")
                    }

                    helpMenu
                }
                .padding(.horizontal, Space.l)
                .padding(.vertical, Space.l)
                .frame(maxWidth: 480)
                .frame(maxWidth: .infinity)
            }
            .scrollDismissesKeyboard(.interactively)
            .background(Theme.canvas.ignoresSafeArea())
            .messageBanner($error, identifier: "signInError")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                if model.deviceRegistration == nil {
                    ToolbarItem(placement: .cancellationAction) {
                        Button("Anderer Server") { model.resetApp() }
                    }
                } else if !model.deviceState.users.isEmpty {
                    ToolbarItem(placement: .cancellationAction) {
                        Button("Abbrechen") { model.cancelSignIn() }
                    }
                }
            }
            .alert("Passwort vergessen", isPresented: $showsPasswordHelp) {
                Button("OK", role: .cancel) {}
            } message: {
                Text("Ihre Administration kann das Passwort in EstrichONE zurücksetzen. Sie erhalten dann ein Einmalpasswort.")
            }
            .largeSheet(isPresented: $reporting) {
                ReportProblemView(initialCategory: .signIn, withoutSignIn: true) { reporting = false }
            }
            .onAppear {
                if twoFactor {
                    login = prefilledUserName ?? login
                    focus = .code
                } else if let prefilledUserName, login.isEmpty {
                    login = prefilledUserName
                    focus = .password
                } else {
                    focus = .login
                }
            }
        }
    }

    /// Bildmarke, Titel und Betrieb: Man sieht sofort, wo man sich anmeldet.
    private var header: some View {
        VStack(spacing: Space.s) {
            BrandTile(size: 72)
                .padding(.bottom, Space.xs)
                .accessibilityHidden(true)
            Text(twoFactor ? "Code eingeben" : "Anmelden")
                .font(Typo.display)
                .foregroundStyle(Theme.textPrimary)
                .accessibilityAddTraits(.isHeader)
            if let server = model.server {
                Text(server.info.serverName)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.textSecondary)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, Space.s)
    }

    private var credentials: some View {
        VStack(alignment: .leading, spacing: Space.l) {
            field("Anmeldename oder E-Mail", systemImage: "person") {
                TextField("", text: $login)
                    .textContentType(Self.loginContentType)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                    .submitLabel(.next)
                    .focused($focus, equals: .login)
                    .onSubmit { focus = .password }
                    .accessibilityLabel("Anmeldename oder E-Mail")
                    .accessibilityIdentifier("loginField")
            }

            field("Passwort", systemImage: "lock") {
                Group {
                    if showsPassword {
                        TextField("", text: $password)
                            .textInputAutocapitalization(.never)
                            .autocorrectionDisabled()
                    } else {
                        SecureField("", text: $password)
                    }
                }
                .textContentType(Self.passwordContentType)
                .submitLabel(.go)
                .focused($focus, equals: .password)
                .onSubmit { Task { await signIn() } }
                .accessibilityLabel("Passwort")
                .accessibilityIdentifier("passwordField")

                Button {
                    showsPassword.toggle()
                    focus = .password
                } label: {
                    Image(systemName: showsPassword ? "eye.slash" : "eye")
                        .foregroundStyle(Theme.textSecondary)
                        .frame(width: 44, height: 44)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(showsPassword ? "Passwort verbergen" : "Passwort anzeigen")
                .accessibilityIdentifier("showPasswordButton")
                .padding(.trailing, -Space.s)
            }
        }
    }

    /// Selten Gebrauchtes hinter einem Knopf: Problem melden und als Notausgang (falscher Server, kaputte Daten) die
    /// App zurücksetzen. So lenkt auf der Seite nichts von der Anmeldung ab.
    @ViewBuilder
    private var helpMenu: some View {
        if model.canReportWithoutSignIn || model.deviceRegistration != nil {
            Menu {
                if model.canReportWithoutSignIn {
                    Button("Problem melden", systemImage: "exclamationmark.bubble") { reporting = true }
                        .accessibilityIdentifier("reportWithoutSignInButton")
                }
                if model.deviceRegistration != nil {
                    Button("App zurücksetzen", systemImage: "arrow.counterclockwise", role: .destructive) { confirmsReset = true }
                        .accessibilityIdentifier("resetAppButton")
                }
            } label: {
                Label("Hilfe bei der Anmeldung", systemImage: "questionmark.circle")
                    .font(Typo.subheadStrong)
                    .frame(minHeight: 44)
                    .contentShape(Rectangle())
            }
            .tint(Theme.accent)
            .accessibilityIdentifier("signInHelpMenu")
            .resetAppConfirmation(isPresented: $confirmsReset)
        }
    }

    private func quietButton(_ title: LocalizedStringKey, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title)
                .font(Typo.subheadStrong)
                .frame(maxWidth: .infinity, minHeight: 44)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .foregroundStyle(Theme.accent)
    }

    /// Zweiter Schritt: Code aus der Authenticator-App (Ziffern, iOS schlägt Codes aus „Passwörter“ vor) oder
    /// Wiederherstellungscode `xxxxx-xxxxx`.
    @ViewBuilder
    private var twoFactorStep: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            Label(login, systemImage: "person")
                .labelStyle(TightLabelStyle())
                .font(Typo.headline)
                .foregroundStyle(Theme.textPrimary)
                .lineLimit(1)
            Text(usesRecoveryCode
                 ? "Geben Sie einen Ihrer Wiederherstellungscodes ein (Format xxxxx-xxxxx). Jeder Code gilt nur einmal."
                 : "Ihr Konto ist zusätzlich geschützt. Geben Sie den 6-stelligen Code aus Ihrer Authenticator-App ein.")
                .font(Typo.callout)
                .foregroundStyle(Theme.textSecondary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("twoFactorHint")
        }

        field(usesRecoveryCode ? "Wiederherstellungscode" : "Bestätigungscode", systemImage: "lock.shield") {
            TextField(usesRecoveryCode ? "abcde-12345" : "123456", text: $code)
                .textContentType(usesRecoveryCode ? nil : Self.codeContentType)
                .keyboardType(usesRecoveryCode ? .asciiCapable : .numberPad)
                .textInputAutocapitalization(.never)
                .autocorrectionDisabled()
                .font(.title3.monospacedDigit().weight(.semibold))
                .submitLabel(.go)
                .focused($focus, equals: .code)
                .onSubmit { Task { await signIn() } }
                .onChange(of: code) { _, new in
                    guard !new.isEmpty else { return }
                    error = nil
                    // Vorschlag der Tastatur bzw. sechste Ziffer: sofort prüfen.
                    if !usesRecoveryCode, !isWorking, TwoFactorLogin.isComplete(new, recovery: false) {
                        Task { await signIn() }
                    }
                }
                .accessibilityIdentifier("twoFactorCodeField")
        }

        Button(usesRecoveryCode ? "Code aus der Authenticator-App verwenden" : "Wiederherstellungscode verwenden") {
            usesRecoveryCode.toggle()
            code = ""
            error = nil
            focus = .code
        }
        .font(Typo.subheadStrong)
        .buttonStyle(.plain)
        .foregroundStyle(Theme.accent)
        .frame(minHeight: 44)
        .disabled(isWorking)
        .accessibilityIdentifier("twoFactorModeButton")
    }

    private func leaveTwoFactor() {
        twoFactor = false
        usesRecoveryCode = false
        code = ""
        password = ""
        error = nil
        focus = .password
    }

    private func field(_ title: LocalizedStringKey, systemImage: String, @ViewBuilder content: () -> some View) -> some View {
        VStack(alignment: .leading, spacing: Space.s - 2) {
            Text(title)
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textSecondary)
            HStack(spacing: Space.m) {
                Image(systemName: systemImage)
                    .foregroundStyle(Theme.textTertiary)
                    .frame(width: 22)
                    .accessibilityHidden(true)
                content()
                    .font(Typo.body)
            }
                .padding(.horizontal, Space.m + 2)
                .frame(minHeight: 52)
                .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
                .overlay {
                    RoundedRectangle(cornerRadius: Radius.m, style: .continuous).strokeBorder(Theme.separator, lineWidth: 1)
                }
                .disabled(isWorking)
        }
    }

    private func signIn() async {
        guard !isWorking else { return }
        if let missing = missingInput {
            error = .error(missing.text)
            focus = missing.field
            return
        }
        error = nil
        showsPassword = false
        // Tastatur schließen, bevor der nächste Bildschirm (z. B. die PIN-Tastatur) erscheint.
        focus = nil
        isWorking = true
        defer { isWorking = false }
        do throws(AccountError) {
            try await model.signIn(login: login, password: password, twoFactorCode: twoFactor ? code : nil)
        } catch let failure {
            if case let .api(apiError) = failure, apiError.requiresTwoFactorCode {
                // Passwort stimmt, das Konto hat Zwei-Faktor-Anmeldung: Code abfragen, dieselbe Anmeldung wiederholen.
                twoFactor = true
                code = ""
                focus = .code
            } else if twoFactor, case let .api(apiError) = failure, apiError.isInvalidTwoFactorCode {
                code = ""
                error = .error(usesRecoveryCode
                    ? "Der Wiederherstellungscode ist ungültig oder wurde bereits verwendet."
                    : apiError.message)
                focus = .code
            } else if twoFactor, case let .api(apiError) = failure, apiError.code == "LOGIN_LOCKED" || apiError.status == nil {
                // Gesperrt bzw. offline: im Code-Schritt bleiben, später erneut versuchen.
                error = Self.banner(for: failure) { Task { await signIn() } }
            } else {
                leaveTwoFactor()
                error = Self.banner(for: failure) { Task { await signIn() } }
            }
        }
    }

    /// Falsches Passwort, gesperrtes Konto, Server nicht erreichbar, Zertifikat: einheitlich formuliert; bei fehlender
    /// Verbindung mit „Erneut versuchen“.
    private static func banner(for failure: AccountError, retry: @escaping @MainActor () -> Void) -> BannerMessage {
        if case let .api(apiError) = failure {
            return BannerMessage(Feedback.signIn(apiError), retry: retry)
        }
        return .error(failure.message)
    }
}

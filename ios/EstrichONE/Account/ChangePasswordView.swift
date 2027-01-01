import EstrichCore
import SwiftUI

/// Pflichtwechsel nach einem Einmalpasswort der Administration.
struct ChangePasswordView: View {
    @Environment(AppModel.self) private var model
    @State private var current = ""
    @State private var new = ""
    @State private var repeated = ""
    @State private var errorMessage: String?
    @State private var isWorking = false

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    Text("Sie haben ein Einmalpasswort erhalten. Bitte legen Sie ein eigenes Passwort mit mindestens 12 Zeichen fest. Bis dahin gibt der Server keine Daten frei.")
                }
                Section {
                    FieldBox("Bisheriges Passwort", required: true) {
                        SecureField("Einmalpasswort", text: $current).textContentType(.password).basicsTextInput()
                    }
                    FieldBox("Neues Passwort", required: true, hint: "Mindestens 12 Zeichen") {
                        SecureField("Neues Passwort", text: $new).textContentType(.newPassword).basicsTextInput()
                    }
                    FieldBox("Neues Passwort wiederholen", required: true) {
                        SecureField("Neues Passwort", text: $repeated).textContentType(.newPassword).basicsTextInput()
                    }
                }
                Section {
                    Button {
                        Task { await save() }
                    } label: {
                        ActionLabel("Passwort ändern", isBusy: isWorking)
                    }
                    .primaryActionStyle()
                    .disabled(isWorking || current.isEmpty || new.isEmpty)
                    .listRowBackground(Color.clear)
                    .listRowInsets(EdgeInsets())
                }
            }
            .errorBanner($errorMessage)
            .pageTitle("Neues Passwort")
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { model.cancelSignIn() }
                }
            }
        }
    }

    private func save() async {
        guard new == repeated else {
            errorMessage = "Die beiden neuen Passwörter stimmen nicht überein."
            return
        }
        errorMessage = nil
        isWorking = true
        defer { isWorking = false }
        do throws(AccountError) {
            try await model.changePassword(current: current, new: new)
        } catch {
            errorMessage = error.message
        }
    }
}

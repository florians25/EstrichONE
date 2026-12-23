package de.estrichone.android.ui

import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.Backspace
import androidx.compose.material.icons.filled.Fingerprint
import androidx.compose.material.icons.filled.HourglassTop
import androidx.compose.material.icons.filled.PersonAdd
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material.icons.outlined.Key
import androidx.compose.material.icons.outlined.Language
import androidx.compose.material.icons.outlined.Lock
import androidx.compose.material.icons.outlined.Person
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.autofill.ContentType
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.contentType
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import de.estrichone.android.AppModel
import de.estrichone.android.R
import de.estrichone.android.Stage
import de.estrichone.android.data.PoolUser
import de.estrichone.core.DeviceKind
import de.estrichone.core.PinPolicy
import de.estrichone.core.TwoFactorLogin
import de.estrichone.core.initials

/** Wurzel der Oberfläche: Einrichtung, Anmeldung, Sperre oder Hauptansicht. */
@Composable
fun Root(model: AppModel, unlock: () -> Unit = {}) {
    Box(Modifier.fillMaxSize()) {
        Stages(model, unlock)
        // Update-Bildschirm (Mindestversion), Ablauf des Updates und „Neu in dieser Version“ über allem.
        UpdateOverlay(model)
    }
}

@Composable
private fun Stages(model: AppModel, unlock: () -> Unit) {
    val stage by model.stage.collectAsState()
    val session by model.session.collectAsState()
    when (val s = stage) {
        Stage.Starting -> Box(Modifier.fillMaxSize().background(tones.canvas), contentAlignment = Alignment.Center) { CircularProgressIndicator() }
        Stage.Welcome -> WelcomeScreen(model)
        is Stage.Server -> OnboardingFrame(model, "Server verbinden", "Adresse Ihres EstrichONE-Servers, z. B. estrich.firma.de. Sie steht im Zugangsbrief.") { ServerStep(model, s.address) }
        is Stage.SignIn -> OnboardingFrame(model, "Anmelden", s.serverName.ifBlank { "EstrichONE" }) { SignInStep(model, s) }
        is Stage.TwoFactor -> OnboardingFrame(model, "Bestätigungscode", "Code aus der Authenticator-App bzw. Wiederherstellungscode.") { TwoFactorStep(model, s) }
        is Stage.ChangePassword -> OnboardingFrame(model, "Neues Passwort", "Sie haben ein Einmalpasswort erhalten. Bitte legen Sie ein eigenes Passwort mit mindestens 12 Zeichen fest.") { ChangePasswordStep(model) }
        is Stage.Pending -> OnboardingFrame(model, "Wartet auf Freigabe", "„${s.deviceName}“ ist registriert und muss in der Verwaltung freigegeben werden.") { PendingStep(model) }
        is Stage.ChoosePin -> OnboardingFrame(model, "PIN festlegen", "Poolgerät: Mit dieser 6-stelligen PIN entsperren Sie künftig Ihre Daten auf diesem Gerät.") { ChoosePinStep(model) }
        is Stage.UserPicker -> UserPickerScreen(model, s.users)
        is Stage.PinEntry -> PinEntryScreen(model, s.user)
        Stage.Locked -> LockScreen(model, unlock)
        Stage.Ready -> session?.let { if (it.user.isPortal) PortalScreen(model, it) else MainScreen(model, it) }
            ?: Box(Modifier.fillMaxSize().background(tones.canvas), contentAlignment = Alignment.Center) { CircularProgressIndicator() }
    }
}

/** Markenlogo (E1-Monogramm) auf Navy. */
@Composable
fun BrandMark(size: androidx.compose.ui.unit.Dp = 88.dp, onDark: Boolean = false) {
    val shape = RoundedCornerShape(size * 0.24f)
    Box(Modifier.size(size).clip(shape).background(Brush.linearGradient(if (onDark) listOf(Color(0xFF1A4C8F), NavyLight) else listOf(NavyLight, Navy)))
        .then(if (onDark) Modifier.border(1.dp, Color.White.copy(alpha = 0.18f), shape) else Modifier), contentAlignment = Alignment.Center) {
        Image(painterResource(R.drawable.ic_launcher_foreground), "EstrichONE", modifier = Modifier.size(size * 1.5f))
    }
}

@Composable
private fun WelcomeScreen(model: AppModel) {
    Box(Modifier.fillMaxSize().background(Brush.verticalGradient(listOf(Navy, NavyLight)))) {
        Column(Modifier.align(Alignment.Center).widthIn(max = 560.dp).fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing).padding(28.dp),
            horizontalAlignment = Alignment.CenterHorizontally) {
            Spacer(Modifier.weight(1f))
            BrandMark(112.dp, onDark = true)
            Spacer(Modifier.height(24.dp))
            Text("EstrichONE", color = Color.White, style = MaterialTheme.typography.displaySmall)
            Text("Software für Baustelle, Büro und Kolonne", color = Ice, style = MaterialTheme.typography.titleMedium, textAlign = TextAlign.Center,
                modifier = Modifier.padding(top = 8.dp))
            Spacer(Modifier.height(28.dp))
            listOf("Einsätze und Baustellen auch ohne Verbindung", "Fotos, Bautagebuch und Protokolle vor Ort", "Chat mit Büro und Kolonne").forEach {
                Row(Modifier.fillMaxWidth().padding(vertical = 5.dp), verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.size(8.dp).clip(CircleShape).background(Color(0xFF4DA3FF)))
                    Spacer(Modifier.width(12.dp))
                    Text(it, color = Color.White, style = MaterialTheme.typography.bodyLarge)
                }
            }
            Spacer(Modifier.weight(1f))
            Button(onClick = model::beginSetup, modifier = Modifier.fillMaxWidth(),
                colors = ButtonDefaults.buttonColors(containerColor = Color.White, contentColor = Navy)) { Text("Einrichten", fontSize = 17.sp) }
            TextButton(onClick = model::startDemo, modifier = Modifier.fillMaxWidth().padding(top = 8.dp)) {
                Text("Demo starten", color = Color.White, fontSize = 16.sp)
            }
            Text("Die Demo zeigt Beispieldaten. Es werden keine Daten gesendet.", color = Ice.copy(alpha = 0.8f), style = MaterialTheme.typography.bodySmall)
        }
    }
}

@Composable
private fun OnboardingFrame(model: AppModel, title: String, subtitle: String, content: @Composable ColumnScope.() -> Unit) {
    val error by model.error.collectAsState()
    val busy by model.busy.collectAsState()
    Box(Modifier.fillMaxSize().background(tones.canvas)) {
        Column(Modifier.align(Alignment.TopCenter).widthIn(max = 520.dp).fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing).imePadding()) {
            // Fehler (falsches Passwort, gesperrt, Server nicht erreichbar, Zertifikat) oben, nicht unter der Tastatur.
            FeedbackBanner(error, model::clearError, model::retryLast, Modifier.padding(horizontal = 16.dp).padding(top = 8.dp).testTag("signInError"))
            Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 16.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
                Column(Modifier.fillMaxWidth().padding(top = if (error == null) 20.dp else 4.dp, bottom = 6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                    BrandMark(72.dp)
                    Text(title, style = MaterialTheme.typography.headlineMedium, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center,
                        modifier = Modifier.padding(top = 14.dp))
                    Text(subtitle, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, textAlign = TextAlign.Center,
                        modifier = Modifier.padding(top = 4.dp))
                }
                content()
                if (busy) CircularProgressIndicator(Modifier.align(Alignment.CenterHorizontally))
            }
        }
    }
}

/** Karte mit den Eingaben eines Schritts. */
@Composable
private fun FormCard(content: @Composable ColumnScope.() -> Unit) {
    SectionCard(padding = PaddingValues(20.dp)) { Column(verticalArrangement = Arrangement.spacedBy(14.dp), content = content) }
}

/** Hauptknopf eines Schritts: groß und immer bedienbar; fehlt eine Eingabe, sagt es der Hinweis oben. */
@Composable
private fun StepButton(model: AppModel, text: String, busyText: String = text, onClick: () -> Unit) {
    val busy by model.busy.collectAsState()
    Button(onClick = onClick, enabled = !busy, modifier = Modifier.fillMaxWidth().heightIn(min = 52.dp)) {
        Text(if (busy) busyText else text, style = MaterialTheme.typography.titleMedium)
    }
}

@Composable
private fun ServerStep(model: AppModel, initial: String) {
    var address by rememberSaveable { mutableStateOf(initial) }
    val submit: () -> Unit = { if (address.isBlank()) model.formError("Bitte die Serveradresse eingeben.") else model.connect(address) }
    FormCard {
        OutlinedTextField(address, { address = it }, label = { Text("Serveradresse") }, singleLine = true, modifier = Modifier.fillMaxWidth(),
            leadingIcon = { Icon(Icons.Outlined.Language, null) },
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = ImeAction.Go), keyboardActions = KeyboardActions(onGo = { submit() }))
        StepButton(model, "Weiter", "Verbindung wird geprüft", submit)
    }
    TextButton(onClick = model::startDemo, modifier = Modifier.fillMaxWidth()) { Text("Demo ohne Server starten") }
}

@Composable
private fun PasswordField(value: String, onChange: (String) -> Unit, label: String, modifier: Modifier = Modifier,
    kind: ContentType = ContentType.Password, onDone: (() -> Unit)? = null) {
    var visible by remember { mutableStateOf(false) }
    OutlinedTextField(value, onChange, label = { Text(label) }, singleLine = true, modifier = modifier.fillMaxWidth().semantics { contentType = kind },
        leadingIcon = { Icon(Icons.Outlined.Lock, null) },
        visualTransformation = if (visible) VisualTransformation.None else PasswordVisualTransformation(),
        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password, imeAction = if (onDone != null) ImeAction.Done else ImeAction.Next),
        keyboardActions = KeyboardActions(onDone = { onDone?.invoke() }),
        trailingIcon = { IconButton(onClick = { visible = !visible }) { Icon(if (visible) Icons.Filled.VisibilityOff else Icons.Filled.Visibility, if (visible) "Passwort verbergen" else "Passwort anzeigen") } })
}

@Composable
private fun SignInStep(model: AppModel, stage: Stage.SignIn) {
    var login by rememberSaveable { mutableStateOf(stage.lastLogin ?: "") }
    var password by rememberSaveable { mutableStateOf("") }
    var code by rememberSaveable { mutableStateOf("") }
    var pool by rememberSaveable { mutableStateOf(stage.isPool) }
    var showCode by rememberSaveable { mutableStateOf(false) }
    var showHelp by rememberSaveable { mutableStateOf(false) }
    val loginFocus = remember { FocusRequester() }
    val passwordFocus = remember { FocusRequester() }
    val submit: () -> Unit = {
        when {
            login.isBlank() -> { model.formError("Bitte Anmeldename oder E-Mail eingeben."); loginFocus.requestFocus() }
            password.isBlank() -> { model.formError("Bitte das Passwort eingeben."); passwordFocus.requestFocus() }
            else -> model.signIn(login, password, code.ifBlank { null }, if (pool) DeviceKind.Pool else DeviceKind.Personal)
        }
    }
    FormCard {
        OutlinedTextField(login, { login = it }, label = { Text("Anmeldename oder E-Mail") }, singleLine = true,
            modifier = Modifier.fillMaxWidth().focusRequester(loginFocus).semantics { contentType = ContentType.Username },
            leadingIcon = { Icon(Icons.Outlined.Person, null) },
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Email, imeAction = ImeAction.Next))
        PasswordField(password, { password = it }, "Passwort", Modifier.focusRequester(passwordFocus), onDone = { submit() })
        if (stage.firstDevice) {
            Column {
                Text("Wer nutzt dieses Gerät?", style = MaterialTheme.typography.titleSmall, modifier = Modifier.padding(bottom = 6.dp))
                SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                    SegmentedButton(!pool, { pool = false }, SegmentedButtonDefaults.itemShape(0, 2)) { Text("Nur ich") }
                    SegmentedButton(pool, { pool = true }, SegmentedButtonDefaults.itemShape(1, 2)) { Text("Mehrere") }
                }
                Secondary(if (pool) "Poolgerät: Jede Person entsperrt mit einer eigenen PIN." else "Entsperren mit Fingerabdruck, Gesicht oder Gerätecode.",
                    Modifier.padding(top = 6.dp))
            }
            if (showCode) {
                OutlinedTextField(code, { code = it.uppercase() }, label = { Text("Einrichtungscode") }, singleLine = true, modifier = Modifier.fillMaxWidth(),
                    leadingIcon = { Icon(Icons.Outlined.Key, null) },
                    supportingText = { Text("Mit Code ist das Gerät sofort freigegeben, sonst nach Freigabe durch die Verwaltung.") })
            }
        }
        StepButton(model, "Anmelden", "Anmeldung läuft", submit)
        TextButton(onClick = { showHelp = true }, modifier = Modifier.fillMaxWidth()) { Text("Passwort vergessen?") }
    }
    if (stage.firstDevice && !showCode) TextButton(onClick = { showCode = true }, modifier = Modifier.fillMaxWidth()) { Text("Einrichtungscode eingeben") }
    if (stage.isPool) TextButton(onClick = model::cancelSignIn, modifier = Modifier.fillMaxWidth()) { Text("Zur Benutzerauswahl") }
    TextButton(onClick = model::changeServer, modifier = Modifier.fillMaxWidth()) { Text("Anderer Server") }
    if (showHelp) {
        AlertDialog(onDismissRequest = { showHelp = false }, title = { Text("Passwort vergessen") },
            text = { Text("Ihre Administration kann das Passwort in EstrichONE zurücksetzen. Sie erhalten dann ein Einmalpasswort.") },
            confirmButton = { TextButton(onClick = { showHelp = false }) { Text("OK") } })
    }
}

@Composable
private fun TwoFactorStep(model: AppModel, stage: Stage.TwoFactor) {
    var code by remember { mutableStateOf("") }
    var recovery by remember { mutableStateOf(false) }
    val submit: () -> Unit = {
        if (TwoFactorLogin.isComplete(code, recovery)) model.signIn(stage.login, stage.password, stage.enrollmentCode, stage.kind, code)
        else model.formError(if (recovery) "Bitte den Wiederherstellungscode vollständig eingeben." else "Bitte den 6-stelligen Code eingeben.")
    }
    FormCard {
        OutlinedTextField(code, { code = it }, label = { Text(if (recovery) "Wiederherstellungscode" else "6-stelliger Code") }, singleLine = true,
            modifier = Modifier.fillMaxWidth(), leadingIcon = { Icon(Icons.Outlined.Lock, null) },
            keyboardOptions = KeyboardOptions(keyboardType = if (recovery) KeyboardType.Ascii else KeyboardType.NumberPassword, imeAction = ImeAction.Done),
            keyboardActions = KeyboardActions(onDone = { submit() }))
        StepButton(model, "Bestätigen", "Wird geprüft", submit)
        TextButton(onClick = { recovery = !recovery; code = "" }, modifier = Modifier.fillMaxWidth()) {
            Text(if (recovery) "Code aus der App eingeben" else "Wiederherstellungscode verwenden")
        }
    }
    TextButton(onClick = model::cancelSignIn, modifier = Modifier.fillMaxWidth()) { Text("Andere Anmeldung") }
}

@Composable
private fun ChangePasswordStep(model: AppModel) {
    var current by remember { mutableStateOf("") }
    var new by remember { mutableStateOf("") }
    var repeated by remember { mutableStateOf("") }
    val submit: () -> Unit = {
        if (current.isBlank() || new.isBlank() || repeated.isBlank()) model.formError("Bitte alle drei Felder ausfüllen.") else model.changePassword(current, new, repeated)
    }
    FormCard {
        PasswordField(current, { current = it }, "Einmalpasswort")
        PasswordField(new, { new = it }, "Neues Passwort", kind = ContentType.NewPassword)
        PasswordField(repeated, { repeated = it }, "Neues Passwort wiederholen", kind = ContentType.NewPassword) { submit() }
        Secondary("Mindestens 12 Zeichen. Nicht dasselbe wie das Einmalpasswort.")
        StepButton(model, "Passwort festlegen", "Wird gespeichert", submit)
    }
}

@Composable
private fun PendingStep(model: AppModel) {
    SectionCard {
        RowItem("Freigabe angefragt", icon = Icons.Filled.HourglassTop, iconTint = tones.warning, iconBackground = tones.warningSoft,
            subtitle = "Die Verwaltung sieht das Gerät unter „Geräte“. Danach geht es hier weiter.")
    }
    Button(onClick = model::checkApproval, modifier = Modifier.fillMaxWidth()) { Text("Erneut prüfen") }
    TextButton(onClick = model::cancelSignIn) { Text("Mit anderem Konto anmelden") }
}

@Composable
private fun ChoosePinStep(model: AppModel) {
    var pin by remember { mutableStateOf("") }
    var first by remember { mutableStateOf<String?>(null) }
    Text(if (first == null) "Neue PIN eingeben" else "PIN wiederholen", style = MaterialTheme.typography.titleMedium, modifier = Modifier.fillMaxWidth(), textAlign = TextAlign.Center)
    PinPad(pin, onChange = { value ->
        pin = value
        if (value.length == PinPolicy.LENGTH) {
            val f = first
            if (f == null) {
                PinPolicy.violation(value)?.let { model.formError(it); pin = "" } ?: run { first = value; pin = "" }
            } else {
                model.choosePin(f, value)
                first = null
                pin = ""
            }
        }
    })
}

/** Ziffernblock mit 6 Punkten (wie PINPad auf iOS), große Tasten für Handschuhe. */
@Composable
fun PinPad(pin: String, onChange: (String) -> Unit, dark: Boolean = false) {
    val fg = if (dark) Color.White else MaterialTheme.colorScheme.onSurface
    Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.padding(vertical = 20.dp), horizontalArrangement = Arrangement.spacedBy(16.dp)) {
            repeat(PinPolicy.LENGTH) { i ->
                Box(Modifier.size(16.dp).clip(CircleShape).background(if (i < pin.length) fg else fg.copy(alpha = 0.2f)))
            }
        }
        listOf(listOf("1", "2", "3"), listOf("4", "5", "6"), listOf("7", "8", "9"), listOf("", "0", "⌫")).forEach { row ->
            Row(horizontalArrangement = Arrangement.spacedBy(20.dp), modifier = Modifier.padding(vertical = 8.dp)) {
                row.forEach { key ->
                    Box(Modifier.size(76.dp).clip(CircleShape).background(if (key.isEmpty()) Color.Transparent else fg.copy(alpha = 0.08f))
                        .clickable(enabled = key.isNotEmpty()) {
                            when {
                                key == "⌫" -> onChange(pin.dropLast(1))
                                pin.length < PinPolicy.LENGTH -> onChange(pin + key)
                            }
                        }, contentAlignment = Alignment.Center) {
                        if (key == "⌫") Icon(Icons.AutoMirrored.Filled.Backspace, "Löschen", tint = fg)
                        else Text(key, color = fg, fontSize = 28.sp, fontWeight = FontWeight.Medium)
                    }
                }
            }
        }
    }
}

@Composable
private fun UserPickerScreen(model: AppModel, users: List<PoolUser>) {
    OnboardingFrame(model, "Wer arbeitet?", "Poolgerät. Bitte Namen wählen und mit der persönlichen PIN entsperren.") {
        SectionCard {
            users.forEachIndexed { index, u ->
                if (index > 0) RowDivider(72.dp)
                Row(Modifier.fillMaxWidth().clickable { model.pickUser(u) }.padding(16.dp), verticalAlignment = Alignment.CenterVertically) {
                    Avatar(initials(u.user.displayName), 48.dp)
                    Spacer(Modifier.width(12.dp))
                    Column(Modifier.weight(1f)) {
                        Text(u.user.displayName, style = MaterialTheme.typography.titleMedium)
                        Secondary(u.user.userName)
                    }
                }
            }
        }
        OutlinedButton(onClick = model::addPoolUser, modifier = Modifier.fillMaxWidth()) {
            Icon(Icons.Filled.PersonAdd, null)
            Spacer(Modifier.width(8.dp))
            Text("Andere Person anmelden")
        }
    }
}

@Composable
private fun PinEntryScreen(model: AppModel, user: PoolUser) {
    var pin by remember { mutableStateOf("") }
    val error by model.error.collectAsState()
    Box(Modifier.fillMaxSize().background(Brush.verticalGradient(listOf(Navy, NavyLight)))) {
        Column(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing).padding(24.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            // Falsche PIN u. a. oben als Banner (deckend, auch auf dem dunklen Hintergrund gut lesbar).
            FeedbackBanner(error, model::clearError, modifier = Modifier.testTag("pinError"))
            Spacer(Modifier.height(if (error == null) 32.dp else 12.dp))
            Avatar(initials(user.user.displayName), 72.dp, Color.White.copy(alpha = 0.15f), Color.White)
            Text(user.user.displayName, color = Color.White, style = MaterialTheme.typography.titleLarge, modifier = Modifier.padding(top = 12.dp))
            Text("PIN eingeben", color = Ice, style = MaterialTheme.typography.bodyMedium)
            PinPad(pin, { value ->
                pin = value
                if (value.length == PinPolicy.LENGTH) {
                    model.unlockPool(value)
                    pin = ""
                }
            }, dark = true)
            TextButton(onClick = model::switchUser) { Text("Andere Person", color = Color.White) }
        }
    }
}

@Composable
private fun LockScreen(model: AppModel, unlock: () -> Unit) {
    Box(Modifier.fillMaxSize().background(Brush.verticalGradient(listOf(Navy, NavyLight))), contentAlignment = Alignment.Center) {
        Column(horizontalAlignment = Alignment.CenterHorizontally, modifier = Modifier.padding(32.dp)) {
            BrandMark(96.dp, onDark = true)
            Text("EstrichONE ist gesperrt", color = Color.White, style = MaterialTheme.typography.titleLarge, modifier = Modifier.padding(top = 20.dp))
            Text("Mit Fingerabdruck, Gesicht oder Gerätecode entsperren.", color = Ice, textAlign = TextAlign.Center, modifier = Modifier.padding(top = 6.dp))
            Button(onClick = unlock, modifier = Modifier.padding(top = 28.dp),
                colors = ButtonDefaults.buttonColors(containerColor = Color.White, contentColor = Navy)) {
                Icon(Icons.Filled.Fingerprint, null)
                Spacer(Modifier.width(8.dp))
                Text("Entsperren")
            }
        }
    }
}

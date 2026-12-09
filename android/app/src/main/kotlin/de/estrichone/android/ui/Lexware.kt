package de.estrichone.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.ui.semantics.Role
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Links
import de.estrichone.core.ApiException
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteLexware
import de.estrichone.core.Lexware
import de.estrichone.core.LexwareContactCandidate
import de.estrichone.core.LexwareContactCheck
import de.estrichone.core.LexwareTone
import de.estrichone.core.LexwareVoucher
import de.estrichone.core.bauakteLexware
import de.estrichone.core.PurchaseUpload
import de.estrichone.core.SalesPlan
import de.estrichone.core.uploadPurchase
import de.estrichone.core.salesPlan
import androidx.compose.material3.LinearProgressIndicator
import de.estrichone.core.checkLexwareContact
import de.estrichone.core.importLexwareContact
import de.estrichone.core.lexwareVoucherPdf
import kotlinx.coroutines.delay
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.filled.AddLink
import androidx.compose.material.icons.filled.LinkOff
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.ui.text.input.ImeAction
import de.estrichone.core.BauakteVoucherCandidates
import de.estrichone.core.LexwareAssignment
import de.estrichone.core.LexwareVoucherCandidate
import de.estrichone.core.assignLexwareVoucher
import de.estrichone.core.lexwareCandidates
import de.estrichone.core.unassignLexwareVoucher
import kotlinx.coroutines.launch

@Composable
internal fun LexwareTone.color(): Color = when (this) {
    LexwareTone.Success -> tones.success
    LexwareTone.Warning -> tones.warning
    LexwareTone.Danger -> tones.danger
    LexwareTone.Info -> MaterialTheme.colorScheme.primary
    LexwareTone.Neutral -> tones.textSecondary
}

@Composable
private fun LexwareRow(label: String, value: String, note: String? = null, valueColor: Color = Color.Unspecified) {
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp).padding(horizontal = 16.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.weight(1f))
        Column(Modifier.weight(1.4f).padding(start = 8.dp), horizontalAlignment = Alignment.End) {
            Text(value, style = MaterialTheme.typography.bodyMedium, textAlign = TextAlign.End, color = valueColor)
            note?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, textAlign = TextAlign.End) }
        }
    }
}

/**
 * Lexware Office in der Bauakte als eine Zeile: Antippen öffnet ein eigenes Blatt mit Kontakt, Abgleichstand, Rechnungsplan
 * und den zugeordneten Belegen; mit dem Recht „Belege zuordnen“ dort auch Beleg zuordnen und Zuordnung lösen. Die Akte selbst
 * zeigt keine Lexware-Angaben. Nur mit Modul und Recht, und wenn der Kunde verknüpft ist oder Belege zugeordnet werden dürfen.
 * [onChanged] lädt nach Zuordnen oder Lösen die Lexware-Angaben der Bauakte neu.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun LexwareEntry(session: Session, b: Bauakte, data: BauakteLexware?, onChanged: () -> Unit = {}) {
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    if (!Lexware.visible(modules, permissions) || data == null || (data.contact == null && !data.canAssign)) return
    var open by remember(b.id) { mutableStateOf(false) }
    SectionCard(Modifier.padding(top = Space.xl).testTag("lexwareEntry")) {
        Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).clickable(role = Role.Button) { open = true }.padding(horizontal = 16.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Outlined.Description, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.padding(end = 12.dp))
            Text("Lexware Office", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
            Text(Lexware.voucherCountText(data.vouchers.size), style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
            Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = tones.textSecondary, modifier = Modifier.padding(start = 4.dp).size(20.dp))
        }
    }
    if (open) {
        ModalBottomSheet(onDismissRequest = { open = false }, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
            Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp), verticalAlignment = Alignment.CenterVertically) {
                Text("Lexware Office", style = MaterialTheme.typography.headlineSmall, modifier = Modifier.weight(1f))
                TextButton(onClick = { open = false }) { Text("Fertig") }
            }
            Column(Modifier.verticalScroll(rememberScrollState()).padding(horizontal = 16.dp).padding(bottom = 32.dp).testTag("lexwareSheet")) {
                LexwareSection(session, b, data, loadSelf = false, onChanged = onChanged)
            }
        }
    }
}

/**
 * Lexware Office in der Bauakte (nur online): Kontakt in Lexware Office, Abgleichstand, Rechnungsplan und die zugeordneten
 * Belege. Antippen eines Belegs öffnet das PDF, wenn Lexware Office eines bereitstellt. Mit dem Recht „Belege zuordnen“
 * (serverseitig geprüft, [BauakteLexware.canAssign]) zusätzlich „Beleg zuordnen“ mit Vorschlägen und „Lösen“ je Beleg.
 * In Lexware Office ändert sich dabei nichts.
 */
@Composable
fun LexwareSection(session: Session, b: Bauakte, provided: BauakteLexware? = null, loadSelf: Boolean = true, onChanged: () -> Unit = {},
    initiallyAssigning: Boolean = false) {
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    if (!Lexware.visible(modules, permissions)) return
    var loaded by remember(b.id) { mutableStateOf<BauakteLexware?>(null) }
    var reloads by remember(b.id) { mutableStateOf(0) }
    if (loadSelf) LaunchedEffect(b.id, reloads) { loaded = runCatching { session.api.bauakteLexware(b.id) }.getOrNull() }
    val data = (if (loadSelf) loaded else provided) ?: return
    val changed: () -> Unit = { if (loadSelf) reloads++ else onChanged() }
    // Rechnungsplan aus den zugeordneten Belegen (nur lesend); ohne Recht bleibt er leer.
    var plan by remember(b.id) { mutableStateOf<SalesPlan?>(null) }
    LaunchedEffect(b.id, data.vouchers.size) { plan = if (data.contact == null) null else runCatching { session.api.salesPlan(b.id) }.getOrNull() }
    if (data.contact == null && !data.canAssign) return
    val vouchers = data.vouchers
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val differs = "weicht von EstrichONE ab"
    var assigning by remember(b.id) { mutableStateOf(initiallyAssigning) }
    var releasing by remember(b.id) { mutableStateOf<LexwareVoucher?>(null) }

    data.contact?.let { contact ->
        SectionHeader("Lexware Office")
        SectionCard(Modifier.testTag("lexwareBlock")) {
            LexwareRow("Kontakt in Lexware", contact.name ?: "Lexware-Kontakt", differs.takeIf { Lexware.differs(contact, "name") })
            RowDivider(16.dp)
            LexwareRow("Kundennummer in Lexware", contact.number ?: "ohne Kundennummer")
            Lexware.address(contact).takeIf { it.isNotEmpty() }?.let {
                RowDivider(16.dp)
                LexwareRow("Rechnungsanschrift", it, differs.takeIf { Lexware.differs(contact, "street", "postalCode", "city") })
            }
            contact.email?.let {
                RowDivider(16.dp)
                LexwareRow("E-Mail", it, differs.takeIf { Lexware.differs(contact, "email") })
            }
            val (stateText, tone) = Lexware.syncState(contact.sync)
            if (stateText.isNotEmpty()) {
                RowDivider(16.dp)
                LexwareRow("Abgleich", stateText, Lexware.syncedAt(contact.sync), tone.color())
            }
        }
    }
    plan?.let { p ->
        SectionHeader("Rechnungsplan")
        SectionCard(Modifier.testTag("salesPlan")) {
            Column(Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(p.text, style = MaterialTheme.typography.bodyMedium)
                p.billedFraction?.let { fraction ->
                    LinearProgressIndicator(progress = { fraction }, modifier = Modifier.fillMaxWidth())
                }
            }
        }
    }
    if (vouchers.isNotEmpty()) {
        SectionHeader("Belege aus Lexware Office")
        SectionCard(Modifier.testTag("lexwareVouchers")) {
            vouchers.forEachIndexed { index, voucher ->
                if (index > 0) RowDivider(16.dp)
                VoucherRow(voucher, canOpen = Lexware.canOpen(data), onRelease = if (data.canAssign) ({ releasing = voucher }) else null) {
                    if (!Lexware.canOpen(data)) {
                        model.message(Lexware.NO_PDF_PERMISSION)
                    } else if (!Lexware.pdfAvailable(voucher)) {
                        model.message(Lexware.DRAFT_HINT)
                    } else scope.launch {
                        val result = runCatching { session.api.lexwareVoucherPdf(b.id, voucher.id) }
                        val pdf = result.getOrNull()
                        when {
                            pdf != null -> if (!Links.open(context, pdf, Lexware.fileName(voucher), "application/pdf")) model.error("Keine App zum Öffnen von PDF gefunden.")
                            result.exceptionOrNull() is ApiException -> model.error(result.exceptionOrNull()?.message ?: Lexware.OFFLINE_HINT)
                            else -> model.error(Lexware.OFFLINE_HINT)
                        }
                    }
                }
            }
        }
    }
    if (data.canAssign) {
        SectionCard(Modifier.padding(top = Space.l).testTag("lexwareAssign")) {
            Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).clickable(role = Role.Button) { assigning = true }.padding(horizontal = 16.dp, vertical = 10.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Filled.AddLink, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.padding(end = 12.dp))
                Text("Beleg zuordnen", style = MaterialTheme.typography.bodyLarge, color = MaterialTheme.colorScheme.primary, modifier = Modifier.weight(1f))
            }
        }
        Text("Vorschläge nach Adresse, Kunde, Bauvorhaben und Bauaktennummer. In Lexware Office ändert sich nichts.",
            style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp))
    }
    if (assigning) {
        LexwareAssignSheet(session, b.id, onDismiss = { assigning = false }) {
            assigning = false
            changed()
        }
    }
    releasing?.let { voucher ->
        AlertDialog(onDismissRequest = { releasing = null }, title = { Text("Zuordnung lösen?") },
            text = { Text("${Lexware.title(voucher)} wird von dieser Bauakte gelöst. Der Beleg bleibt in Lexware Office unverändert.") },
            confirmButton = {
                TextButton(onClick = {
                    releasing = null
                    scope.launch {
                        runCatching { session.api.unassignLexwareVoucher(b.id, voucher.id) }
                            .onSuccess { model.message("Zuordnung gelöst."); changed() }
                            .onFailure { model.error(it.message ?: "Die Zuordnung konnte nicht gelöst werden.") }
                    }
                }) { Text("Zuordnung lösen", color = tones.danger) }
            },
            dismissButton = { TextButton(onClick = { releasing = null }) { Text("Abbrechen") } })
    }
}

/**
 * Beleg zuordnen als eigenes Blatt: Suchfeld für die Belegnummer, darüber die Vorschläge des Servers mit kurzem Grund,
 * darunter die übrigen Belege des Kunden bzw. das Suchergebnis. Bereits zugeordnete Belege schlägt der Server nicht vor.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun LexwareAssignSheet(session: Session, bauakteId: String, onDismiss: () -> Unit, onAssigned: () -> Unit) {
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp), verticalAlignment = Alignment.CenterVertically) {
            Text("Beleg zuordnen", style = MaterialTheme.typography.headlineSmall, modifier = Modifier.weight(1f))
            TextButton(onClick = onDismiss) { Text("Abbrechen") }
        }
        LexwareAssignContent(session, bauakteId, onAssigned)
    }
}

/** Inhalt von „Beleg zuordnen“: Suchfeld, Vorschläge mit Grund, übrige Belege bzw. Suchergebnis. */
@Composable
fun LexwareAssignContent(session: Session, bauakteId: String, onAssigned: () -> Unit) {
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    var query by remember { mutableStateOf("") }
    var searched by remember { mutableStateOf(false) }
    var result by remember { mutableStateOf<BauakteVoucherCandidates?>(null) }
    var loading by remember { mutableStateOf(false) }
    var working by remember { mutableStateOf<String?>(null) }
    fun load(text: String) {
        scope.launch {
            loading = true
            runCatching { session.api.lexwareCandidates(bauakteId, text.trim().ifEmpty { null }) }
                .onSuccess { result = it; searched = text.isNotBlank() }
                .onFailure { model.error(if (it is ApiException) it.message ?: "Belege konnten nicht geladen werden." else "Belege zuordnen geht nur mit Verbindung zum Server.") }
            loading = false
        }
    }
    LaunchedEffect(bauakteId) { load("") }
    Column {
        OutlinedTextField(query, { value ->
            query = value
            if (value.isBlank() && searched) load("")
        }, placeholder = { Text(LexwareAssignment.SEARCH_HINT) }, singleLine = true,
            leadingIcon = { Icon(Icons.Filled.Search, null) },
            keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search), keyboardActions = KeyboardActions(onSearch = { load(query) }),
            modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp).testTag("lexwareAssignSearch"))
        Column(Modifier.verticalScroll(rememberScrollState()).padding(horizontal = 16.dp).padding(bottom = 32.dp).testTag("lexwareAssignSheet")) {
            val current = result
            if (loading && current == null) {
                Row(Modifier.fillMaxWidth().padding(24.dp), horizontalArrangement = Arrangement.Center) { CircularProgressIndicator() }
            } else if (current != null) {
                val split = LexwareAssignment.split(current.vouchers, searched)
                if (split.suggestions.isEmpty() && split.others.isEmpty()) {
                    Text(LexwareAssignment.emptyText(current.customerLinked, searched), style = MaterialTheme.typography.bodyMedium,
                        color = tones.textSecondary, modifier = Modifier.padding(16.dp))
                }
                listOf(LexwareAssignment.SUGGESTIONS_TITLE to split.suggestions, LexwareAssignment.othersTitle(searched) to split.others)
                    .filter { it.second.isNotEmpty() }
                    .forEach { (title, items) ->
                        SectionHeader(title)
                        SectionCard(Modifier.testTag(if (title == LexwareAssignment.SUGGESTIONS_TITLE) "lexwareSuggestions" else "lexwareOthers")) {
                            items.forEachIndexed { index, candidate ->
                                if (index > 0) RowDivider(16.dp)
                                CandidateRow(candidate, LexwareAssignment.takenText(candidate, bauakteId), working == candidate.lexwareId, enabled = working == null) {
                                    working = candidate.lexwareId
                                    scope.launch {
                                        runCatching { session.api.assignLexwareVoucher(bauakteId, candidate) }
                                            .onSuccess { model.message("${Lexware.title(candidate.asVoucher)} zugeordnet."); onAssigned() }
                                            .onFailure { model.error(it.message ?: "Der Beleg konnte nicht zugeordnet werden.") }
                                        working = null
                                    }
                                }
                            }
                        }
                    }
            }
        }
    }
}

@Composable
private fun CandidateRow(candidate: LexwareVoucherCandidate, taken: String?, working: Boolean, enabled: Boolean, onAssign: () -> Unit) {
    val voucher = candidate.asVoucher
    val statusText = Lexware.status(voucher.status, voucher.type).first
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).clickable(enabled = enabled && taken == null, role = Role.Button, onClick = onAssign)
        .padding(horizontal = 16.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Text("${Lexware.typeText(voucher.type)} ${Lexware.number(voucher)}", style = MaterialTheme.typography.bodyLarge)
            Text(listOf(Lexware.detail(voucher), statusText).filter { it.isNotEmpty() }.joinToString(", "),
                style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
            candidate.contactName?.takeIf { it.isNotBlank() }?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
            LexwareAssignment.reason(candidate)?.let {
                Text(it, style = MaterialTheme.typography.bodySmall, color = tones.success, modifier = Modifier.testTag("lexwareReason"))
            }
            taken?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.warning) }
        }
        when {
            working -> CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
            taken == null -> Text("Zuordnen", style = MaterialTheme.typography.labelLarge, color = if (enabled) MaterialTheme.colorScheme.primary else tones.textTertiary,
                modifier = Modifier.padding(start = 8.dp))
        }
    }
}

@Composable
private fun VoucherRow(voucher: LexwareVoucher, canOpen: Boolean = true, onRelease: (() -> Unit)? = null, onClick: () -> Unit) {
    val (statusText, tone) = Lexware.status(voucher.status, voucher.type)
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).clickable(onClick = onClick).padding(start = 16.dp, end = if (onRelease != null) 4.dp else 16.dp, top = 10.dp, bottom = 10.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Outlined.Description, null, tint = if (canOpen && Lexware.pdfAvailable(voucher)) MaterialTheme.colorScheme.primary else tones.textTertiary,
            modifier = Modifier.padding(end = 12.dp))
        Column(Modifier.weight(1f)) {
            Text("${Lexware.typeText(voucher.type)} ${Lexware.number(voucher)}", style = MaterialTheme.typography.bodyLarge)
            Text(Lexware.detail(voucher), style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
        }
        Text(statusText, style = MaterialTheme.typography.labelLarge, color = tone.color(), modifier = Modifier.padding(start = 8.dp))
        onRelease?.let {
            IconButton(onClick = it, modifier = Modifier.testTag("lexwareRelease")) {
                Icon(Icons.Filled.LinkOff, "Zuordnung lösen", tint = tones.textSecondary)
            }
        }
    }
}

/** Stand der Prüfung gegen Lexware Office im Formular „Neuer Kunde“. */
class LexwareCheckState {
    var check by mutableStateOf<LexwareContactCheck?>(null)
    /** „Trotzdem neu anlegen“: Der Nutzer legt den Kunden bewusst ohne Verknüpfung an. */
    var anyway by mutableStateOf(false)
    /** Die verbindliche Prüfung beim Klick auf Anlegen läuft. */
    var running by mutableStateOf(false)
    /** Rückfrage „Ohne Prüfung anlegen“, wenn die Prüfung nicht möglich war. */
    var askUnchecked by mutableStateOf(false)

    val hits: List<LexwareContactCandidate> get() = check?.takeIf { it.checked }?.candidates.orEmpty()
}

/**
 * Verbindliche Prüfung beim Klick auf Anlegen: erst in Lexware Office prüfen (über den Server, mit den endgültigen
 * Angaben), dann anlegen. Bei Treffern wird nicht angelegt, bis der Nutzer übernimmt oder „Trotzdem neu anlegen“ wählt.
 * Ist die Prüfung nicht möglich (keine Verbindung, Lexware Office nicht erreichbar), fragt die App nach.
 *
 * @return true, wenn angelegt werden darf.
 */
suspend fun LexwareCheckState.confirm(session: Session, name: String, company: Boolean, street: String, postalCode: String, city: String,
    phone: String, uncheckedConfirmed: Boolean = false): Boolean {
    if (!Lexware.checkActive(session.modules.value, session.permissions.value) || anyway) return true
    val request = Lexware.checkRequest(name, company, street, postalCode, city, phone) ?: return true
    running = true
    val result = runCatching { session.api.checkLexwareContact(request) }.getOrNull()
    running = false
    if (result == null || !result.checked) {
        if (uncheckedConfirmed) return true
        askUnchecked = true
        return false
    }
    check = result
    return result.candidates.isEmpty()
}

/**
 * Anzeige der Prüfung beim Anlegen eines Kunden (mit eingeschaltetem Modul, unabhängig vom Schalter „Mit Lexware Office
 * abgleichen“): Schon während der Eingabe wird entprellt gesucht; maßgeblich ist die Prüfung beim Klick auf Anlegen
 * ([confirm]). Gibt es den Kunden in Lexware Office schon, erscheint die Warnung mit den Treffern. „Aus Lexware Office
 * übernehmen“ legt den Kunden auf dem Server mit den Lexware-Daten an und verknüpft ihn; sonst entscheidet der Nutzer mit
 * „Trotzdem neu anlegen“ bewusst.
 *
 * @param onImported Kunde übernommen: ID und Name des neuen Kunden.
 * @param onUnchecked Der Nutzer hat „Ohne Prüfung anlegen“ bestätigt.
 */
@Composable
fun LexwareCustomerCheck(
    session: Session, state: LexwareCheckState, name: String, company: Boolean, street: String, postalCode: String, city: String, phone: String,
    onImported: (String, String) -> Unit, onUnchecked: () -> Unit = {},
) {
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    if (!Lexware.checkActive(modules, permissions)) return
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val request = Lexware.checkRequest(name, company, street, postalCode, city, phone)
    LaunchedEffect(request) {
        state.anyway = false
        if (request == null) {
            state.check = null
        } else {
            delay(500) // entprellt: erst nach einer kurzen Pause beim Tippen
            state.check = runCatching { session.api.checkLexwareContact(request) }.getOrNull()
        }
    }
    if (state.running) Secondary("Prüfung in Lexware Office läuft", Modifier.testTag("lexwareRunning"))
    if (state.askUnchecked) {
        androidx.compose.material3.AlertDialog(
            onDismissRequest = { state.askUnchecked = false },
            title = { Text("Prüfung in Lexware Office nicht möglich") },
            text = { Text("Die Prüfung in Lexware Office ist derzeit nicht möglich. Möchten Sie den Kunden ohne Prüfung anlegen? Gibt es ihn dort schon, entsteht ein doppelter Eintrag.") },
            confirmButton = { androidx.compose.material3.TextButton(onClick = { state.askUnchecked = false; onUnchecked() }) { Text("Ohne Prüfung anlegen") } },
            dismissButton = { androidx.compose.material3.TextButton(onClick = { state.askUnchecked = false }) { Text("Abbrechen") } },
        )
    }
    val check = state.check
    val hits = state.hits
    if (hits.isEmpty() || check == null) return

    Banner(Lexware.EXISTS_WARNING, Icons.Filled.Warning, tones.warning, tones.warningSoft, Modifier.testTag("lexwareWarning"))
    SectionCard {
        hits.forEachIndexed { index, candidate: LexwareContactCandidate ->
            if (index > 0) RowDivider(16.dp)
            val contact = candidate.contact
            when {
                contact.linkedContactId != null -> RowItem(contact.name,
                    subtitle = "${Lexware.candidateLine(candidate)}. Bereits verknüpft mit dem Kunden ${contact.linkedContactName.orEmpty()}.".trim())
                Lexware.canImport(check, candidate) -> RowItem(contact.name, subtitle = Lexware.candidateLine(candidate), value = "Aus Lexware Office übernehmen",
                    onClick = {
                        scope.launch {
                            val result = runCatching { session.api.importLexwareContact(contact.id) }
                            val id = result.getOrNull()?.takeIf { it.imported }?.contactId
                            if (id != null) {
                                session.synchronizeNow()
                                onImported(id, contact.name)
                            } else {
                                model.error(result.exceptionOrNull()?.message
                                    ?: "In EstrichONE gibt es bereits einen ähnlichen Kunden. Bitte wählen Sie den vorhandenen Kunden.")
                            }
                        }
                    })
                else -> RowItem(contact.name, subtitle = Lexware.candidateLine(candidate))
            }
        }
    }
    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.weight(1f)) {
            Text("Trotzdem neu anlegen")
            Secondary("Der Kunde wird ohne Verknüpfung mit Lexware Office angelegt.")
        }
        androidx.compose.material3.Switch(state.anyway, { state.anyway = it }, modifier = Modifier.testTag("lexwareAnyway"))
    }
}

/**
 * Eingangsbeleg zur Bauakte hochladen (Modul „Eingangsbelege“, nur online): Foto oder PDF bzw. XRechnung über das
 * Speicherzugriffsframework. Der Server liest E-Rechnungen und erkennt doppelte Dateien; an Lexware Office gibt das Büro
 * den Beleg weiter. Sichtbar mit dem Recht „Eingangsbelege hochladen“.
 */
@Composable
fun PurchaseUploadSection(session: Session, b: Bauakte) {
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    if (!modules.purchasesUploadOn || "purchases.edit" !in permissions) return
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var busy by remember { mutableStateOf(false) }
    val launcher = androidx.activity.compose.rememberLauncherForActivityResult(androidx.activity.result.contract.ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        val resolver = context.contentResolver
        val name = resolver.query(uri, null, null, null, null)?.use { c ->
            val index = c.getColumnIndex(android.provider.OpenableColumns.DISPLAY_NAME)
            if (c.moveToFirst() && index >= 0) c.getString(index) else null
        } ?: "Beleg"
        val type = resolver.getType(uri) ?: ""
        val raw = resolver.openInputStream(uri)?.use { it.readBytes() } ?: return@rememberLauncherForActivityResult
        // Große Fotos verkleinern (Lexware Office nimmt höchstens 5 MB an), andere Bilder als JPEG senden.
        val bytes = if (type.startsWith("image/") && (raw.size > PurchaseUpload.MAX_BYTES || type != "image/jpeg" && type != "image/png")) {
            android.graphics.BitmapFactory.decodeByteArray(raw, 0, raw.size)?.let { bitmap ->
                java.io.ByteArrayOutputStream().also { bitmap.compress(android.graphics.Bitmap.CompressFormat.JPEG, 70, it) }.toByteArray()
            } ?: raw
        } else raw
        val fileName = if (bytes !== raw) name.substringBeforeLast('.') + ".jpg" else name
        PurchaseUpload.problem(bytes.size)?.let { model.error(it); return@rememberLauncherForActivityResult }
        busy = true
        scope.launch {
            val result = runCatching { PurchaseUpload.text(session.api.uploadPurchase(bytes, fileName, b.id)) }
            busy = false
            result.onSuccess { model.message(it) }.onFailure {
                model.error(it.message ?: "Der Beleg konnte nicht hochgeladen werden. Belege lassen sich nur mit Verbindung zum Server hochladen.")
            }
        }
    }

    SectionHeader("Eingangsbelege")
    SectionCard(Modifier.testTag("purchaseUpload")) {
        Column(Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text("Lieferschein, Rechnung oder Quittung zu dieser Bauakte. Das Büro prüft den Beleg und gibt ihn an Lexware Office weiter.",
                style = MaterialTheme.typography.bodyMedium)
            androidx.compose.material3.OutlinedButton(
                onClick = { launcher.launch(arrayOf("image/*", "application/pdf", "application/xml", "text/xml")) },
                enabled = !busy, modifier = Modifier.fillMaxWidth(),
            ) { Text(if (busy) "Wird hochgeladen" else "Foto, PDF oder XRechnung hochladen") }
        }
    }
}

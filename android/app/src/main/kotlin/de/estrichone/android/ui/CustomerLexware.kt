package de.estrichone.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.OpenInNew
import androidx.compose.material.icons.filled.CloudOff
import androidx.compose.material.icons.filled.LinkOff
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Sync
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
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
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Links
import de.estrichone.core.ApiException
import de.estrichone.core.ApiDate
import de.estrichone.core.CustomerLexware
import de.estrichone.core.CustomerLexwarePresentation
import de.estrichone.core.CustomerLexwareSnapshot
import de.estrichone.core.CustomerLexwareVouchers
import de.estrichone.core.EstrichOneApi
import de.estrichone.core.Lexware
import de.estrichone.core.LexwareCustomerVoucher
import de.estrichone.core.LexwareStateText
import de.estrichone.core.customerLexware
import de.estrichone.core.customerLexwareVouchers
import de.estrichone.core.customerVoucherPdf
import de.estrichone.core.lexwareStatus
import de.estrichone.core.retryCustomerLexwareCreation
import de.estrichone.core.runCustomerLexwareSync
import de.estrichone.core.unlinkCustomerLexware
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.Instant

/** Ohne Verbindung (kein Netz, Server nicht erreichbar) statt einer Ablehnung des Servers. */
private fun Throwable.offline(): Boolean = this !is ApiException || isOffline

/**
 * Lexware Office auf der Kundenkarte (wie die Kundenseite im Web): Verknüpfung mit Kontakt und Kundennummer in Lexware
 * Office, Abgleich und Änderungsabgleich mit Hinweisen, Anlage in Lexware Office, Abweichungen und die Belege des Kontakts
 * (Antippen öffnet das PDF, mit dem Recht „Beleg-PDF öffnen“). Aktionen wie im Web nur mit dem Recht „Belege zuordnen“:
 * Jetzt abgleichen, Anlage erneut versuchen, Verknüpfung lösen. Ohne eingerichtete Anbindung erscheint nichts; ohne
 * Verbindung der zuletzt geladene Stand mit Hinweis.
 */
@Composable
fun CustomerLexwareBlock(session: Session, contactId: String) {
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val permissions by session.permissions.collectAsState()
    val backend = session.store.backend
    val key = CustomerLexwarePresentation.cacheKey(contactId)
    var snapshot by remember(contactId) {
        mutableStateOf(backend.meta(key)?.let { text -> runCatching { EstrichOneApi.json.decodeFromString(CustomerLexwareSnapshot.serializer(), text) }.getOrNull() })
    }
    var configured by remember { mutableStateOf(backend.meta(CustomerLexwarePresentation.CONFIGURED_KEY)?.toBooleanStrictOrNull()) }
    var offline by remember(contactId) { mutableStateOf(false) }
    var loading by remember(contactId) { mutableStateOf(true) }
    var vouchersError by remember(contactId) { mutableStateOf<String?>(null) }
    var working by remember(contactId) { mutableStateOf<String?>(null) }
    var unlinking by remember(contactId) { mutableStateOf(false) }
    var reloads by remember(contactId) { mutableStateOf(0) }
    var refresh by remember(contactId) { mutableStateOf(false) }

    LaunchedEffect(contactId, reloads) {
        loading = true
        try {
            val status = runCatching { withContext(Dispatchers.IO) { session.api.lexwareStatus() } }
            status.exceptionOrNull()?.let { if (it.offline()) { offline = true; return@LaunchedEffect } }
            status.getOrNull()?.let {
                configured = it.configured
                backend.setMeta(CustomerLexwarePresentation.CONFIGURED_KEY, it.configured.toString())
                if (!it.configured) return@LaunchedEffect
            }
            val state = runCatching { withContext(Dispatchers.IO) { session.api.customerLexware(contactId) } }
                .getOrElse { error ->
                    offline = error.offline()
                    if (!offline && snapshot == null) model.error(error.message ?: CustomerLexwarePresentation.UNAVAILABLE)
                    return@LaunchedEffect
                }
            offline = false
            vouchersError = null
            var vouchers: CustomerLexwareVouchers? = null
            if (state.link != null) {
                runCatching { withContext(Dispatchers.IO) { session.api.customerLexwareVouchers(contactId, refresh) } }
                    .onSuccess { vouchers = it }
                    .onFailure { vouchersError = if (it.offline()) CustomerLexwarePresentation.UNAVAILABLE else it.message }
            }
            val fresh = CustomerLexwareSnapshot(state, vouchers, ApiDate.format(Instant.now()))
            snapshot = fresh
            backend.setMeta(key, EstrichOneApi.json.encodeToString(CustomerLexwareSnapshot.serializer(), fresh))
        } finally {
            loading = false
            refresh = false
        }
    }

    fun act(action: String, success: String, call: suspend () -> Unit) {
        working = action
        scope.launch {
            runCatching { withContext(Dispatchers.IO) { call() } }
                .onSuccess {
                    model.message(success)
                    // Der Abgleich kann Angaben des Kunden geändert haben: lokal abgleichen, dann neu laden.
                    session.synchronize()
                    reloads++
                }
                .onFailure { model.error(if (it.offline()) CustomerLexwarePresentation.OFFLINE_ACTION else it.message ?: CustomerLexwarePresentation.OFFLINE_ACTION) }
            working = null
        }
    }

    fun openPdf(voucher: LexwareCustomerVoucher) {
        when {
            !CustomerLexwarePresentation.canOpenPdf(permissions) -> model.message(Lexware.NO_PDF_PERMISSION)
            !Lexware.pdfAvailable(voucher.asVoucher) -> model.message(Lexware.DRAFT_HINT)
            else -> {
                working = voucher.lexwareId
                scope.launch {
                    val result = runCatching { withContext(Dispatchers.IO) { session.api.customerVoucherPdf(contactId, voucher.lexwareId) } }
                    working = null
                    val pdf = result.getOrNull()
                    when {
                        pdf != null -> if (!Links.open(context, pdf, Lexware.fileName(voucher.asVoucher), "application/pdf")) model.error("Keine App zum Öffnen von PDF gefunden.")
                        result.exceptionOrNull()?.offline() == false -> model.error(result.exceptionOrNull()?.message ?: Lexware.OFFLINE_HINT)
                        result.isSuccess -> model.error("Das PDF wurde nicht gefunden.")
                        else -> model.error(Lexware.OFFLINE_HINT)
                    }
                }
            }
        }
    }

    if (configured == false) return
    val data = snapshot?.state
    Column(Modifier.testTag("customerLexware")) {
        SectionHeader(CustomerLexwarePresentation.TITLE, action = if (data?.link != null && !offline) "Aktualisieren" else null,
            onAction = { refresh = true; reloads++ })
        if (data == null) {
            SectionCard {
                if (loading) {
                    Row(Modifier.fillMaxWidth().padding(16.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                        Secondary("Angaben aus Lexware Office werden geladen")
                    }
                } else {
                    Secondary(CustomerLexwarePresentation.UNAVAILABLE, Modifier.padding(16.dp))
                }
            }
            return@Column
        }
        StatusCard(data, working, onRetry = {
            act("retry", "Die Anlage in Lexware Office wurde erneut angestoßen.") { session.api.retryCustomerLexwareCreation(contactId) }
        }, onSync = {
            act("sync", "Mit Lexware Office abgeglichen.") { session.api.runCustomerLexwareSync(contactId) }
        }, onUnlink = { unlinking = true }, onOpen = { url -> Links.web(context, url) })
        if (offline) {
            Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 6.dp).testTag("customerLexwareOffline"),
                verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Filled.CloudOff, null, tint = tones.textSecondary, modifier = Modifier.padding(end = 8.dp).size(16.dp))
                Text(CustomerLexwarePresentation.offlineText(snapshot?.savedAt), style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
            }
        }
        val deviations = if (data.link != null) data.sync?.deviations.orEmpty() else emptyList()
        if (deviations.isNotEmpty()) {
            SectionHeader("Abweichungen zu Lexware Office")
            SectionCard(Modifier.testTag("customerLexwareDeviations")) {
                deviations.forEachIndexed { index, deviation ->
                    if (index > 0) RowDivider(16.dp)
                    Column(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(deviation.label.ifEmpty { deviation.field }, style = MaterialTheme.typography.titleSmall)
                        ValueLine("EstrichONE", deviation.estrichOne)
                        ValueLine("Lexware Office", deviation.lexware)
                    }
                }
            }
            Note(CustomerLexwarePresentation.DEVIATIONS_HINT)
        }
        if (data.link != null) {
            val vouchers = snapshot?.vouchers?.vouchers.orEmpty()
            SectionHeader("Belege aus Lexware Office")
            SectionCard(Modifier.testTag("customerLexwareVouchers")) {
                if (vouchers.isEmpty()) Secondary(vouchersError ?: CustomerLexwarePresentation.NO_VOUCHERS, Modifier.padding(16.dp))
                vouchers.forEachIndexed { index, voucher ->
                    if (index > 0) RowDivider(16.dp)
                    CustomerVoucherRow(voucher, CustomerLexwarePresentation.canOpenPdf(permissions), working == voucher.lexwareId, enabled = working == null,
                        onOpenInLexware = voucher.url.takeIf { it.isNotBlank() }?.let { url -> { Links.web(context, url) } }) { openPdf(voucher) }
                }
            }
            CustomerLexwarePresentation.summary(vouchers).takeIf { it.isNotEmpty() }?.let { Note(it, Modifier.testTag("customerLexwareSummary")) }
        }
    }
    if (unlinking) {
        AlertDialog(onDismissRequest = { unlinking = false }, title = { Text("Verknüpfung mit Lexware Office lösen?") },
            text = { Text(CustomerLexwarePresentation.UNLINK_QUESTION) },
            confirmButton = {
                TextButton(onClick = {
                    unlinking = false
                    act("unlink", "Verknüpfung gelöst.") { session.api.unlinkCustomerLexware(contactId) }
                }) { Text("Lösen", color = tones.danger) }
            },
            dismissButton = { TextButton(onClick = { unlinking = false }) { Text("Abbrechen") } })
    }
}

@Composable
private fun StatusCard(data: CustomerLexware, working: String?, onRetry: () -> Unit, onSync: () -> Unit, onUnlink: () -> Unit, onOpen: (String) -> Unit) {
    val link = data.link
    SectionCard(Modifier.testTag("customerLexwareStatus")) {
        StateRow("Verknüpfung", CustomerLexwarePresentation.linkText(link))
        if (link != null) {
            RowDivider(16.dp)
            StateRow("Kontakt in Lexware", LexwareStateText(link.name ?: "Lexware-Kontakt"), plain = true)
            RowDivider(16.dp)
            StateRow("Kundennummer in Lexware", LexwareStateText(link.number ?: "ohne Kundennummer"), plain = true)
            RowDivider(16.dp)
            StateRow("Herkunft", LexwareStateText(CustomerLexwarePresentation.originText(link.origin)), plain = true)
            Lexware.date(link.linkedAt).takeIf { it.isNotEmpty() }?.let {
                RowDivider(16.dp)
                StateRow("Verknüpft seit", LexwareStateText(it), plain = true)
            }
        }
        RowDivider(16.dp)
        StateRow("Abgleich", CustomerLexwarePresentation.syncSwitch(data.syncEnabled, link != null))
        val change = CustomerLexwarePresentation.change(if (link == null) null else data.sync)
        if (change.text.isNotEmpty()) {
            RowDivider(16.dp)
            StateRow("Änderungsabgleich", change)
        }
        val creation = CustomerLexwarePresentation.creation(data)
        if (creation.text.isNotEmpty()) {
            RowDivider(16.dp)
            StateRow("Anlage", creation)
            if (creation.retry) ActionRow("Erneut versuchen", Icons.Filled.Refresh, working == "retry", working == null, onClick = onRetry)
        }
        if (CustomerLexwarePresentation.showsLinkHint(data)) {
            RowDivider(16.dp)
            Secondary(CustomerLexwarePresentation.LINK_HINT, Modifier.padding(horizontal = 16.dp, vertical = 10.dp))
        }
        link?.url?.takeIf { it.isNotBlank() }?.let { url ->
            RowDivider(16.dp)
            ActionRow("In Lexware öffnen", Icons.AutoMirrored.Filled.OpenInNew, false, true, Modifier.testTag("customerLexwareOpen")) { onOpen(url) }
        }
        if (CustomerLexwarePresentation.canRunSync(data)) {
            RowDivider(16.dp)
            ActionRow("Jetzt abgleichen", Icons.Filled.Sync, working == "sync", working == null, Modifier.testTag("customerLexwareSyncNow"), onClick = onSync)
        }
        if (CustomerLexwarePresentation.canUnlink(data)) {
            RowDivider(16.dp)
            ActionRow("Verknüpfung lösen", Icons.Filled.LinkOff, working == "unlink", working == null, Modifier.testTag("customerLexwareUnlink"),
                danger = true, onClick = onUnlink)
        }
    }
}

@Composable
private fun StateRow(label: String, state: LexwareStateText, plain: Boolean = false) {
    Column(Modifier.fillMaxWidth().heightIn(min = 48.dp).padding(horizontal = 16.dp, vertical = 10.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(label, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.weight(1f))
            Text(state.text, style = MaterialTheme.typography.bodyMedium, textAlign = TextAlign.End,
                color = if (plain) MaterialTheme.colorScheme.onSurface else state.tone.color(), modifier = Modifier.weight(1.4f).padding(start = 8.dp))
        }
        if (state.hint.isNotEmpty()) Text(state.hint, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
    }
}

@Composable
private fun ActionRow(title: String, icon: androidx.compose.ui.graphics.vector.ImageVector, busy: Boolean, enabled: Boolean, modifier: Modifier = Modifier,
    danger: Boolean = false, onClick: () -> Unit) {
    val color = when {
        !enabled -> tones.textTertiary
        danger -> tones.danger
        else -> MaterialTheme.colorScheme.primary
    }
    Row(modifier.fillMaxWidth().heightIn(min = 52.dp).clickable(enabled = enabled, role = Role.Button, onClick = onClick).padding(horizontal = 16.dp, vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, tint = color, modifier = Modifier.padding(end = 12.dp).size(20.dp))
        Text(title, style = MaterialTheme.typography.bodyLarge, color = color, modifier = Modifier.weight(1f))
        if (busy) CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp)
    }
}

@Composable
private fun ValueLine(side: String, value: String?) {
    Row {
        Text(side, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, modifier = Modifier.weight(1f))
        Text(value?.takeIf { it.isNotBlank() } ?: "(leer)", style = MaterialTheme.typography.bodySmall, textAlign = TextAlign.End,
            modifier = Modifier.weight(1.6f))
    }
}

@Composable
private fun Note(text: String, modifier: Modifier = Modifier) {
    Text(text, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, modifier = modifier.padding(horizontal = 16.dp, vertical = 6.dp))
}

@Composable
private fun CustomerVoucherRow(voucher: LexwareCustomerVoucher, canOpen: Boolean, busy: Boolean, enabled: Boolean, onOpenInLexware: (() -> Unit)?,
    onClick: () -> Unit) {
    val item = voucher.asVoucher
    val (statusText, tone) = Lexware.status(voucher.status, voucher.type)
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).clickable(enabled = enabled, onClick = onClick)
        .padding(start = 16.dp, end = if (onOpenInLexware != null) 4.dp else 16.dp, top = 10.dp, bottom = 10.dp).testTag("customerLexwareVoucher"),
        verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Outlined.Description, null, tint = if (canOpen && Lexware.pdfAvailable(item)) MaterialTheme.colorScheme.primary else tones.textTertiary,
            modifier = Modifier.padding(end = 12.dp))
        Column(Modifier.weight(1f)) {
            Text("${Lexware.typeText(voucher.type)} ${Lexware.number(item)}", style = MaterialTheme.typography.bodyLarge)
            Text(CustomerLexwarePresentation.detail(voucher), style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
        }
        if (busy) CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp)
        else Text(statusText, style = MaterialTheme.typography.labelLarge, color = tone.color(), modifier = Modifier.padding(start = 8.dp))
        onOpenInLexware?.let {
            IconButton(onClick = it) { Icon(Icons.AutoMirrored.Filled.OpenInNew, "In Lexware öffnen", tint = tones.textSecondary) }
        }
    }
}

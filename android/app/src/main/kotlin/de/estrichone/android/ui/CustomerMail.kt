package de.estrichone.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.CloudOff
import androidx.compose.material.icons.outlined.Email
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ExposedDropdownMenuBox
import androidx.compose.material3.ExposedDropdownMenuDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.MenuAnchorType
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import de.estrichone.core.ApiException
import de.estrichone.core.CustomerMailCompose
import de.estrichone.core.CustomerMailDraft
import de.estrichone.core.customerMailCompose
import de.estrichone.core.sendCustomerMail
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/**
 * Blatt „Per E-Mail senden“: Protokoll oder Dokument der Bauakte an Kunde und Beteiligte. Empfänger, Vorlagen und Anhänge
 * kommen vom Server (gleicher Endpunkt wie im Web), gesendet wird über das Firmenkonto mit Signatur. Nur online.
 * [attachment] wählt einen Anhang vor (`file:{id}` oder `report:bauakte`).
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun CustomerMailSheet(bauakteId: String, attachment: String?, onDismiss: () -> Unit) {
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        CustomerMailContent(bauakteId, attachment, onDone = onDismiss, modifier = Modifier.verticalScroll(rememberScrollState()))
    }
}

/** Inhalt des Blatts (auch für Screenshots ohne Blatt). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun CustomerMailContent(bauakteId: String, attachment: String?, onDone: () -> Unit, modifier: Modifier = Modifier) {
    val session = LocalSession.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    var reloads by remember { mutableStateOf(0) }
    var compose by remember { mutableStateOf<CustomerMailCompose?>(null) }
    var draft by remember { mutableStateOf<CustomerMailDraft?>(null) }
    var loadError by remember { mutableStateOf<String?>(null) }
    var sendError by remember { mutableStateOf<String?>(null) }
    var sending by remember { mutableStateOf(false) }
    LaunchedEffect(bauakteId, reloads) {
        loadError = null
        try {
            val loaded = withContext(Dispatchers.IO) { session.api.customerMailCompose(bauakteId) }
            compose = loaded
            draft = CustomerMailDraft.start(loaded, attachment)
        } catch (e: ApiException) {
            loadError = if (e.isOffline) CustomerMailDraft.OFFLINE else e.message ?: CustomerMailDraft.OFFLINE
        } catch (e: Exception) {
            loadError = CustomerMailDraft.OFFLINE
        }
    }

    Column(modifier.padding(horizontal = 20.dp).padding(bottom = 28.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Text("Per E-Mail senden", style = MaterialTheme.typography.headlineSmall)
        val loaded = compose
        val current = draft
        when {
            loadError != null -> {
                EmptyState(Icons.Outlined.CloudOff, "Keine Verbindung", loadError) {
                    Button(onClick = { reloads++ }) { Text("Erneut versuchen") }
                }
            }
            loaded != null && !loaded.configured -> {
                EmptyState(Icons.Outlined.Email, "E-Mail nicht eingerichtet",
                    loaded.hint ?: "Für den Versand muss im Web unter Verwaltung, E-Mail ein Konto eingerichtet sein.")
            }
            loaded == null || current == null -> SkeletonRows(4)
            else -> {
                sendError?.let { Text(it, color = tones.danger, modifier = Modifier.testTag("customerMailError")) }
                val from = current.sender(loaded)
                if (loaded.senders.size > 1) {
                    // „Senden als“: nur Adressen, die die Verwaltung freigegeben hat; Anzeigename ist immer der Betrieb.
                    var openFrom by remember { mutableStateOf(false) }
                    ExposedDropdownMenuBox(openFrom, { openFrom = it }) {
                        OutlinedTextField(from?.label ?: "", {}, readOnly = true, label = { Text("Senden als") },
                            trailingIcon = { ExposedDropdownMenuDefaults.TrailingIcon(openFrom) },
                            modifier = Modifier.fillMaxWidth().menuAnchor(MenuAnchorType.PrimaryNotEditable).testTag("customerMailSender"))
                        ExposedDropdownMenu(openFrom, { openFrom = false }) {
                            loaded.senders.forEach { option ->
                                DropdownMenuItem(text = { Text(option.label) }, onClick = { openFrom = false; draft = current.copy(senderAddress = option.address) })
                            }
                        }
                    }
                } else if (from != null) {
                    Secondary("Absender: ${from.label}")
                }
                from?.let { Secondary("Antworten gehen an: ${it.replyTo.ifBlank { it.address }}") }
                GroupLabel("Empfänger")
                SectionCard {
                    loaded.recipients.forEachIndexed { index, recipient ->
                        if (index > 0) RowDivider(inset = 56.dp)
                        val chosen = recipient.id in current.selected
                        Row(Modifier.fillMaxWidth().heightIn(min = 56.dp)
                            .clickable(role = Role.Checkbox) { draft = current.copy(selected = if (chosen) current.selected - recipient.id else current.selected + recipient.id) }
                            .padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                            Checkbox(checked = chosen, onCheckedChange = null, modifier = Modifier.padding(horizontal = 4.dp))
                            Spacer(Modifier.width(8.dp))
                            Column(Modifier.weight(1f).padding(vertical = 8.dp)) {
                                Text(recipient.name.ifBlank { recipient.address })
                                Secondary(if (recipient.name.isBlank()) recipient.source else "${recipient.address}, ${recipient.source}")
                            }
                        }
                    }
                }
                OutlinedTextField(current.extra, { draft = current.copy(extra = it) }, label = { Text("Weitere Adressen") },
                    supportingText = { Text(if (loaded.recipients.isEmpty()) "Für Kunde und Beteiligte ist keine E-Mail-Adresse hinterlegt. Mehrere Adressen durch Komma trennen."
                        else "Mehrere Adressen durch Komma trennen.") },
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Email, capitalization = KeyboardCapitalization.None),
                    modifier = Modifier.fillMaxWidth().testTag("customerMailExtra"))

                GroupLabel("Nachricht")
                if (loaded.templates.size > 1) {
                    var open by remember { mutableStateOf(false) }
                    ExposedDropdownMenuBox(open, { open = it }) {
                        OutlinedTextField(loaded.templates.firstOrNull { it.key == current.templateKey }?.name ?: "", {}, readOnly = true, label = { Text("Vorlage") },
                            trailingIcon = { ExposedDropdownMenuDefaults.TrailingIcon(open) },
                            modifier = Modifier.fillMaxWidth().menuAnchor(MenuAnchorType.PrimaryNotEditable))
                        ExposedDropdownMenu(open, { open = false }) {
                            loaded.templates.forEach { template ->
                                DropdownMenuItem(text = { Text(template.name) }, onClick = { open = false; draft = current.apply(template) })
                            }
                        }
                    }
                }
                OutlinedTextField(current.subject, { draft = current.copy(subject = it) }, label = { Text("Betreff") }, singleLine = true,
                    modifier = Modifier.fillMaxWidth().testTag("customerMailSubject"))
                OutlinedTextField(current.body, { draft = current.copy(body = it) }, label = { Text("Text") }, minLines = 6,
                    modifier = Modifier.fillMaxWidth().testTag("customerMailBody"))

                if (loaded.attachments.isNotEmpty()) {
                    loaded.attachments.groupBy { it.group }.forEach { (group, items) ->
                        GroupLabel(group.ifBlank { "Anhänge" })
                        SectionCard {
                            items.forEachIndexed { index, item ->
                                if (index > 0) RowDivider(inset = 56.dp)
                                val on = item.key in current.attachments
                                Row(Modifier.fillMaxWidth().heightIn(min = 56.dp)
                                    .clickable(role = Role.Checkbox) { draft = current.copy(attachments = if (on) current.attachments - item.key else current.attachments + item.key) }
                                    .padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                                    Checkbox(checked = on, onCheckedChange = null, modifier = Modifier.padding(horizontal = 4.dp))
                                    Spacer(Modifier.width(8.dp))
                                    Column(Modifier.weight(1f).padding(vertical = 8.dp)) {
                                        Text(item.name)
                                        item.sizeBytes?.let { Secondary("${(it / 1024).coerceAtLeast(1)} KB") }
                                    }
                                }
                            }
                        }
                    }
                }

                loaded.userEmail?.let { me ->
                    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text("Kopie an mich")
                            Secondary(me)
                        }
                        Switch(current.copyToMe, { draft = current.copy(copyToMe = it) })
                    }
                }
                Secondary("Die Signatur wird beim Senden angefügt. Die E-Mail erscheint im Verlauf der Bauakte.")

                val problem = current.problem(loaded.recipients)
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedButton(onClick = onDone, modifier = Modifier.weight(1f)) { Text("Abbrechen") }
                    Button(onClick = {
                        scope.launch {
                            sending = true
                            sendError = null
                            try {
                                val request = current.request(loaded.recipients, loaded.attachments)
                                val response = withContext(Dispatchers.IO) { session.api.sendCustomerMail(bauakteId, request) }
                                if (response.outcome != "queued") {
                                    sendError = response.message ?: "Die E-Mail konnte nicht gesendet werden."
                                } else {
                                    model.message(if (request.to.size == 1) "E-Mail an ${request.to[0].address} wird gesendet." else "E-Mail an ${request.to.size} Empfänger wird gesendet.")
                                    onDone()
                                }
                            } catch (e: ApiException) {
                                sendError = if (e.isOffline) CustomerMailDraft.OFFLINE else e.message ?: "Die E-Mail konnte nicht gesendet werden."
                            } finally {
                                sending = false
                            }
                        }
                    }, enabled = problem == null && !sending, modifier = Modifier.weight(1f).testTag("customerMailSend")) {
                        if (sending) CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp) else Text("Senden")
                    }
                }
                if (problem != null && (current.extra.isNotBlank() || current.selected.isEmpty())) Secondary(problem)
            }
        }
    }
}

/** Menüpunkt „Per E-Mail senden“ für Listen (nur mit Recht). */
@Composable
fun CustomerMailMenuItem(onClick: () -> Unit) {
    DropdownMenuItem(text = { Text("Per E-Mail senden") }, leadingIcon = { androidx.compose.material3.Icon(Icons.Outlined.Email, null) },
        onClick = onClick, modifier = Modifier.testTag("customerMailMenuItem"))
}

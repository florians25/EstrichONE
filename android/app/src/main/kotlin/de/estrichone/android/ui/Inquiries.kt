package de.estrichone.android.ui

import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Directions
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.outlined.Call
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Folder
import androidx.compose.material.icons.outlined.Image
import androidx.compose.material.icons.outlined.Mail
import androidx.compose.material.icons.outlined.MarkEmailRead
import androidx.compose.material.icons.outlined.Place
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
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
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.ApiDate
import de.estrichone.core.Dates
import de.estrichone.core.Inquiry
import de.estrichone.core.InquiryDetail
import de.estrichone.core.InquiryEntry
import de.estrichone.core.addInquiryNote
import de.estrichone.core.answerInquiry
import de.estrichone.core.inquiries
import de.estrichone.core.inquiry
import de.estrichone.core.setInquiryStatus
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Anfragen der Kunden: offene bzw. alle, wartende Kunden zuerst. */
@Composable
fun InquiriesScreen() {
    val session = LocalSession.current
    val nav = LocalNav.current
    var openOnly by rememberSaveable { mutableStateOf(true) }
    var search by rememberSaveable { mutableStateOf("") }
    val state = rememberLoad(openOnly) { session.api.inquiries(openOnly) }
    val load by state
    ScreenScaffold("Anfragen") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable(), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            item {
                SearchField(search, { search = it }, "Name, Ort oder Nummer suchen", Modifier.padding(bottom = 10.dp))
                SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().testTag("inquiryFilter")) {
                    SegmentedButton(selected = openOnly, onClick = { openOnly = true }, shape = segmentShape(0, 2)) { Text("Offen", maxLines = 1) }
                    SegmentedButton(selected = !openOnly, onClick = { openOnly = false }, shape = segmentShape(1, 2)) { Text("Alle", maxLines = 1) }
                }
            }
            item {
                LoadView(load, onRetry = { state.value = Load.Loading }, screen = "Anfragen") {
                    val list = Inquiry.sorted((load as? Load.Done)?.value.orEmpty(), search)
                    if (list.isEmpty()) {
                        EmptyState(Icons.Outlined.MarkEmailRead, if (search.isBlank()) "Keine offenen Anfragen".takeIf { openOnly } ?: "Keine Anfragen" else "Nichts gefunden",
                            "Anfragen aus Webformular, Telefon und E-Mail stehen hier.".takeIf { search.isBlank() })
                    } else {
                        SectionCard {
                            list.forEachIndexed { index, i ->
                                if (index > 0) RowDivider()
                                RowItem(i.title, icon = Icons.Outlined.MarkEmailRead,
                                    subtitle = listOfNotNull(i.summary.ifEmpty { null },
                                        listOfNotNull(if (i.awaitingReply) "Wartet auf Antwort" else Inquiry.statusLabel(i.inquiryStatus),
                                            ApiDate.parse(i.calledAt)?.let { Dates.ago(it) }).joinToString(", ")).joinToString("\n"),
                                    showChevron = true, onClick = { nav.push(Route.Inquiry(i.id)) }, trailing = { if (i.awaitingReply) CountBadge(1) })
                            }
                        }
                    }
                }
            }
        }
    }
}

/** Eine Anfrage: Kontakt, interne Notizen, Angaben, Dateien, Verlauf, Antwort an den Kunden und Status. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun InquiryScreen(id: String) {
    val session = LocalSession.current
    val model = LocalModel.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val permissions by session.permissions.collectAsState()
    val canEdit = Inquiry.PERMISSION_EDIT in permissions
    var load by remember { mutableStateOf<Load<InquiryDetail>>(Load.Loading) }
    var text by rememberSaveable { mutableStateOf("") }
    var noteText by rememberSaveable { mutableStateOf("") }
    var addsNote by rememberSaveable { mutableStateOf(false) }
    var busy by remember { mutableStateOf(false) }
    var menu by remember { mutableStateOf(false) }
    var asksStatus by remember { mutableStateOf<String?>(null) }
    LaunchedEffect(id) { load = attempt { session.api.inquiry(id) } }
    val detail = (load as? Load.Done)?.value

    fun run(message: String, clears: Boolean = false, onDone: () -> Unit = {}, call: suspend () -> InquiryDetail) {
        busy = true
        scope.launch {
            when (val result = attempt(call)) {
                is Load.Done -> { load = result; if (clears) text = ""; onDone(); model.message(message) }
                is Load.Failed -> model.error(result.message)
                Load.Loading -> Unit
            }
            busy = false
        }
    }
    fun setStatus(status: String, notify: Boolean) = run("Status: ${Inquiry.statusLabel(status)}") {
        session.api.setInquiryStatus(id, status, notify)
        session.api.inquiry(id)
    }
    fun open(fileId: String, name: String, mime: String) {
        scope.launch {
            val bytes = withContext(Dispatchers.IO) { runCatching { session.api.bytes("files/$fileId/content") }.getOrNull() }
            if (bytes == null || !Links.open(context, bytes, name, mime)) model.error("Die Datei lässt sich gerade nicht öffnen.")
        }
    }

    ScreenScaffold(detail?.inquiry?.number ?: "Anfrage", actions = {
        if (canEdit && detail?.inquiry?.isOpen == true) {
            IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, "Status ändern") }
            DropdownMenu(menu, { menu = false }) {
                listOf("open", "inProgress", "cancelled").filter { it != detail.inquiry.inquiryStatus }.forEach { status ->
                    DropdownMenuItem(text = { Text("Status: ${Inquiry.statusLabel(status)}") }, onClick = {
                        menu = false
                        // Nur fragen, wenn der Kunde wirklich eine E-Mail bekäme.
                        if (detail.notifiesCustomer && status != "open") asksStatus = status else setStatus(status, false)
                    })
                }
            }
        }
    }) { padding ->
        LoadView(load, onRetry = { scope.launch { load = attempt { session.api.inquiry(id) } } }, screen = "Anfrage") {
            val full = detail ?: return@LoadView
            val i = full.inquiry
            LazyColumn(contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.readable()) {
                item {
                    Text(i.title, style = MaterialTheme.typography.headlineSmall)
                    i.subject?.takeIf { it.isNotBlank() }?.let { Text(it, style = MaterialTheme.typography.bodyLarge) }
                    FlowRow(Modifier.padding(top = 6.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        Pill(Inquiry.statusLabel(i.inquiryStatus), MaterialTheme.colorScheme.primary, tones.infoSoft)
                        if (i.awaitingReply) Pill("Wartet auf Antwort", tones.warning, tones.warningSoft)
                    }
                }
                item {
                    SectionCard {
                        val contact = i.callerName?.takeIf { it.isNotBlank() && it != i.title }
                        contact?.let { ValueRow("Ansprechpartner", it) }
                        i.callerPhone?.takeIf { it.isNotBlank() }?.let { phone ->
                            ValueRow("Telefon", phone, icon = Icons.Outlined.Call, onClickLabel = "Anrufen", onClick = { Links.call(context, phone) },
                                trailing = { RoundAction(Icons.Filled.Phone, "Anrufen", RoundKind.Phone) { Links.call(context, phone) } })
                        }
                        i.callerEmail?.takeIf { it.isNotBlank() }?.let { mail ->
                            ValueRow("E-Mail", mail, icon = Icons.Outlined.Mail, onClickLabel = "E-Mail schreiben", onClick = { Links.mail(context, mail) },
                                trailing = { RoundAction(Icons.Outlined.Mail, "E-Mail schreiben", RoundKind.Soft) { Links.mail(context, mail) } })
                        }
                        i.address?.let { address ->
                            ValueRow("Baustelle", address, icon = Icons.Outlined.Place, onClickLabel = "Route öffnen",
                                onClick = { Links.route(context, address.replace("\n", ", ")) },
                                trailing = { RoundAction(Icons.Filled.Directions, "Route öffnen", RoundKind.Place) { Links.route(context, address.replace("\n", ", ")) } })
                        }
                        i.convertedBauakteId?.let { bauakte ->
                            RowItem("Bauakte ${i.convertedBauakteNumber ?: "öffnen"}", icon = Icons.Outlined.Folder, showChevron = true,
                                onClick = { nav.push(Route.Bauakte(bauakte)) })
                        }
                    }
                }
                // Interne Notizen direkt unter dem Kontakt, neueste zuerst.
                val notes = full.history.filter { it.isNote }.reversed()
                if (canEdit || notes.isNotEmpty()) item {
                    SectionCard(padding = PaddingValues(16.dp)) {
                        Column(Modifier.testTag("inquiryNotes"), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Text("Interne Notizen", style = MaterialTheme.typography.titleSmall, modifier = Modifier.weight(1f))
                                if (canEdit) TextButton(onClick = { addsNote = true }) { Text("Notiz hinzufügen") }
                            }
                            if (notes.isEmpty()) Secondary("Noch keine Notiz.")
                            notes.forEach { entry ->
                                Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(tones.warningSoft).padding(12.dp)) {
                                    Text(entry.text ?: "")
                                    Secondary(listOfNotNull(entry.userName, ApiDate.parse(entry.at)?.let { Dates.ago(it) }).joinToString(", "))
                                }
                            }
                        }
                    }
                }
                val facts = listOfNotNull(
                    i.area?.let { "Fläche" to it }, i.screedType?.takeIf { it.isNotBlank() }?.let { "Estrichart" to it },
                    i.desiredStart?.let { day -> "Wunschtermin" to (runCatching { java.time.LocalDate.parse(day).format(java.time.format.DateTimeFormatter.ofPattern("dd.MM.yyyy")) }.getOrDefault(day)) },
                ) + full.answers.map { it.label to it.value } + listOfNotNull("Eingang" to Inquiry.sourceLabel(i.source, i.formName), i.handledByName?.let { "Zuständig" to it })
                item { SectionCard { facts.forEach { (label, value) -> ValueRow(label, value) } } }
                i.notes?.trim()?.takeIf { it.isNotEmpty() }?.let { message ->
                    item {
                        SectionCard(padding = PaddingValues(16.dp)) {
                            Text("Nachricht", style = MaterialTheme.typography.titleSmall)
                            Text(message, modifier = Modifier.padding(top = 4.dp))
                        }
                    }
                }
                if (full.files.isNotEmpty()) item {
                    SectionCard {
                        full.files.forEachIndexed { index, f ->
                            if (index > 0) RowDivider()
                            RowItem(f.name, icon = if (f.contentType.startsWith("image/")) Icons.Outlined.Image else Icons.Outlined.Description, showChevron = true,
                                onClick = { open(f.id, f.name, f.contentType) })
                        }
                    }
                }
                item { GroupLabel("Verlauf") }
                items(full.history.filter { !it.isNote }, key = { it.id }) { InquiryEntryRow(it) }
                if (canEdit) item {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        if (full.canReply) DictationField(text, { text = it.take(4000) }, "Antwort an den Kunden", minLines = 3)
                        Secondary(full.replyHint)
                        if (full.canReply) Button(onClick = {
                            val value = text
                            run("Antwort gesendet", clears = true) { session.api.answerInquiry(id, value, byMail = full.canMail) }
                        }, enabled = text.isNotBlank() && !busy, modifier = Modifier.fillMaxWidth()) { Text("Antwort senden") }
                    }
                }
            }
        }
    }
    if (addsNote) AlertDialog(onDismissRequest = { if (noteText.isBlank()) addsNote = false }, title = { Text("Interne Notiz") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                DictationField(noteText, { noteText = it.take(4000) }, "Notiz", minLines = 3)
                Secondary("Nur im Betrieb sichtbar, nicht für den Kunden.")
            }
        },
        confirmButton = {
            TextButton(enabled = noteText.isNotBlank() && !busy, onClick = {
                val value = noteText
                run("Notiz gespeichert", onDone = { noteText = ""; addsNote = false }) { session.api.addInquiryNote(id, value) }
            }) { Text("Sichern") }
        },
        dismissButton = { TextButton(onClick = { addsNote = false }) { Text("Abbrechen") } })
    asksStatus?.let { status ->
        AlertDialog(onDismissRequest = { asksStatus = null }, title = { Text("Status: ${Inquiry.statusLabel(status)}") },
            text = { Text("Soll der Kunde darüber eine E-Mail bekommen?") },
            confirmButton = { TextButton(onClick = { asksStatus = null; setStatus(status, true) }) { Text("Mit E-Mail") } },
            dismissButton = {
                Row {
                    TextButton(onClick = { asksStatus = null }) { Text("Abbrechen") }
                    TextButton(onClick = { asksStatus = null; setStatus(status, false) }) { Text("Ohne E-Mail") }
                }
            })
    }
}

@Composable
private fun InquiryEntryRow(e: InquiryEntry) {
    val time = ApiDate.parse(e.at)?.let { Dates.ago(it) } ?: ""
    if (!e.isMessage) {
        Secondary(listOf(e.eventText, time).filter { it.isNotEmpty() }.joinToString(", "), Modifier.fillMaxWidth().padding(horizontal = 12.dp))
        return
    }
    Row(Modifier.fillMaxWidth(), horizontalArrangement = if (e.isFromCustomer) Arrangement.Start else Arrangement.End) {
        Column(Modifier.fillMaxWidth(0.86f).clip(RoundedCornerShape(16.dp))
            .background(if (e.isFromCustomer) tones.card else tones.infoSoft).padding(12.dp)) {
            Text(if (e.isFromCustomer) "Kunde" else (e.userName ?: "Betrieb"),
                style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.primary)
            Text(e.text ?: "")
            Secondary(time)
        }
    }
}

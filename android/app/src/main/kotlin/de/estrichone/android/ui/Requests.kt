package de.estrichone.android.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.outlined.CloudUpload
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDatePickerState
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
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.AppModules
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteStatus
import de.estrichone.core.MaterialRequestDraft
import de.estrichone.core.MaterialRequestRecorder
import de.estrichone.core.MaterialRequestStatus
import de.estrichone.core.OrderArticle
import de.estrichone.core.OrderCatalog
import de.estrichone.core.RequestLineDraft
import de.estrichone.core.SyncState
import de.estrichone.core.materialListPdf
import de.estrichone.core.materialRequests
import de.estrichone.core.orderCatalog
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset

/** Screenshot-Modus: Anforderung vorbelegt (wie iOS). */
object RequestPreset {
    var filled: Boolean = false
}

/** Stand als kleine Kapsel (immer mit Text). */
@Composable
fun RequestStatusChip(status: MaterialRequestStatus) {
    val (tint, soft) = when (status) {
        MaterialRequestStatus.Requested -> MaterialTheme.colorScheme.primary to tones.infoSoft
        MaterialRequestStatus.Ordered -> tones.warning to tones.warningSoft
        MaterialRequestStatus.FromStock, MaterialRequestStatus.Delivered -> tones.success to tones.successSoft
        MaterialRequestStatus.Done -> MaterialTheme.colorScheme.onSurfaceVariant to tones.fill
        MaterialRequestStatus.Rejected -> tones.danger to tones.dangerSoft
    }
    Text(status.title, color = tint, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold,
        modifier = Modifier.background(soft, RoundedCornerShape(50)).padding(horizontal = 8.dp, vertical = 3.dp)
            .semantics { contentDescription = "Stand ${status.title}" })
}

/**
 * Materialanforderungen der Bauakte mit Stand je Position, „Material anfordern“ und Materialliste als PDF. Lager oder Bestellung
 * entscheidet das Büro. Offline erfasste Anforderungen stehen mit „wird übertragen“ in der Liste.
 */
@Composable
fun MaterialRequestsSection(session: de.estrichone.android.Session, b: Bauakte) {
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val canRequest = ("materials.request" in permissions || "materials.manage" in permissions) && b.status != BauakteStatus.Cancelled
    if (!modules.isOn(AppModules.ORDERS) || !(canRequest || "materials.read" in permissions)) return
    val nav = LocalNav.current
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val requests = rememberRefreshable("material-requests/${b.id}") { session.api.materialRequests(b.id) }
    val pending by session.local(b.id) { MaterialRequestRecorder(session.store).pending(b.id) }
    SectionHeader("Material", action = if (canRequest) "Material anfordern" else null, onAction = if (canRequest) ({ nav.push(Route.RequestMaterial(b.id)) }) else null)
    SectionCard(Modifier.testTag("materialRequests")) {
        if (canRequest) {
            RowItem("Material anfordern", icon = Icons.Outlined.Inventory2, subtitle = "Artikel und Mengen; Lager oder Bestellung entscheidet das Büro",
                showChevron = true, onClick = { nav.push(Route.RequestMaterial(b.id)) }, modifier = Modifier.testTag("requestMaterialButton"))
        }
        pending.forEach { request ->
            RowDivider(16.dp)
            RowItem(request.summary, icon = Icons.Outlined.CloudUpload,
                subtitle = if (request.state == SyncState.Problem) "Übertragung fehlgeschlagen, siehe Synchronisation" else "Wird übertragen")
        }
        requests.value.orEmpty().forEach { request ->
            request.lines.forEach { line ->
                RowDivider(16.dp)
                Column(Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = 10.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(line.description, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                        Text("${MaterialRequestDraft.text(line.quantity)} ${line.unit}", style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                    }
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        RequestStatusChip(line.status)
                        Secondary(line.sourceText ?: request.neededText, maxLines = 2)
                    }
                    line.notes?.let { Secondary(it) }
                }
            }
        }
        if (requests.value.isNullOrEmpty() && pending.isEmpty()) {
            if (canRequest) RowDivider(16.dp)
            Secondary(if (requests.value == null) "Der Stand wird angezeigt, sobald eine Verbindung besteht." else "Noch kein Material angefordert.",
                Modifier.padding(16.dp))
        }
        if (!requests.value.isNullOrEmpty()) {
            RowDivider(16.dp)
            RowItem("Materialliste (PDF)", icon = Icons.Outlined.Description, onClick = {
                scope.launch {
                    val pdf = runCatching { withContext(Dispatchers.IO) { session.api.materialListPdf(b.id) } }.getOrNull()
                    if (pdf != null) Links.open(context, pdf, "Materialliste ${b.numberText} ${b.title}.pdf", "application/pdf")
                    else model.message("Die Materialliste gibt es nur mit Verbindung zum Server.")
                }
            }, modifier = Modifier.testTag("materialListButton"))
        }
    }
}

/**
 * „Material anfordern“: Artikel suchen, Mengen und Bemerkung je Position, benötigt bis, Bemerkung. Speichert immer zuerst auf dem
 * Gerät und überträgt über die Warteschlange (auch offline).
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun RequestMaterialScreen(bauakteId: String) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val recorder = remember { MaterialRequestRecorder(session.store) }
    val bauakte = remember { session.service.bauakte(bauakteId) }
    var catalog by remember { mutableStateOf(recorder.cachedCatalog()) }
    var draft by remember { mutableStateOf(MaterialRequestDraft()) }
    var searching by remember { mutableStateOf(false) }
    var pickingDate by remember { mutableStateOf(false) }
    var saving by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val status by session.status.collectAsState()

    LaunchedEffect(Unit) {
        val fresh = runCatching { withContext(Dispatchers.IO) { session.api.orderCatalog() } }.getOrNull()
        if (fresh != null) {
            recorder.rememberCatalog(fresh)
            catalog = fresh
        }
        val current = catalog
        if (RequestPreset.filled && current != null) {
            var filled = MaterialRequestDraft(neededBy = LocalDate.now().plusDays(2), notes = "Für den 1. Bauabschnitt")
            current.articles.take(3).forEach { filled = filled.add(it) }
            val amounts = listOf("60", "8", "2")
            draft = filled.copy(lines = filled.lines.mapIndexed { i, l -> l.copy(quantity = amounts[minOf(i, 2)], notes = if (i == 2) "Breite 4 m" else "") })
        }
    }

    fun update(line: RequestLineDraft, change: (RequestLineDraft) -> RequestLineDraft) {
        draft = draft.copy(lines = draft.lines.map { if (it.id == line.id) change(it) else it })
    }

    ScreenScaffold("Material anfordern", subtitle = bauakte?.title) { padding ->
        Column(Modifier.readable().verticalScroll(rememberScrollState()).padding(padding.content(extraBottom = 24)), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text("Material und Mengen", style = MaterialTheme.typography.titleSmall)
            SectionCard {
                draft.lines.forEachIndexed { index, line ->
                    if (index > 0) RowDivider(16.dp)
                    Column(Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = 8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Column(Modifier.weight(1f)) {
                                if (line.article == null) {
                                    OutlinedTextField(line.description, { value -> update(line) { it.copy(description = value.take(300)) } },
                                        label = { Text("Bezeichnung") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                                } else {
                                    Text(line.description, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.Medium)
                                    Secondary(listOfNotNull(line.article?.articleNumber?.let { "Art.-Nr. $it" }, line.article?.sourceTitle).joinToString(", "))
                                }
                            }
                            OutlinedTextField(line.quantity, { value -> update(line) { it.copy(quantity = value.take(10)) } },
                                label = { Text("Menge") }, suffix = { Text(line.unit) }, singleLine = true,
                                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                                modifier = Modifier.width(130.dp).padding(start = 8.dp).testTag("requestQuantity"))
                            IconButton(onClick = { draft = draft.copy(lines = draft.lines.filter { it.id != line.id }) }) {
                                Icon(Icons.Filled.Delete, "Position ${index + 1} entfernen")
                            }
                        }
                        OutlinedTextField(line.notes, { value -> update(line) { it.copy(notes = value.take(500)) } }, label = { Text("Bemerkung (optional)") },
                            singleLine = true, modifier = Modifier.fillMaxWidth())
                    }
                }
                if (draft.lines.isNotEmpty()) RowDivider(16.dp)
                RowItem("Artikel suchen", icon = Icons.Filled.Search, onClick = { if (catalog != null) searching = true },
                    subtitle = if (catalog == null) "Nach der ersten Verbindung zum Server verfügbar" else null, modifier = Modifier.testTag("requestSearchArticles"))
                if (catalog?.allowFreeLines != false) {
                    RowDivider(16.dp)
                    RowItem("Freie Position", icon = Icons.Filled.Add, onClick = { draft = draft.copy(lines = draft.lines + RequestLineDraft(article = null)) })
                }
            }
            Secondary((catalog?.sourceHint?.let { "$it " } ?: "") + "Ob das Material aus dem Lager kommt oder bestellt wird, entscheidet das Büro.")
            SectionCard {
                RowItem("Benötigt bis", icon = Icons.Filled.CalendarMonth,
                    value = draft.neededBy?.let { "${de.estrichone.core.Dates.weekdayName(it).take(2)}, ${de.estrichone.core.AbsenceText.date(it.toString())}" } ?: "ohne Termin",
                    onClick = { pickingDate = true })
            }
            OutlinedTextField(draft.notes, { draft = draft.copy(notes = it.take(2000)) }, label = { Text("Bemerkung") }, minLines = 2,
                placeholder = { Text("z. B. für den 1. Bauabschnitt") }, modifier = Modifier.fillMaxWidth())
            if (status.offline) Banner("Keine Verbindung: Die Anforderung wird gespeichert und automatisch übertragen.", Icons.Outlined.CloudUpload, tones.warning, tones.warningSoft)
            error?.let { Text(it, color = tones.danger) }
            Button(onClick = {
                draft.validate()?.let { error = it; return@Button }
                saving = true
                scope.launch {
                    val result = runCatching { withContext(Dispatchers.IO) { recorder.record(draft, bauakteId) } }
                    saving = false
                    result.onSuccess {
                        session.synchronizeNow()
                        session.memo.remove("material-requests/$bauakteId")
                        model.message(if (draft.lines.size == 1) "Material angefordert (1 Position)." else "Material angefordert (${draft.lines.size} Positionen).")
                        nav.back()
                    }.onFailure { error = it.message ?: "Die Anforderung konnte nicht gespeichert werden." }
                }
            }, enabled = !saving, modifier = Modifier.fillMaxWidth().height(52.dp).testTag("requestSave")) {
                Text(if (saving) "Wird gespeichert …" else "Anfordern")
            }
        }
    }
    if (searching) {
        val current = catalog
        if (current != null) ArticleSearchDialog(current, onPick = { draft = draft.add(it) }) { searching = false }
    }
    if (pickingDate) {
        val state = rememberDatePickerState(initialSelectedDateMillis = (draft.neededBy ?: LocalDate.now().plusDays(2)).atStartOfDay().toInstant(ZoneOffset.UTC).toEpochMilli())
        DatePickerDialog(onDismissRequest = { pickingDate = false }, confirmButton = {
            TextButton(onClick = {
                state.selectedDateMillis?.let { draft = draft.copy(neededBy = Instant.ofEpochMilli(it).atZone(ZoneOffset.UTC).toLocalDate()) }
                pickingDate = false
            }) { Text("Übernehmen") }
        }, dismissButton = {
            TextButton(onClick = { draft = draft.copy(neededBy = null); pickingDate = false }) { Text("Ohne Termin") }
        }) { DatePicker(state) }
    }
}

/** Artikelsuche nach Bezeichnung, Artikelnummer oder Lieferant; Antippen übernimmt den Artikel. */
@Composable
private fun ArticleSearchDialog(catalog: OrderCatalog, onPick: (OrderArticle) -> Unit, onDismiss: () -> Unit) {
    var text by remember { mutableStateOf("") }
    var picked by remember { mutableStateOf(setOf<String>()) }
    AlertDialog(onDismissRequest = onDismiss, title = { Text("Artikel suchen") }, text = {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(text, { text = it }, label = { Text("Bezeichnung, Artikelnummer, Lieferant") }, singleLine = true,
                leadingIcon = { Icon(Icons.Filled.Search, null) }, modifier = Modifier.fillMaxWidth())
            val found = catalog.search(text)
            if (found.isEmpty()) Secondary("Keine Artikel gefunden.")
            LazyColumn(Modifier.heightIn(max = 380.dp)) {
                items(found, key = { it.id }) { article ->
                    Row(Modifier.fillMaxWidth().heightIn(min = 52.dp).clickable { onPick(article); picked = picked + article.id }.padding(vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(article.name, style = MaterialTheme.typography.bodyLarge)
                            Secondary(listOfNotNull(article.articleNumber?.let { "Art.-Nr. $it" }, "je ${article.unit}", article.supplierName, article.sourceTitle).joinToString(", "))
                        }
                        if (article.id in picked) Icon(Icons.Filled.CheckCircle, "übernommen", tint = tones.success)
                    }
                    HorizontalDivider()
                }
            }
        }
    }, confirmButton = { TextButton(onClick = onDismiss) { Text("Fertig") } })
}

package de.estrichone.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.mutableStateMapOf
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
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.core.Dates
import de.estrichone.core.MaterialAccess
import de.estrichone.core.MaterialMerchants
import de.estrichone.core.MaterialOverview
import de.estrichone.core.MaterialOverviewFilter
import de.estrichone.core.MaterialOverviewLine
import de.estrichone.core.MaterialRequestStatus
import de.estrichone.core.ShoppingLine
import de.estrichone.core.decideMaterial
import de.estrichone.core.materialMerchants
import de.estrichone.core.materialOverview
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate

/**
 * Mehr › Materialanforderungen: angeforderte Positionen aller Baustellen wie am Desktop (Modul „Bestellungen“, Recht „Material sehen“), je
 * Baustelle ein Abschnitt, nächster Termin zuerst. Das Büro hakt Positionen direkt als „Bestellt“ an und trägt bei Bedarf den
 * Händler ein oder stellt „Aus Lager“ bereit; Antippen öffnet das Material der Baustelle.
 */
@Composable
fun MaterialOverviewScreen() {
    val session = LocalSession.current
    val nav = LocalNav.current
    var filter by rememberSaveable { mutableStateOf(MaterialOverviewFilter.Open) }
    var search by rememberSaveable { mutableStateOf("") }
    val state = rememberLoad(filter) { session.api.materialOverview(filter) }
    // Ein Wert für Ladezustand und Gruppen: sonst erscheint kurz „Keine Materialanforderungen“, obwohl Zeilen da sind.
    val load = state.value
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val manages = MaterialAccess.of(modules, permissions).canManage
    var busy by remember { mutableStateOf<String?>(null) }
    var merchants by remember { mutableStateOf(emptyList<String>()) }
    // Gerade eingetippte Händler und eben geänderte Positionen: Diese bleiben bis zum nächsten Laden stehen.
    val typed = remember { mutableStateMapOf<String, String>() }
    var touched by remember(filter) { mutableStateOf(emptySet<String>()) }
    LaunchedEffect(manages) {
        if (manages) runCatching { withContext(Dispatchers.IO) { session.api.materialMerchants() } }.onSuccess { merchants = it }
    }
    val show = { item: MaterialOverviewLine, status: MaterialRequestStatus, merchant: String? ->
        (state.value as? Load.Done)?.let { done ->
            state.value = Load.Done(done.value.map { if (it.line.id == item.line.id) it.copy(line = it.line.deciding(status, merchant)) else it })
        }
        touched = touched + item.line.id
    }
    val saveMerchants: suspend () -> Unit = {
        typed.toMap().forEach { (id, text) ->
            val name = text.trim()
            val item = (state.value as? Load.Done)?.value?.firstOrNull { it.line.id == id && it.line.status == MaterialRequestStatus.Ordered }
            if (item == null || name == item.line.orderedFrom.orEmpty()) typed -= id
            else runCatching { withContext(Dispatchers.IO) { session.api.decideMaterial(id, MaterialRequestStatus.Ordered, name) } }
                .onSuccess {
                    show(item, MaterialRequestStatus.Ordered, name.ifEmpty { null })
                    merchants = MaterialMerchants.remember(name, merchants)
                    if (typed[id] == text) typed -= id
                }
                .onFailure { model.message("Der Händler konnte nicht gespeichert werden. Bitte mit Verbindung erneut versuchen.") }
        }
    }
    val decide = { item: MaterialOverviewLine, status: MaterialRequestStatus ->
        busy = item.line.id
        scope.launch {
            runCatching { withContext(Dispatchers.IO) { session.api.decideMaterial(item.line.id, status) } }
                .onSuccess {
                    model.message(if (status == MaterialRequestStatus.Requested) "${item.line.description}: wieder offen" else "${item.line.description}: ${status.siteTitle}")
                    show(item, status, item.line.orderedFrom)
                }
                .onFailure { model.message("Der Stand konnte nicht gespeichert werden. Bitte mit Verbindung erneut versuchen.") }
            busy = null
        }
        Unit
    }
    val today = remember { LocalDate.now(Dates.zone) }
    val groups = MaterialOverview.groups((load as? Load.Done)?.value.orEmpty(), search)
    ScreenScaffold("Materialanforderungen") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable().testTag("materialOverview")) {
            item(key = "filter") {
                OutlinedTextField(search, { search = it }, label = { Text("Material, Baustelle, Person oder Händler", maxLines = 1, overflow = TextOverflow.Ellipsis) }, singleLine = true,
                    modifier = Modifier.fillMaxWidth())
                Row(Modifier.padding(top = 8.dp).horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    MaterialOverviewFilter.entries.forEach { choice -> FilterChip(filter == choice, { filter = choice }, label = { Text(choice.title) }) }
                }
            }
            if (load !is Load.Done || groups.isEmpty()) item(key = "state") {
                LoadView(load, onRetry = { state.value = Load.Loading }, screen = "Materialanforderungen") {
                    EmptyState(Icons.Outlined.Inventory2, if (search.isBlank()) "Keine Materialanforderungen" else "Nichts gefunden",
                        "In dieser Auswahl steht kein angefordertes Material.".takeIf { search.isBlank() })
                }
            }
            items(groups, key = { it.bauakteId }) { group ->
                Column {
                    SectionHeader(group.title)
                    group.address?.let { Secondary(it, Modifier.padding(start = 4.dp, bottom = 8.dp)) }
                    SectionCard {
                        group.lines.forEachIndexed { index, item ->
                            if (index > 0) RowDivider(16.dp)
                            OverviewRow(item, today, if (manages && item.line.orderId == null) { line ->
                                MaterialDecision(line.description, line.status, typed[line.id] ?: line.orderedFrom.orEmpty(), merchants, suggests = line.id in touched,
                                    enabled = busy == null, onMerchant = { typed[line.id] = it }, onDone = { scope.launch { saveMerchants() } }) { decide(item, it) }
                            } else null) {
                                scope.launch {
                                    saveMerchants()
                                    nav.push(Route.Material(group.bauakteId, focus = false))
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
private fun OverviewRow(item: MaterialOverviewLine, today: LocalDate, controls: (@Composable (ShoppingLine) -> Unit)?,
                        onClick: () -> Unit) {
    val line = remember(item) { ShoppingLine.of(item.line) }
    Row(Modifier.fillMaxWidth().heightIn(min = 60.dp).clickable(onClickLabel = "Materialbedarf öffnen", onClick = onClick)
        .padding(horizontal = 16.dp, vertical = 10.dp).testTag("materialOverviewRow"), verticalAlignment = Alignment.Top) {
        // Mit dem Kästchen „Bestellt“ in der Zeile wäre das Symbol doppelt.
        if (controls == null || (line.status != MaterialRequestStatus.Requested && !line.isOrdered)) {
            ShoppingStatusIcon(line, Modifier.size(24.dp).semantics { contentDescription = line.statusText })
            Spacer(Modifier.width(16.dp))
        }
        Column(Modifier.weight(1f)) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.Top) {
                Column(Modifier.weight(1f)) {
                    Text(line.description, style = MaterialTheme.typography.bodyLarge)
                    item.neededText(today)?.let {
                        Text(it, style = MaterialTheme.typography.bodyMedium, color = if (item.isOverdue(today)) tones.danger else tones.textSecondary)
                    }
                    val detail = item.detail(merchant = controls == null)
                    if (detail.isNotEmpty()) Text(detail, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
                }
                Text(line.quantityText, style = MaterialTheme.typography.titleSmall.copy(fontFeatureSettings = "tnum"), modifier = Modifier.padding(start = 12.dp))
            }
            controls?.invoke(line)
        }
    }
}

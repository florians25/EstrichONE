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
import androidx.compose.ui.unit.dp
import de.estrichone.core.Dates
import de.estrichone.core.MaterialAccess
import de.estrichone.core.MaterialOverview
import de.estrichone.core.MaterialOverviewFilter
import de.estrichone.core.MaterialOverviewLine
import de.estrichone.core.MaterialRequestStatus
import de.estrichone.core.ShoppingLine
import de.estrichone.core.decideMaterial
import de.estrichone.core.materialOverview
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate

/**
 * Mehr › Materialanforderungen: angeforderte Positionen aller Baustellen wie am Desktop (Modul „Bestellungen“, Recht „Material sehen“), je
 * Baustelle ein Abschnitt, nächster Termin zuerst. Das Büro erledigt Positionen direkt mit „Bestellt“ oder „Aus Lager“; Antippen öffnet das
 * Material der Baustelle.
 */
@Composable
fun MaterialOverviewScreen() {
    val session = LocalSession.current
    val nav = LocalNav.current
    var filter by rememberSaveable { mutableStateOf(MaterialOverviewFilter.Open) }
    var search by rememberSaveable { mutableStateOf("") }
    val state = rememberLoad(filter) { session.api.materialOverview(filter) }
    val load by state
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val manages = MaterialAccess.of(modules, permissions).canManage
    var busy by remember { mutableStateOf<String?>(null) }
    val decide = { item: MaterialOverviewLine, status: MaterialRequestStatus ->
        busy = item.line.id
        scope.launch {
            runCatching { withContext(Dispatchers.IO) { session.api.decideMaterial(item.line.id, status) } }
                .onSuccess {
                    model.message(if (status == MaterialRequestStatus.Requested) "${item.line.description}: wieder offen" else "${item.line.description}: ${status.siteTitle}")
                    runCatching { withContext(Dispatchers.IO) { session.api.materialOverview(filter) } }.onSuccess { state.value = Load.Done(it) }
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
                OutlinedTextField(search, { search = it }, label = { Text("Material, Baustelle oder Person suchen") }, singleLine = true,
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
                            OverviewRow(item, today, busy == null, decide.takeIf { manages && item.line.orderId == null }) {
                                nav.push(Route.Material(group.bauakteId, focus = false))
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun OverviewRow(item: MaterialOverviewLine, today: LocalDate, enabled: Boolean, onDecide: ((MaterialOverviewLine, MaterialRequestStatus) -> Unit)?,
                        onClick: () -> Unit) {
    val line = remember(item) { ShoppingLine.of(item.line) }
    Row(Modifier.fillMaxWidth().heightIn(min = 60.dp).clickable(onClickLabel = "Materialbedarf öffnen", onClick = onClick)
        .padding(horizontal = 16.dp, vertical = 10.dp).testTag("materialOverviewRow"), verticalAlignment = Alignment.CenterVertically) {
        // Offen mit „Bestellt“ und „Aus Lager“ in der Zeile: Das Symbol wäre doppelt.
        if (onDecide == null || line.status != MaterialRequestStatus.Requested) {
            ShoppingStatusIcon(line, Modifier.size(24.dp).semantics { contentDescription = line.statusText })
            Spacer(Modifier.width(16.dp))
        }
        Column(Modifier.weight(1f)) {
            Text(line.description, style = MaterialTheme.typography.bodyLarge)
            item.neededText(today)?.let {
                Text(it, style = MaterialTheme.typography.bodyMedium, color = if (item.isOverdue(today)) tones.danger else tones.textSecondary)
            }
            if (item.detail.isNotEmpty()) Text(item.detail, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
            if (onDecide != null) MaterialDecision(line.status, enabled) { onDecide(item, it) }
        }
        Text(line.quantityText, style = MaterialTheme.typography.titleSmall.copy(fontFeatureSettings = "tnum"), modifier = Modifier.padding(start = 12.dp))
    }
}

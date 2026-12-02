package de.estrichone.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.outlined.Circle
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Lock
import androidx.compose.material.icons.outlined.ShoppingCart
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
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
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.AppModules
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteStatus
import de.estrichone.core.MaterialRequestStatus
import de.estrichone.core.OrderArticle
import de.estrichone.core.OrderCatalog
import de.estrichone.core.ShoppingLine
import de.estrichone.core.ShoppingListRecorder
import de.estrichone.core.SyncOutcome
import de.estrichone.core.materialListPdf
import de.estrichone.core.materialRequests
import de.estrichone.core.orderCatalog
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Screenshot-Modus: Einkaufsliste mit typischen Zeilen (wie iOS). */
object ShoppingPreset {
    var filled: Boolean = false
}

/**
 * Einkaufsliste der Bauakte: Zeilen schnell hinzufügen (Freitext, Eingabe übernimmt, oder Artikel suchen), Mengen mit Plus und Minus,
 * abhaken (Auf Lager, Bestellt, Erhalten, Erledigt), Bemerkung je Zeile, entfernen. Offline über die Outbox; Lager oder Bestellung entscheidet
 * das Büro, Zeilen in einer Bestellung ändert nur das Büro. Materialliste als PDF zum Teilen.
 */
@Composable
fun ShoppingListSection(session: de.estrichone.android.Session, b: Bauakte) {
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val canRequest = ("materials.request" in permissions || "materials.manage" in permissions) && b.status != BauakteStatus.Cancelled
    val canManage = "materials.manage" in permissions
    if (!modules.isOn(AppModules.ORDERS) || !(canRequest || "materials.read" in permissions)) return
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val recorder = remember { ShoppingListRecorder(session.store) }
    var catalog by remember { mutableStateOf(recorder.cachedCatalog()) }
    var revision by remember { mutableStateOf(0) }
    val server = rememberRefreshable("material-requests/${b.id}") {
        session.api.materialRequests(b.id).also { recorder.remember(it, b.id) }
    }
    val lines by session.local(b.id, revision, server.value) { recorder.lines(b.id, server.value) }
    var text by remember { mutableStateOf("") }
    var searching by remember { mutableStateOf(false) }
    var editing by remember { mutableStateOf<ShoppingLine?>(null) }

    LaunchedEffect(canRequest) {
        if (canRequest) runCatching { withContext(Dispatchers.IO) { session.api.orderCatalog() } }.getOrNull()?.let {
            recorder.rememberCatalog(it)
            catalog = it
        }
        if (ShoppingPreset.filled && lines.isEmpty()) {
            listOf(ShoppingLine(description = "Kantenschutz", quantity = 4.0), ShoppingLine(description = "Estrichzusatz", quantity = 2.0, unit = "Eimer"))
                .forEach { recorder.save(it, b.id) }
            revision++
        }
    }

    fun save(line: ShoppingLine) {
        runCatching { recorder.save(line, b.id) }.onFailure { model.message(it.message ?: "Die Zeile konnte nicht gespeichert werden.") }
        session.synchronizeNow()
        revision++
    }

    fun add(article: OrderArticle?) {
        if (article == null && text.isBlank()) return
        save(ShoppingLine.of(article, text))
        text = ""
    }

    SectionHeader("Materialbedarf")
    SectionCard(Modifier.testTag("shoppingList")) {
        if (canRequest) {
            Row(Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                OutlinedTextField(text, { text = it.take(300) }, placeholder = { Text("Material hinzufügen") }, singleLine = true,
                    keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done), keyboardActions = KeyboardActions(onDone = { add(null) }),
                    modifier = Modifier.weight(1f).testTag("shoppingAdd"))
                IconButton(onClick = { searching = true }, enabled = catalog != null, modifier = Modifier.size(48.dp)) { Icon(Icons.Filled.Search, "Artikel suchen") }
                IconButton(onClick = { add(null) }, enabled = text.isNotBlank(), modifier = Modifier.size(48.dp)) { Icon(Icons.Filled.Add, "Hinzufügen") }
            }
        }
        lines.sortedWith(compareBy({ it.sortRank }, { it.description })).forEach { line ->
            RowDivider(16.dp)
            ShoppingRow(line, editable = canRequest && (!line.locked || canManage), onChange = ::save, onEdit = { editing = line }, onDelete = {
                runCatching { recorder.delete(line.id) }
                session.synchronizeNow()
                revision++
                model.message("${line.description} von der Liste entfernt.")
            })
        }
        if (lines.isEmpty()) {
            if (canRequest) RowDivider(16.dp)
            Secondary("Noch nichts auf der Liste. Tragen Sie oben ein, was auf der Baustelle gebraucht wird.", Modifier.padding(16.dp))
        } else {
            RowDivider(16.dp)
            RowItem("Materialliste (PDF)", icon = Icons.Outlined.Description, onClick = {
                scope.launch {
                    // Zuerst die eben erfassten Zeilen übertragen (Ausgang), sonst fehlen sie in der Materialliste vom Server.
                    val outcome = runCatching { session.synchronize() }.getOrNull()
                    val pdf = runCatching { withContext(Dispatchers.IO) { session.api.materialListPdf(b.id) } }.getOrNull()
                    if (pdf != null) {
                        Links.open(context, pdf, "Materialliste ${b.numberText} ${b.title}.pdf", "application/pdf")
                        if (outcome != SyncOutcome.Completed) model.message("Noch nicht übertragene Zeilen fehlen in der Materialliste. Bitte mit Verbindung erneut öffnen.")
                    } else model.message("Die Materialliste gibt es nur mit Verbindung zum Server.")
                }
            }, modifier = Modifier.testTag("materialListButton"))
        }
    }
    if (canRequest) Secondary("Lager oder Bestellung entscheidet das Büro. Zeilen in einer Bestellung ändert nur noch das Büro.", Modifier.padding(horizontal = 4.dp, vertical = 6.dp))
    if (searching) {
        val current = catalog
        if (current != null) ArticleSearchDialog(current, onPick = { add(it) }) { searching = false }
    }
    editing?.let { line -> ShoppingLineDialog(line, onSave = { save(it); editing = null }) { editing = null } }
}

/** Zeile: Häkchen mit Stand-Auswahl, Material, Menge mit Plus und Minus (große Tippflächen), Antippen öffnet die Bearbeitung. */
@Composable
private fun ShoppingRow(line: ShoppingLine, editable: Boolean, onChange: (ShoppingLine) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit) {
    var menu by remember { mutableStateOf(false) }
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).padding(horizontal = 8.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Box {
            IconButton(onClick = { menu = true }, enabled = editable, modifier = Modifier.size(48.dp)) {
                Icon(if (line.isChecked) Icons.Filled.CheckCircle else if (line.status == MaterialRequestStatus.Ordered) Icons.Outlined.ShoppingCart else Icons.Outlined.Circle,
                    "Stand ${line.statusText}, ändern", tint = if (line.isChecked) tones.success else if (line.status == MaterialRequestStatus.Ordered) tones.warning
                    else MaterialTheme.colorScheme.onSurfaceVariant)
            }
            DropdownMenu(menu, { menu = false }) {
                listOf(MaterialRequestStatus.Requested, MaterialRequestStatus.FromStock, MaterialRequestStatus.Ordered, MaterialRequestStatus.Delivered,
                    MaterialRequestStatus.Done).forEach { status ->
                    DropdownMenuItem(text = { Text(line.copy(status = status).statusText) }, onClick = { menu = false; onChange(line.copy(status = status)) },
                        leadingIcon = if (status == line.status) ({ Icon(Icons.Filled.CheckCircle, null) }) else null, modifier = Modifier.heightIn(min = 48.dp))
                }
                if (!line.locked) {
                    HorizontalDivider()
                    DropdownMenuItem(text = { Text("Entfernen", color = tones.danger) }, leadingIcon = { Icon(Icons.Filled.Delete, null) },
                        onClick = { menu = false; onDelete() })
                }
            }
        }
        Column(Modifier.weight(1f).clickable(enabled = editable, onClick = onEdit).padding(vertical = 6.dp)) {
            Text(line.description, style = MaterialTheme.typography.bodyLarge, textDecoration = if (line.isChecked) TextDecoration.LineThrough else null)
            Secondary(listOfNotNull(line.statusText, line.articleNumber?.let { "Art.-Nr. $it" }, line.notes.ifBlank { null },
                if (line.pending) "wird übertragen" else null).joinToString(", "), maxLines = 2)
            if (line.locked && line.orderNumber != null) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Icon(Icons.Outlined.Lock, null, Modifier.size(14.dp), tint = MaterialTheme.colorScheme.onSurfaceVariant)
                    Secondary(" In Bestellung ${line.orderNumber}. Änderungen nur durch das Büro.")
                }
            }
        }
        IconButton(onClick = { onChange(line.step(-1.0)) }, enabled = editable && line.quantity > 1, modifier = Modifier.size(48.dp)) {
            Icon(Icons.Filled.Remove, "Weniger ${line.description}")
        }
        Text("${ShoppingLine.text(line.quantity)} ${line.unit}", style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold,
            modifier = Modifier.widthIn(min = 56.dp).testTag("shoppingQuantity"))
        IconButton(onClick = { onChange(line.step(1.0)) }, enabled = editable, modifier = Modifier.size(48.dp)) {
            Icon(Icons.Filled.Add, "Mehr ${line.description}")
        }
    }
}

/** Zeile bearbeiten: Material, Menge, Einheit, Bemerkung. */
@Composable
private fun ShoppingLineDialog(line: ShoppingLine, onSave: (ShoppingLine) -> Unit, onDismiss: () -> Unit) {
    var description by remember { mutableStateOf(line.description) }
    var quantity by remember { mutableStateOf(ShoppingLine.text(line.quantity)) }
    var unit by remember { mutableStateOf(line.unit) }
    var notes by remember { mutableStateOf(line.notes) }
    AlertDialog(onDismissRequest = onDismiss, title = { Text("Zeile bearbeiten") }, text = {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(description, { description = it.take(300) }, label = { Text("Material") }, singleLine = true, modifier = Modifier.fillMaxWidth())
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                OutlinedTextField(quantity, { quantity = it.take(10) }, label = { Text("Menge") }, singleLine = true,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal), modifier = Modifier.weight(1f))
                OutlinedTextField(unit, { unit = it.take(20) }, label = { Text("Einheit") }, singleLine = true, modifier = Modifier.weight(1f))
            }
            OutlinedTextField(notes, { notes = it.take(500) }, label = { Text("Bemerkung") }, modifier = Modifier.fillMaxWidth())
        }
    }, confirmButton = {
        TextButton(onClick = {
            onSave(line.copy(description = description.trim().ifEmpty { line.description },
                quantity = de.estrichone.core.FuelReceiptDraft.number(quantity)?.takeIf { it > 0 } ?: line.quantity, unit = unit.trim().ifEmpty { "Stk" }, notes = notes))
        }) { Text("Speichern") }
    }, dismissButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } })
}

/** Artikelsuche nach Bezeichnung, Artikelnummer oder Lieferant; Antippen setzt den Artikel auf die Liste. */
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
                        if (article.id in picked) Icon(Icons.Filled.CheckCircle, "auf der Liste", tint = tones.success)
                    }
                    HorizontalDivider()
                }
            }
        }
    }, confirmButton = { TextButton(onClick = onDismiss) { Text("Fertig") } })
}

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
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.Spacer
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
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.Lock
import androidx.compose.material.icons.outlined.ShoppingCart
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MenuAnchorType
import androidx.compose.material3.ExposedDropdownMenuBox
import androidx.compose.material3.ExposedDropdownMenuDefaults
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
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteStatus
import de.estrichone.core.MaterialAccess
import de.estrichone.core.ShoppingDraft
import de.estrichone.core.ShoppingOverview
import de.estrichone.core.MaterialRequestStatus
import de.estrichone.core.OrderArticle
import de.estrichone.core.OrderCatalog
import de.estrichone.core.ShoppingLine
import de.estrichone.core.ShoppingListRecorder
import de.estrichone.android.AppModel
import de.estrichone.core.SyncOutcome
import de.estrichone.core.materialListPdf
import de.estrichone.core.materialRequests
import de.estrichone.core.orderCatalog
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Screenshot-Modus: Materialbedarf mit typischen Zeilen (wie iOS). */
object ShoppingPreset {
    var filled: Boolean = false
}

/** Materialbedarf einer Bauakte (gemeinsam für den Abschnitt der Bauakte und die Vollbild-Ansicht): Zeilen, Artikel, Speichern. */
private class ShoppingList(val session: de.estrichone.android.Session, val bauakteId: String) {
    val recorder = ShoppingListRecorder(session.store)
    var catalog by mutableStateOf(recorder.cachedCatalog())
    var revision by mutableStateOf(0)

    /** Speichert offline (Outbox) und stößt die Übertragung an; `false` bei ungültiger Zeile. */
    fun save(line: ShoppingLine, model: AppModel): Boolean {
        val ok = runCatching { recorder.save(line, bauakteId) }.onFailure { model.message(it.message ?: "Die Zeile konnte nicht gespeichert werden.") }.isSuccess
        session.synchronizeNow()
        revision++
        return ok
    }

    fun delete(line: ShoppingLine, model: AppModel) {
        runCatching { recorder.delete(line.id) }
        session.synchronizeNow()
        revision++
        model.message("${line.description} von der Liste entfernt.")
    }
}

/** Zeilen vom Server (zwischengespeichert) mit den noch nicht übertragenen Änderungen darüber; lädt die Artikel, wenn angefordert werden darf. */
@Composable
private fun rememberShoppingList(session: de.estrichone.android.Session, b: Bauakte, access: MaterialAccess): Pair<ShoppingList, List<ShoppingLine>> {
    val list = remember(b.id) { ShoppingList(session, b.id) }
    val server = rememberRefreshable("material-requests/${b.id}") {
        session.api.materialRequests(b.id).also { list.recorder.remember(it, b.id) }
    }
    val lines by session.local(b.id, list.revision, server.value) { list.recorder.lines(b.id, server.value) }
    LaunchedEffect(b.id, access.canRequest) {
        if (access.canRequest) runCatching { withContext(Dispatchers.IO) { session.api.orderCatalog() } }.getOrNull()?.let {
            list.recorder.rememberCatalog(it)
            list.catalog = it
        }
        if (ShoppingPreset.filled && list.recorder.lines(b.id).isEmpty()) {
            listOf(ShoppingLine(description = "Kantenschutz", quantity = 4.0), ShoppingLine(description = "Estrichzusatz", quantity = 2.0, unit = "Eimer"),
                ShoppingLine(description = "PE-Folie", quantity = 2.0, unit = "Rolle", status = MaterialRequestStatus.FromStock))
                .forEach { list.recorder.save(it, b.id) }
            list.revision++
        }
    }
    return list to lines
}

@Composable
private fun materialAccess(session: de.estrichone.android.Session, b: Bauakte): MaterialAccess {
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    return MaterialAccess.of(modules, permissions, cancelled = b.status == BauakteStatus.Cancelled)
}

/**
 * Materialbedarf in der Bauakte, kompakt: Stand, die offenen Zeilen und „Material anfordern“ bzw. „Alle anzeigen“ (Vollbild-Ansicht
 * [MaterialScreen]). Nur mit Modul „Bestellungen“ und Recht; mit Leserecht allein nur zum Ansehen.
 */
@Composable
fun ShoppingListSection(session: de.estrichone.android.Session, b: Bauakte) {
    val access = materialAccess(session, b)
    if (!access.canSee) return
    val nav = LocalNav.current
    val (_, lines) = rememberShoppingList(session, b, access.copy(canRequest = false))
    val open = ShoppingOverview.open(lines)
    val openScreen = { nav.push(Route.Material(b.id)) }
    SectionHeader("Materialbedarf", action = if (lines.isEmpty()) null else "Alle anzeigen", onAction = openScreen)
    SectionCard(Modifier.testTag("shoppingList")) {
        RowItem(if (access.offersRequest) "Material anfordern" else "Materialbedarf ansehen", icon = Icons.Outlined.Inventory2,
            subtitle = ShoppingOverview.summary(lines), showChevron = true, onClick = openScreen, modifier = Modifier.testTag("materialRequestOpen"))
        open.take(3).forEach { line ->
            RowDivider(16.dp)
            Row(Modifier.fillMaxWidth().clickable(onClick = openScreen).padding(horizontal = Space.l, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(line.description, style = MaterialTheme.typography.bodyLarge, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Secondary(listOfNotNull(line.statusText, if (line.pending) "wird übertragen" else null).joinToString(", "), maxLines = 1)
                }
                Text("${ShoppingLine.text(line.quantity)} ${line.unit}", style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            }
        }
        if (open.size > 3) {
            RowDivider(16.dp)
            RowItem("Alle anzeigen (${lines.size})", titleColor = MaterialTheme.colorScheme.primary, onClick = openScreen)
        }
    }
}

/**
 * Vollbild-Ansicht „Materialbedarf“ einer Bauakte (aus „Erfassen“, „Heute“ und der Bauakte): oben die Eingabe, sofort bereit
 * (Material frei oder Artikelsuche, Menge mit Plus und Minus, Einheit, Hinzufügen), darunter alle Zeilen mit Stand. Zeilen
 * abhaken (Auf Lager, Bestellt, Erhalten, Erledigt), Bemerkung je Zeile, entfernen. Offline über die Outbox; Lager oder Bestellung
 * entscheidet das Büro, Zeilen in einer Bestellung ändert nur das Büro. Materialliste als PDF zum Teilen. Mit Leserecht allein ohne Eingabe.
 */
@Composable
fun MaterialScreen(bauakteId: String) {
    val session = LocalSession.current
    val bauakte by session.local(bauakteId) { session.service.bauakte(bauakteId) }
    val b = bauakte
    if (b == null) {
        ScreenScaffold("Materialbedarf") { padding ->
            Secondary("Die Bauakte ist auf diesem Gerät nicht verfügbar.", Modifier.padding(padding.content()))
        }
        return
    }
    val access = materialAccess(session, b)
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val (list, lines) = rememberShoppingList(session, b, access)
    var editing by remember { mutableStateOf<ShoppingLine?>(null) }
    ScreenScaffold("Materialbedarf", subtitle = "${b.numberText} ${b.title}") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable().testTag("materialScreen")) {
            if (!access.canSee) {
                item { Secondary("Für den Materialbedarf fehlt Ihnen die Berechtigung. Bitte wenden Sie sich an das Büro.", Modifier.padding(8.dp)) }
                return@LazyColumn
            }
            if (access.canRequest) item(key = "entry") { ShoppingEntry(list) { line -> list.save(line, model) } }
            item(key = "lines") {
                SectionHeader(if (lines.isEmpty()) "Angefordert" else "Angefordert (${lines.size})")
                SectionCard(Modifier.testTag("shoppingList")) {
                    if (lines.isEmpty()) {
                        Secondary(if (access.canRequest) "Noch nichts angefordert. Tragen Sie oben ein, was auf der Baustelle gebraucht wird."
                            else "Noch nichts angefordert.", Modifier.padding(16.dp))
                    }
                    lines.sortedWith(compareBy({ it.sortRank }, { it.description })).forEachIndexed { index, line ->
                        if (index > 0) RowDivider(16.dp)
                        ShoppingRow(line, editable = access.canRequest && (!line.locked || access.canManage), onChange = { list.save(it, model) },
                            onEdit = { editing = line }, onDelete = { list.delete(line, model) })
                    }
                    if (lines.isNotEmpty()) {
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
                Secondary(if (access.canRequest) "Wird auf dem Gerät gespeichert und übertragen, sobald eine Verbindung besteht. Lager oder Bestellung " +
                    "entscheidet das Büro. Zeilen in einer Bestellung ändert nur noch das Büro." else "Nur Ansicht. Anfordern dürfen Sie in dieser Bauakte nicht.",
                    Modifier.padding(horizontal = 4.dp, vertical = 6.dp))
            }
        }
    }
    editing?.let { line -> ShoppingLineDialog(line, onSave = { list.save(it, model); editing = null }) { editing = null } }
}

/** Eingabe „Material anfordern“: Feld sofort fokussiert, Artikelsuche, Menge mit Plus und Minus, Einheit, Hinzufügen. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun ShoppingEntry(list: ShoppingList, add: (ShoppingLine) -> Boolean) {
    var draft by remember { mutableStateOf(ShoppingDraft()) }
    var quantityText by remember { mutableStateOf(ShoppingLine.text(draft.quantity)) }
    var searching by remember { mutableStateOf(false) }
    var units by remember { mutableStateOf(false) }
    val focus = remember { FocusRequester() }
    LaunchedEffect(Unit) { runCatching { focus.requestFocus() } }
    fun update(next: ShoppingDraft) {
        draft = next
        quantityText = ShoppingLine.text(next.quantity)
    }
    fun submit() {
        val line = draft.line() ?: return
        if (add(line)) update(draft.cleared())
        runCatching { focus.requestFocus() }
    }
    SectionHeader("Material anfordern")
    SectionCard(padding = androidx.compose.foundation.layout.PaddingValues(horizontal = Space.l, vertical = 12.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(draft.text, { draft = draft.typed(it) }, label = { Text("Material") }, singleLine = true,
                placeholder = { Text("z. B. Randdämmstreifen") },
                keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done), keyboardActions = KeyboardActions(onDone = { submit() }),
                modifier = Modifier.weight(1f).focusRequester(focus).testTag("shoppingAdd"))
            IconButton(onClick = { searching = true }, enabled = list.catalog != null, modifier = Modifier.size(48.dp).testTag("shoppingSearch")) {
                Icon(Icons.Filled.Search, "Artikel suchen")
            }
        }
        Row(Modifier.padding(top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            IconButton(onClick = { update(draft.step(-1.0)) }, enabled = draft.quantity > 1, modifier = Modifier.size(48.dp)) { Icon(Icons.Filled.Remove, "Weniger") }
            OutlinedTextField(quantityText, { quantityText = it.take(10); draft = draft.withQuantity(it) }, label = { Text("Menge") }, singleLine = true,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal), modifier = Modifier.width(96.dp).testTag("shoppingQuantityInput"))
            IconButton(onClick = { update(draft.step(1.0)) }, modifier = Modifier.size(48.dp)) { Icon(Icons.Filled.Add, "Mehr") }
            Spacer(Modifier.width(8.dp))
            ExposedDropdownMenuBox(units, { units = it }, Modifier.weight(1f)) {
                OutlinedTextField(draft.unit, { draft = draft.withUnit(it) }, label = { Text("Einheit") }, singleLine = true,
                    trailingIcon = { ExposedDropdownMenuDefaults.TrailingIcon(units) },
                    modifier = Modifier.menuAnchor(MenuAnchorType.PrimaryEditable).fillMaxWidth())
                ExposedDropdownMenu(units, { units = false }) {
                    ShoppingDraft.UNITS.forEach { unit ->
                        DropdownMenuItem(text = { Text(unit) }, onClick = { draft = draft.withUnit(unit); units = false })
                    }
                }
            }
        }
        Button(onClick = { submit() }, enabled = draft.canAdd, modifier = Modifier.fillMaxWidth().padding(top = 12.dp).heightIn(min = 48.dp).testTag("shoppingAddButton")) {
            Icon(Icons.Filled.Add, null)
            Spacer(Modifier.width(8.dp))
            Text("Hinzufügen")
        }
    }
    if (searching) {
        list.catalog?.let { catalog -> ArticleSearchDialog(catalog, onPick = { update(draft.picked(it)); searching = false }) { searching = false } }
    }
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

/** Artikelsuche nach Bezeichnung, Artikelnummer oder Lieferant; Antippen übernimmt den Artikel in die Eingabe. */
@Composable
private fun ArticleSearchDialog(catalog: OrderCatalog, onPick: (OrderArticle) -> Unit, onDismiss: () -> Unit) {
    var text by remember { mutableStateOf("") }
    AlertDialog(onDismissRequest = onDismiss, title = { Text("Artikel suchen") }, text = {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(text, { text = it }, label = { Text("Bezeichnung, Artikelnummer, Lieferant") }, singleLine = true,
                leadingIcon = { Icon(Icons.Filled.Search, null) }, modifier = Modifier.fillMaxWidth())
            val found = catalog.search(text)
            if (found.isEmpty()) Secondary("Keine Artikel gefunden.")
            LazyColumn(Modifier.heightIn(max = 380.dp)) {
                items(found, key = { it.id }) { article ->
                    Row(Modifier.fillMaxWidth().heightIn(min = 52.dp).clickable { onPick(article) }.padding(vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(article.name, style = MaterialTheme.typography.bodyLarge)
                            Secondary(listOfNotNull(article.articleNumber?.let { "Art.-Nr. $it" }, "je ${article.unit}", article.supplierName, article.sourceTitle).joinToString(", "))
                        }
                    }
                    HorizontalDivider()
                }
            }
        }
    }, confirmButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } })
}

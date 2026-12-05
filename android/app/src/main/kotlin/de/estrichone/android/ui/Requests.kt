package de.estrichone.android.ui

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.Undo
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.outlined.Cancel
import androidx.compose.material.icons.outlined.Circle
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Edit
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.Lock
import androidx.compose.material.icons.outlined.ShoppingCart
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SwipeToDismissBox
import androidx.compose.material3.SwipeToDismissBoxValue
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberSwipeToDismissBoxState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.android.AppModel
import de.estrichone.android.support.Links
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteStatus
import de.estrichone.core.MaterialAccess
import de.estrichone.core.MaterialRequestStatus
import de.estrichone.core.OrderArticle
import de.estrichone.core.OrderCatalog
import de.estrichone.core.ShoppingDraft
import de.estrichone.core.ShoppingGroup
import de.estrichone.core.ShoppingLine
import de.estrichone.core.ShoppingListRecorder
import de.estrichone.core.ShoppingOverview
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
 * [MaterialScreen]; „Alle anzeigen“ ohne Tastatur). Nur mit Modul „Bestellungen“ und Recht; mit Leserecht allein nur zum Ansehen.
 */
@Composable
fun ShoppingListSection(session: de.estrichone.android.Session, b: Bauakte) {
    val access = materialAccess(session, b)
    if (!access.canSee) return
    val nav = LocalNav.current
    val (_, lines) = rememberShoppingList(session, b, access.copy(canRequest = false))
    val open = ShoppingOverview.open(lines)
    val showAll = { nav.push(Route.Material(b.id, focus = false)) }
    SectionHeader("Materialbedarf", action = if (lines.isEmpty()) null else "Alle anzeigen", onAction = showAll)
    SectionCard(Modifier.testTag("shoppingList")) {
        RowItem(if (access.offersRequest) "Material anfordern" else "Materialbedarf ansehen", icon = Icons.Outlined.Inventory2,
            subtitle = ShoppingOverview.summary(lines), showChevron = true, titleColor = MaterialTheme.colorScheme.primary,
            onClick = if (access.offersRequest) ({ nav.push(Route.Material(b.id)) }) else showAll, modifier = Modifier.testTag("materialRequestOpen"))
        open.take(3).forEach { line ->
            RowDivider(52.dp)
            Row(Modifier.fillMaxWidth().heightIn(min = 48.dp).clickable(onClick = showAll).padding(horizontal = Space.l, vertical = 8.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.width(36.dp), contentAlignment = Alignment.CenterStart) { ShoppingStatusIcon(line, Modifier.size(20.dp)) }
                Text(line.description, style = MaterialTheme.typography.bodyLarge, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                Text(line.quantityText, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.padding(start = 8.dp))
            }
        }
    }
}

/**
 * Vollbild-Ansicht „Materialbedarf“ einer Bauakte (aus „Erfassen“, „Heute“ und der Bauakte), aufgebaut wie eine Einkaufsliste: oben
 * eine kompakte Eingabezeile (Material frei oder Artikelsuche, Menge mit Plus und Minus, Einheit als Menü, Hinzufügen oder Eingabetaste),
 * darunter die Zeilen gruppiert nach Stand. Kreis antippen oder nach rechts wischen hakt ab, nach links wischen entfernt, Antippen
 * öffnet die Bearbeitung, langes Drücken bietet jeden Stand. Die Tastatur öffnet sich nur mit [focus] („Material anfordern“). Offline
 * über die Outbox; Lager oder Bestellung entscheidet das Büro, Zeilen in einer Bestellung ändert nur das Büro. Materialliste als PDF
 * zum Teilen. Mit Leserecht allein ohne Eingabe.
 */
@Composable
fun MaterialScreen(bauakteId: String, focus: Boolean = true) {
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
    var loadingPdf by remember { mutableStateOf(false) }
    val sections = ShoppingOverview.sections(lines)
    ScreenScaffold("Materialbedarf", subtitle = "${b.numberText} ${b.title}", actions = {
        if (lines.isNotEmpty()) IconButton(onClick = {
            scope.launch {
                loadingPdf = true
                // Zuerst die eben erfassten Zeilen übertragen (Ausgang), sonst fehlen sie in der Materialliste vom Server.
                val outcome = runCatching { session.synchronize() }.getOrNull()
                val pdf = runCatching { withContext(Dispatchers.IO) { session.api.materialListPdf(b.id) } }.getOrNull()
                loadingPdf = false
                if (pdf != null) {
                    Links.open(context, pdf, "Materialliste ${b.numberText} ${b.title}.pdf", "application/pdf")
                    if (outcome != SyncOutcome.Completed) model.message("Noch nicht übertragene Zeilen fehlen in der Materialliste. Bitte mit Verbindung erneut öffnen.")
                } else model.message("Die Materialliste gibt es nur mit Verbindung zum Server.")
            }
        }, enabled = !loadingPdf, modifier = Modifier.testTag("materialListButton")) { Icon(Icons.Outlined.Description, "Materialliste (PDF)") }
    }) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable().imePadding().testTag("materialScreen")) {
            if (!access.canSee) {
                item { Secondary("Für den Materialbedarf fehlt Ihnen die Berechtigung. Bitte wenden Sie sich an das Büro.", Modifier.padding(8.dp)) }
                return@LazyColumn
            }
            if (access.canRequest) item(key = "entry") { ShoppingEntry(list, focus) { line -> list.save(line, model) } }
            if (lines.isEmpty()) item(key = "empty") {
                Column(Modifier.fillMaxWidth().padding(horizontal = 24.dp, vertical = 32.dp).testTag("shoppingList"), horizontalAlignment = Alignment.CenterHorizontally) {
                    Icon(Icons.Outlined.ShoppingCart, null, tint = tones.textTertiary, modifier = Modifier.size(28.dp))
                    Text("Noch nichts angefordert", style = MaterialTheme.typography.titleSmall, modifier = Modifier.padding(top = 8.dp))
                    if (access.canRequest) Secondary("Tragen Sie oben ein, was auf der Baustelle gebraucht wird.", Modifier.padding(top = 2.dp))
                }
            }
            sections.forEach { section ->
                item(key = "header-${section.group}") { SectionHeader(section.title) }
                item(key = "group-${section.group}") {
                    SectionCard(if (section == sections.first()) Modifier.testTag("shoppingList") else Modifier) {
                        section.lines.forEachIndexed { index, line ->
                            if (index > 0) RowDivider(56.dp)
                            val editable = access.canRequest && (!line.locked || access.canManage)
                            key(line.id) {
                                ShoppingRow(line, editable = editable, deletable = access.canRequest && !line.locked,
                                    onChange = { list.save(it, model) }, onEdit = { editing = line }, onDelete = { list.delete(line, model) })
                            }
                        }
                    }
                }
            }
            if (lines.isNotEmpty()) item(key = "hint") {
                Secondary(if (access.canRequest) "Lager oder Bestellung entscheidet das Büro." else "Nur Ansicht. Anfordern dürfen Sie in dieser Bauakte nicht.",
                    Modifier.padding(horizontal = 4.dp, vertical = 8.dp))
            }
        }
    }
    editing?.let { line -> ShoppingLineDialog(line, onSave = { list.save(it, model); editing = null }) { editing = null } }
}

/** Eingabezeile: Material (frei oder Suche), darunter Menge, Einheit und Hinzufügen in einer Zeile. */
@Composable
private fun ShoppingEntry(list: ShoppingList, autoFocus: Boolean, add: (ShoppingLine) -> Boolean) {
    var draft by remember { mutableStateOf(ShoppingDraft()) }
    var quantityText by remember { mutableStateOf(ShoppingLine.text(draft.quantity)) }
    var searching by remember { mutableStateOf(false) }
    var units by remember { mutableStateOf(false) }
    val focus = remember { FocusRequester() }
    LaunchedEffect(Unit) { if (autoFocus) runCatching { focus.requestFocus() } }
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
    SectionCard {
        Row(Modifier.padding(start = Space.l, end = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            BasicTextField(draft.text, { draft = draft.typed(it) }, singleLine = true,
                textStyle = MaterialTheme.typography.bodyLarge.copy(color = MaterialTheme.colorScheme.onSurface),
                cursorBrush = SolidColor(MaterialTheme.colorScheme.primary),
                keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done, capitalization = KeyboardCapitalization.Sentences),
                keyboardActions = KeyboardActions(onDone = { submit() }),
                modifier = Modifier.weight(1f).heightIn(min = 52.dp).focusRequester(focus).testTag("shoppingAdd"),
                decorationBox = { inner ->
                    Box(Modifier.heightIn(min = 52.dp), contentAlignment = Alignment.CenterStart) {
                        if (draft.text.isEmpty()) Text("Material hinzufügen", style = MaterialTheme.typography.bodyLarge, color = tones.textTertiary)
                        inner()
                    }
                })
            if (list.catalog != null) IconButton(onClick = { searching = true }, modifier = Modifier.testTag("shoppingSearch")) {
                Icon(Icons.Filled.Search, "Artikel suchen", tint = MaterialTheme.colorScheme.primary)
            }
        }
        RowDivider(16.dp)
        Row(Modifier.fillMaxWidth().padding(start = 8.dp, end = Space.l, top = 4.dp, bottom = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            Row(Modifier.clip(RoundedCornerShape(50)).background(tones.fill), verticalAlignment = Alignment.CenterVertically) {
                IconButton(onClick = { update(draft.step(-1.0)) }, enabled = draft.quantity > 1) { Icon(Icons.Filled.Remove, "Weniger", Modifier.size(20.dp)) }
                BasicTextField(quantityText, { quantityText = it.take(8); draft = draft.withQuantity(it) }, singleLine = true,
                    textStyle = MaterialTheme.typography.bodyLarge.copy(color = MaterialTheme.colorScheme.onSurface, fontWeight = FontWeight.SemiBold,
                        textAlign = androidx.compose.ui.text.style.TextAlign.Center),
                    cursorBrush = SolidColor(MaterialTheme.colorScheme.primary),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                    modifier = Modifier.width(44.dp).testTag("shoppingQuantityInput"))
                IconButton(onClick = { update(draft.step(1.0)) }) { Icon(Icons.Filled.Add, "Mehr", Modifier.size(20.dp)) }
            }
            Spacer(Modifier.width(8.dp))
            Box {
                Row(Modifier.heightIn(min = 48.dp).clip(RoundedCornerShape(50)).clickable(onClickLabel = "Einheit wählen") { units = true }
                    .padding(vertical = 4.dp).testTag("shoppingUnit"), verticalAlignment = Alignment.CenterVertically) {
                    Row(Modifier.clip(RoundedCornerShape(50)).background(tones.fill).padding(start = 14.dp, end = 8.dp, top = 8.dp, bottom = 8.dp),
                        verticalAlignment = Alignment.CenterVertically) {
                        Text(draft.unit, style = MaterialTheme.typography.bodyMedium)
                        Icon(Icons.Filled.ArrowDropDown, null, Modifier.size(20.dp))
                    }
                }
                DropdownMenu(units, { units = false }) {
                    (if (draft.unit in ShoppingDraft.UNITS) ShoppingDraft.UNITS else listOf(draft.unit) + ShoppingDraft.UNITS).forEach { unit ->
                        DropdownMenuItem(text = { Text(unit) }, onClick = { draft = draft.withUnit(unit); units = false },
                            leadingIcon = if (unit == draft.unit) ({ Icon(Icons.Filled.Check, null) }) else null)
                    }
                }
            }
            Spacer(Modifier.weight(1f))
            Button(onClick = { submit() }, enabled = draft.canAdd, modifier = Modifier.testTag("shoppingAddButton")) { Text("Hinzufügen") }
        }
    }
    Secondary("Wird auch ohne Verbindung gespeichert und später übertragen.", Modifier.padding(horizontal = 4.dp, vertical = 6.dp))
    if (searching) {
        list.catalog?.let { catalog -> ArticleSearchDialog(catalog, onPick = { update(draft.picked(it)); searching = false }) { searching = false } }
    }
}

/** Stand als Symbol: leerer Kreis (offen), Wagen (bestellt), grüner Haken (erledigt), Kreuz (abgelehnt). */
@Composable
private fun ShoppingStatusIcon(line: ShoppingLine, modifier: Modifier = Modifier) {
    val (icon, tint) = when (line.group) {
        ShoppingGroup.Open -> Icons.Outlined.Circle to tones.textTertiary
        ShoppingGroup.Ordered -> Icons.Outlined.ShoppingCart to tones.warning
        ShoppingGroup.Done -> Icons.Filled.CheckCircle to tones.success
        ShoppingGroup.Rejected -> Icons.Outlined.Cancel to tones.danger
    }
    Icon(icon, null, tint = tint, modifier = modifier)
}

/**
 * Zeile wie in einer Einkaufsliste: links der Kreis zum Abhaken (Farbe je Stand), daneben das Material fett, darunter Menge und Einheit,
 * ganz unten dezent Artikelnummer, Bestellung und Bemerkung. Nach rechts wischen hakt ab bzw. öffnet wieder, nach links wischen entfernt;
 * Antippen öffnet die Bearbeitung, langes Drücken bietet jeden Stand.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun ShoppingRow(line: ShoppingLine, editable: Boolean, deletable: Boolean, onChange: (ShoppingLine) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit) {
    var menu by remember { mutableStateOf(false) }
    // Der Zustand des Wischens bleibt erhalten; Zeile und Aktionen immer im neuesten Stand verwenden.
    val latest by rememberUpdatedState(line)
    val change by rememberUpdatedState(onChange)
    val delete by rememberUpdatedState(onDelete)
    val state = rememberSwipeToDismissBoxState(confirmValueChange = { value ->
        when (value) {
            SwipeToDismissBoxValue.StartToEnd -> { change(latest.toggled()); false }
            SwipeToDismissBoxValue.EndToStart -> { delete(); true }
            SwipeToDismissBoxValue.Settled -> false
        }
    })
    SwipeToDismissBox(state, enableDismissFromStartToEnd = editable, enableDismissFromEndToStart = deletable, backgroundContent = {
        val tick = state.dismissDirection == SwipeToDismissBoxValue.StartToEnd
        val color = if (tick) (if (line.isChecked) tones.textTertiary else tones.success) else tones.danger
        Box(Modifier.fillMaxSize().background(color).padding(horizontal = 24.dp), contentAlignment = if (tick) Alignment.CenterStart else Alignment.CenterEnd) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(if (!tick) Icons.Filled.Delete else if (line.isChecked) Icons.AutoMirrored.Filled.Undo else Icons.Filled.Check, null, tint = Color.White)
                Spacer(Modifier.width(8.dp))
                Text(if (!tick) "Entfernen" else if (line.isChecked) "Öffnen" else "Abhaken", color = Color.White, fontWeight = FontWeight.SemiBold)
            }
        }
    }) {
        Box {
            Row(Modifier.fillMaxWidth().background(tones.card).heightIn(min = 56.dp).padding(start = 4.dp, end = Space.l),
                verticalAlignment = Alignment.CenterVertically) {
                IconButton(onClick = { onChange(line.toggled()) }, enabled = editable, modifier = Modifier.semantics {
                    contentDescription = if (line.isChecked) "${line.description} wieder öffnen" else "${line.description} abhaken"
                    stateDescription = line.statusText
                }) { ShoppingStatusIcon(line, Modifier.size(24.dp)) }
                Column(Modifier.weight(1f).combinedClickable(enabled = editable, onClick = onEdit, onLongClickLabel = "Stand ändern", onLongClick = { menu = true })
                    .padding(start = 4.dp, top = 8.dp, bottom = 8.dp)) {
                    Text(line.description, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold,
                        color = if (line.isChecked) tones.textSecondary else MaterialTheme.colorScheme.onSurface,
                        textDecoration = if (line.isChecked) TextDecoration.LineThrough else null)
                    Text(line.quantityText, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.testTag("shoppingQuantity"))
                    line.metaText?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textTertiary, maxLines = 2, overflow = TextOverflow.Ellipsis) }
                }
                if (line.locked) Icon(Icons.Outlined.Lock, "In einer Bestellung, Änderungen nur durch das Büro", Modifier.padding(start = 8.dp).size(16.dp),
                    tint = tones.textTertiary)
            }
            DropdownMenu(menu, { menu = false }) {
                listOf(MaterialRequestStatus.Requested, MaterialRequestStatus.FromStock, MaterialRequestStatus.Ordered, MaterialRequestStatus.Delivered,
                    MaterialRequestStatus.Done).forEach { status ->
                    DropdownMenuItem(text = { Text(line.copy(status = status).statusText) }, onClick = { menu = false; onChange(line.copy(status = status)) },
                        leadingIcon = if (status == line.status) ({ Icon(Icons.Filled.Check, null) }) else null)
                }
                HorizontalDivider()
                DropdownMenuItem(text = { Text("Bearbeiten") }, leadingIcon = { Icon(Icons.Outlined.Edit, null) }, onClick = { menu = false; onEdit() })
                if (deletable) DropdownMenuItem(text = { Text("Entfernen", color = tones.danger) }, leadingIcon = { Icon(Icons.Filled.Delete, null, tint = tones.danger) },
                    onClick = { menu = false; onDelete() })
            }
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

package de.estrichone.android.ui

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.automirrored.filled.Undo
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.AddCircle
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.outlined.AddPhotoAlternate
import androidx.compose.material.icons.outlined.Autorenew
import androidx.compose.material.icons.outlined.Cancel
import androidx.compose.material.icons.outlined.Circle
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Edit
import androidx.compose.material.icons.outlined.EditNote
import androidx.compose.material.icons.outlined.History
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.Layers
import androidx.compose.material.icons.outlined.Lock
import androidx.compose.material.icons.outlined.Schedule
import androidx.compose.material.icons.outlined.ShoppingCart
import androidx.compose.material.icons.outlined.Star
import androidx.compose.material.icons.outlined.Replay
import androidx.compose.material3.AssistChip
import androidx.compose.material3.Button
import androidx.compose.material3.DockedSearchBar
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ListItem
import androidx.compose.material3.ListItemDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SearchBarDefaults
import androidx.compose.material3.SwipeToDismissBox
import androidx.compose.material3.SwipeToDismissBoxValue
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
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
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.android.AppModel
import de.estrichone.android.support.Links
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteStatus
import de.estrichone.core.Floors
import de.estrichone.core.FuelReceiptDraft
import de.estrichone.android.support.Images
import de.estrichone.core.MaterialAccess
import de.estrichone.core.MaterialDeliveryMode
import de.estrichone.core.MaterialRequestStatus
import de.estrichone.core.ShoppingBasket
import de.estrichone.core.ShoppingGroup
import de.estrichone.core.ShoppingLine
import de.estrichone.core.ShoppingListRecorder
import de.estrichone.core.ShoppingNote
import de.estrichone.core.ShoppingOverview
import de.estrichone.core.ShoppingSection
import de.estrichone.core.ShoppingSuggestion
import de.estrichone.core.ShoppingSuggestions
import de.estrichone.core.ShoppingUnits
import de.estrichone.core.SyncOutcome
import de.estrichone.core.materialListPdf
import de.estrichone.core.materialRequests
import de.estrichone.core.orderCatalog
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Screenshot-Modus: Materialbedarf mit typischen Zeilen (wie iOS); [scene] öffnet die Suche („suche“) bzw. eine Zeile („zeile“). */
object ShoppingPreset {
    var filled: Boolean = false
    var scene: String? = null
}

/** Ziffern gleich breit (Mengen untereinander). */
private val tabular = "tnum"

/** Materialbedarf einer Bauakte (gemeinsam für den Abschnitt der Bauakte und die Vollbild-Ansicht): Zeilen, Artikel, Speichern. */
private class ShoppingList(val session: de.estrichone.android.Session, val bauakteId: String) {
    val recorder = ShoppingListRecorder(session.store)
    var catalog by mutableStateOf(recorder.cachedCatalog())
    var recents by mutableStateOf(recorder.recents())
    var revision by mutableStateOf(0)

    /** Offene Positionen nur auf dem Gerät, angeforderte offline über die Outbox; `false` bei ungültiger Zeile. */
    fun save(line: ShoppingLine, model: AppModel): Boolean {
        val ok = runCatching {
            require(line.description.isNotBlank() && line.quantity > 0) { "Bitte Material und eine Menge größer als 0 angeben." }
            if (line.draft) recorder.setBasket(recorder.basket(bauakteId).updated(line), bauakteId)
            else {
                recorder.save(line, bauakteId)
                session.synchronizeNow()
            }
        }.onFailure { model.message(it.message ?: "Die Zeile konnte nicht gespeichert werden.", de.estrichone.core.FeedbackKind.Error) }.isSuccess
        revision++
        return ok
    }

    fun delete(line: ShoppingLine, model: AppModel) {
        if (line.draft) recorder.setBasket(recorder.basket(bauakteId).removed(line.id), bauakteId)
        else {
            runCatching { recorder.delete(line.id) }
            session.synchronizeNow()
        }
        revision++
        model.message(if (line.canWithdraw) "Anforderung ${line.description} zurückgezogen." else "${line.description} von der Liste entfernt.")
    }

    /** „Erneut anfordern“: gleiche Position als neue offene Zeile; angefordert wird mit „Anfordern“. */
    fun requestAgain(line: ShoppingLine, model: AppModel) {
        recorder.setBasket(recorder.basket(bauakteId).appended(line.copyForRequest()), bauakteId)
        revision++
        model.message("${line.description} steht wieder auf Ihrer Liste. Mit „Anfordern“ senden.")
    }

    /** Alle Positionen der Liste ändern (Lieferart, Termin, letzte Anforderung übernehmen). */
    fun change(update: (ShoppingBasket) -> ShoppingBasket) {
        recorder.setBasket(update(recorder.basket(bauakteId)), bauakteId)
        revision++
    }

    /** Foto zur Position: auf dem Gerät speichern und hochladen lassen (offline möglich); Ergebnis ist die Datei-ID oder `null`. */
    fun addPhoto(bytes: ByteArray, line: ShoppingLine): String? =
        session.service.addFile(bauakteId, "photo", bytes, "Foto.jpg", "image/jpeg", caption = "Materialanforderung ${line.description}").ifEmpty { null }

    /** Vorschlag übernehmen: neue offene Position bzw. Menge plus 1. */
    fun add(suggestion: ShoppingSuggestion, floor: String?) {
        recorder.setBasket(recorder.basket(bauakteId).added(suggestion, floor), bauakteId)
        recorder.rememberRecent(suggestion)
        recents = recorder.recents()
        revision++
    }

    /** „Anfordern“: alle offenen Positionen in die Outbox (auch ohne Verbindung). */
    fun request(model: AppModel): Int {
        val count = runCatching { recorder.request(bauakteId) }
            .onFailure { model.message(it.message ?: "Die Positionen konnten nicht angefordert werden.", de.estrichone.core.FeedbackKind.Error) }
            .getOrDefault(0)
        session.synchronizeNow()
        revision++
        return count
    }

    /** Screenshot-Modus: offene und angeforderte Positionen, zuletzt verwendetes Material. */
    fun fillPreset() {
        if (!recorder.basket(bauakteId).isEmpty || recorder.lines(bauakteId).any { it.description == "Estrichzusatz" }) return
        var basket = ShoppingBasket()
        listOf(Triple(ShoppingSuggestion.of("Randdämmstreifen 8 mm", "Rolle"), "EG", 6.0 to ""),
            Triple(ShoppingSuggestion.of("Abdeckfolie 0,2 mm", "Rolle"), "OG", 2.0 to "4 m breit"),
            Triple(ShoppingSuggestion.of("Kantenschutz"), null, 12.0 to "")).forEach { (suggestion, floor, rest) ->
            basket = basket.added(suggestion, floor)
            basket = basket.updated(basket.lines.last().copy(quantity = rest.first).withNote(floor, rest.second))
        }
        recorder.setBasket(basket, bauakteId)
        recorder.save(ShoppingLine(description = "Estrichzusatz", quantity = 2.0, unit = "Eimer"), bauakteId)
        listOf(ShoppingSuggestion.of("Estrichzusatz", "Eimer"), ShoppingSuggestion.of("Bewegungsfugenprofil"), ShoppingSuggestion.of("Kantenschutz"),
            ShoppingSuggestion.of("Randdämmstreifen 8 mm", "Rolle")).forEach { recorder.rememberRecent(it) }
        recents = recorder.recents()
        revision++
    }
}

/** Zeilen vom Server (zwischengespeichert) mit den noch nicht übertragenen und den offenen darüber; lädt die Artikel, wenn angefordert werden darf. */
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
        if (ShoppingPreset.filled) list.fillPreset()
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
                Text(line.quantityText, style = MaterialTheme.typography.bodyMedium.copy(fontFeatureSettings = tabular), color = tones.textSecondary,
                    modifier = Modifier.padding(start = 8.dp))
            }
        }
    }
}

/**
 * Vollbild-Ansicht „Material“ einer Bauakte (aus „Erfassen“, „Heute“ und der Bauakte) mit zwei Reitern. „Anfordern“: oben die Suche,
 * darunter häufig gebrauchtes Material als Kacheln (ein Tipp legt es auf die Liste, jeder weitere erhöht die Menge), „Ihre Liste“ mit
 * Menge und Einheit, einmal Lieferart und Termin für alle Positionen und unten der große Knopf „Anfordern“ (Outbox, auch ohne
 * Verbindung). „Letzte Anforderung übernehmen“ füllt die Liste mit den Positionen vom letzten Mal. „Stand“: angeforderte Positionen
 * nach Stand mit „Erhalten“ in der Zeile. Antippen öffnet die Bearbeitung, wischen und langes Drücken bieten die übrigen Aktionen. Auf
 * breiten Bildschirmen stehen beide Reiter nebeneinander. Mit Leserecht allein nur der Stand.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun MaterialScreen(bauakteId: String, focus: Boolean = true) {
    val session = LocalSession.current
    val bauakte by session.local(bauakteId) { session.service.bauakte(bauakteId) }
    val b = bauakte
    if (b == null) {
        ScreenScaffold("Material") { padding ->
            Secondary("Die Bauakte ist auf diesem Gerät nicht verfügbar.", Modifier.padding(padding.content()))
        }
        return
    }
    val access = materialAccess(session, b)
    val model = LocalModel.current
    val context = LocalContext.current
    val haptics = LocalHapticFeedback.current
    val scope = rememberCoroutineScope()
    val (list, lines) = rememberShoppingList(session, b, access)
    val floors = rememberFloorContext(b.id).choices
    var query by remember { mutableStateOf("") }
    var searching by remember { mutableStateOf(false) }
    var floor by remember { mutableStateOf<String?>(null) }
    var editing by remember { mutableStateOf<ShoppingLine?>(null) }
    var loadingPdf by remember { mutableStateOf(false) }
    val drafts = ShoppingOverview.draftCount(lines)
    val sections = ShoppingOverview.sections(lines)
    // „Alle anzeigen“ beginnt mit dem Stand, solange nichts auf der Liste steht; sonst „Anfordern“.
    var tab by remember { mutableStateOf(if (!focus && lines.isNotEmpty() && drafts == 0) MaterialTab.Status else MaterialTab.Request) }
    LaunchedEffect(access.canRequest) {
        if (access.canRequest && ShoppingPreset.scene == "suche") searching = true
    }
    LaunchedEffect(lines.size) {
        if (ShoppingPreset.scene == "zeile" && editing == null) {
            delay(300)
            editing = (lines.firstOrNull { it.draft && it.floor == "OG" } ?: lines.firstOrNull { it.draft })
                ?.copy(deliveryMode = MaterialDeliveryMode.Pickup, neededBy = java.time.LocalDate.now().plusDays(2).toString())
        }
        if (ShoppingPreset.scene == "verlauf" && editing == null) {
            delay(300)
            val day = java.time.LocalDate.now().minusDays(1)
            fun at(hour: Int, minute: Int) = day.atTime(hour, minute).atZone(java.time.ZoneId.systemDefault()).toOffsetDateTime().toString()
            editing = ShoppingLine(description = "Randdämmstreifen 8 mm", quantity = 6.0, unit = "Rolle", notes = "EG", status = MaterialRequestStatus.Ordered,
                orderNumber = "B-2026-0012", locked = true, history = listOf(
                    de.estrichone.core.MaterialLineEvent("requested", at = at(7, 15), byName = "Max Demo"),
                    de.estrichone.core.MaterialLineEvent("fromStock", at = at(9, 30), byName = "Büro", note = "Lager prüfen"),
                    de.estrichone.core.MaterialLineEvent("ordered", at = at(10, 0), byName = "Büro", note = "Bestellung B-2026-0012"),
                ))
        }
    }
    val requestAll = {
        val count = list.request(model)
        if (count > 0) {
            haptics.performHapticFeedback(HapticFeedbackType.Confirm)
            tab = MaterialTab.Status
            model.message(if (count == 1) "1 Position angefordert. Sie wird übertragen, sobald eine Verbindung besteht."
                else "$count Positionen angefordert. Sie werden übertragen, sobald eine Verbindung besteht.")
        }
    }
    val add = { suggestion: ShoppingSuggestion ->
        list.add(suggestion, floor)
        haptics.performHapticFeedback(HapticFeedbackType.SegmentTick)
        query = ""
    }
    ScreenScaffold("Material", subtitle = "${b.numberText} ${b.title}", actions = {
        if (lines.any { !it.draft }) IconButton(onClick = {
            scope.launch {
                loadingPdf = true
                // Zuerst die eben erfassten Zeilen übertragen (Ausgang), sonst fehlen sie in der Materialliste vom Server.
                val outcome = runCatching { session.synchronize() }.getOrNull()
                val pdf = runCatching { withContext(Dispatchers.IO) { session.api.materialListPdf(b.id) } }.getOrNull()
                loadingPdf = false
                if (pdf != null) {
                    Links.open(context, pdf, "Materialliste ${b.numberText} ${b.title}.pdf", "application/pdf")
                    if (outcome != SyncOutcome.Completed) model.message("Noch nicht übertragene Zeilen fehlen in der Materialliste. Bitte mit Verbindung erneut öffnen.")
                    else if (drafts > 0) model.message("Offene Positionen stehen erst nach „Anfordern“ in der Materialliste.", de.estrichone.core.FeedbackKind.Info)
                } else model.message("Die Materialliste gibt es nur mit Verbindung zum Server.")
            }
        }, enabled = !loadingPdf, modifier = Modifier.testTag("materialListButton")) { Icon(Icons.Outlined.Description, "Materialliste (PDF)") }
    }, bottomBar = {
        if (access.canRequest && drafts > 0 && !searching && (tab == MaterialTab.Request || isTabletLayout())) SendBar(drafts, requestAll)
    }) { padding ->
        BoxWithConstraints(Modifier.fillMaxSize().padding(top = padding.calculateTopPadding()).imePadding().testTag("materialScreen")) {
            val wide = maxWidth >= 720.dp
            val listPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 4.dp, bottom = padding.calculateBottomPadding() + 24.dp)
            if (!access.canSee) {
                Secondary("Für den Materialbedarf fehlt Ihnen die Berechtigung. Bitte wenden Sie sich an das Büro.", Modifier.padding(24.dp))
                return@BoxWithConstraints
            }
            val rows: LazyListScope.(List<ShoppingSection>) -> Unit = { shown ->
                shown.forEach { section ->
                    item(key = "header-${section.group}") { SectionHeader(if (section.group == ShoppingGroup.Open) "Ihre Liste (${section.lines.size})" else section.title) }
                    item(key = "group-${section.group}") {
                        SectionCard(if (section == shown.first()) Modifier.testTag("shoppingList") else Modifier) {
                            section.lines.forEachIndexed { index, line ->
                                if (index > 0) RowDivider(if (line.draft) 16.dp else 56.dp)
                                key(line.id) {
                                    if (line.draft) DraftRow(line, onChange = { list.save(it, model) }, onEdit = { editing = line }, onDelete = { list.delete(line, model) })
                                    else {
                                        val editable = access.canRequest && (!line.locked || access.canManage)
                                        ShoppingRow(line, editable = editable, deletable = access.canRequest && !line.locked,
                                            onChange = {
                                                if (it.isChecked && !line.isChecked) haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                                                list.save(it, model)
                                            },
                                            onEdit = { editing = line }, onDelete = { list.delete(line, model) },
                                            onRequestAgain = if (access.canRequest) ({ list.requestAgain(line, model); tab = MaterialTab.Request }) else null)
                                    }
                                }
                            }
                        }
                    }
                    val hint = if (access.canRequest) section.group.hint.takeIf { section.group != ShoppingGroup.Open } else if (section == sections.last()) "Nur Ansicht. Anfordern dürfen Sie in dieser Bauakte nicht." else null
                    if (hint != null) item(key = "hint-${section.group}") { Secondary(hint, Modifier.padding(horizontal = 4.dp, vertical = 6.dp)) }
                }
            }
            val requested = sections.filter { it.group != ShoppingGroup.Open }
            val open = sections.filter { it.group == ShoppingGroup.Open }
            val entry: LazyListScope.() -> Unit = {
                item(key = "quick") { QuickMaterial(list, lines, floor, floors, { floor = it }, add) }
                rows(open)
                if (drafts > 0) item(key = "options") { BasketOptions(lines.filter { it.draft }, list) }
            }
            val state: LazyListScope.() -> Unit = {
                if (requested.isEmpty()) item(key = "empty") { EmptyMaterial() }
                rows(requested)
            }
            val search: @Composable () -> Unit = {
                Column(Modifier.padding(horizontal = 16.dp).padding(top = 4.dp, bottom = 4.dp)) {
                    MaterialSearch(list, lines, query, { query = it.take(300) }, searching, { searching = it; if (!it) query = "" }, floor, add)
                }
            }
            if (!access.canRequest) {
                LazyColumn(contentPadding = listPadding, modifier = Modifier.readable()) { state() }
            } else if (wide) {
                Row(Modifier.fillMaxSize(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Column(Modifier.weight(1f)) {
                        search()
                        LazyColumn(contentPadding = listPadding, modifier = Modifier.fillMaxWidth()) { entry() }
                    }
                    LazyColumn(contentPadding = listPadding, modifier = Modifier.weight(1f)) { state() }
                }
            } else {
                Column(Modifier.readable()) {
                    val count = lines.size - drafts
                    if (!searching) SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 4.dp).testTag("materialTab")) {
                        listOf(MaterialTab.Request to "Anfordern", MaterialTab.Status to if (count > 0) "Stand ($count)" else "Stand").forEachIndexed { index, (value, title) ->
                            SegmentedButton(selected = tab == value, onClick = { tab = value }, icon = {}, shape = SegmentedButtonDefaults.itemShape(index, 2),
                                modifier = Modifier.heightIn(min = 48.dp)) { Text(title, maxLines = 1) }
                        }
                    }
                    if (tab == MaterialTab.Request) search()
                    LazyColumn(contentPadding = listPadding, modifier = Modifier.fillMaxWidth()) {
                        if (tab == MaterialTab.Request) entry() else state()
                    }
                }
            }
        }
    }
    editing?.let { line ->
        ShoppingLineSheet(line, floors, canRemove = access.canRequest && (line.draft || !line.locked),
            canEdit = access.canRequest && (line.draft || !line.locked || access.canManage),
            onSave = { list.save(it, model); editing = null }, onRemove = { list.delete(line, model); editing = null },
            onRequestAgain = if (access.canRequest && !line.draft) ({ list.requestAgain(line, model); editing = null; tab = MaterialTab.Request }) else null,
            onPhoto = { bytes, current -> list.addPhoto(bytes, current) }) { editing = null }
    }
}

private enum class MaterialTab { Request, Status }

/** Leerer Stand: Symbol und kurzer Text. */
@Composable
private fun EmptyMaterial() {
    Column(Modifier.fillMaxWidth().padding(horizontal = 24.dp, vertical = 40.dp).testTag("shoppingEmpty"), horizontalAlignment = Alignment.CenterHorizontally) {
        Icon(Icons.Outlined.Inventory2, null, tint = tones.textTertiary, modifier = Modifier.size(40.dp))
        Text("Noch nichts angefordert", style = MaterialTheme.typography.titleMedium, modifier = Modifier.padding(top = 12.dp))
        Text("Angeforderte Positionen stehen hier mit ihrem Stand.", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary,
            textAlign = TextAlign.Center, modifier = Modifier.padding(top = 4.dp))
    }
}

/** Großer Knopf unten, sobald etwas auf der Liste steht. */
@Composable
private fun SendBar(count: Int, onClick: () -> Unit) {
    Surface(color = MaterialTheme.colorScheme.surface, shadowElevation = 8.dp) {
        Box(Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 16.dp, vertical = 8.dp), contentAlignment = Alignment.Center) {
            Button(onClick = onClick, modifier = Modifier.widthIn(max = 640.dp).fillMaxWidth().heightIn(min = 52.dp).testTag("materialRequestSend")) {
                Text(if (count == 1) "1 Position anfordern" else "$count Positionen anfordern", style = MaterialTheme.typography.titleMedium)
            }
        }
    }
}

/**
 * „Was wird gebraucht?“: die acht naheliegendsten Artikel als Kacheln (häufig auf dieser Baustelle, zuletzt verwendet, Materialstamm), dazu
 * „Letzte Anforderung übernehmen“, solange die Liste leer ist, und das Geschoss für neue Positionen.
 */
@Composable
private fun QuickMaterial(list: ShoppingList, lines: List<ShoppingLine>, floor: String?, floors: List<String>, onFloor: (String?) -> Unit,
                          add: (ShoppingSuggestion) -> Unit) {
    val items = ShoppingSuggestions.list("", list.catalog, list.recents, frequent = ShoppingSuggestions.frequent(lines), limit = 8)
    val last = if (lines.any { it.draft }) emptyList() else ShoppingOverview.lastRequest(lines)
    val wanted = Floors.normalize(floor)
    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        SectionHeader("Was wird gebraucht?")
        if (items.isEmpty()) Secondary("Suchen Sie oben nach Material oder geben Sie es frei ein.", Modifier.padding(horizontal = 4.dp))
        BoxWithConstraints(Modifier.fillMaxWidth()) {
            val columns = (maxWidth / 160.dp).toInt().coerceIn(1, 3)
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                items.chunked(columns).forEach { group ->
                    Row(Modifier.height(IntrinsicSize.Min), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        group.forEach { item ->
                            val present = lines.firstOrNull { it.draft && item.matches(it) && it.unit == item.unit && it.floor == wanted }
                            QuickTile(item, present, Modifier.weight(1f).fillMaxHeight()) { add(item) }
                        }
                        repeat(columns - group.size) { Spacer(Modifier.weight(1f)) }
                    }
                }
            }
        }
        if (last.isNotEmpty()) OutlinedButton(onClick = { list.change { basket -> last.fold(basket) { all, line -> all.appended(line.copyForRequest()) } } },
            modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).testTag("shoppingRepeatLast")) {
            Icon(Icons.Outlined.Replay, null, Modifier.size(18.dp))
            Spacer(Modifier.width(8.dp))
            Text(if (last.size == 1) "Letzte Anforderung übernehmen (1 Position)" else "Letzte Anforderung übernehmen (${last.size} Positionen)")
        }
        FloorChoice(floors, floor, onFloor)
    }
}

/** Kachel: Bezeichnung und Einheit; auf der Liste mit Menge und grünem Rand. */
@Composable
private fun QuickTile(item: ShoppingSuggestion, present: ShoppingLine?, modifier: Modifier, onClick: () -> Unit) {
    Surface(onClick = onClick, shape = RoundedCornerShape(16.dp), color = tones.card, border = BorderStroke(1.dp, if (present != null) tones.success else tones.separator),
        modifier = modifier.heightIn(min = 88.dp).semantics {
            contentDescription = "${item.name} hinzufügen"
            if (present != null) stateDescription = "auf der Liste, ${present.quantityText}"
        }.testTag("shoppingQuick")) {
        // Bezeichnung über die ganze Breite, damit lange Wörter („Randdämmstreifen“) nicht getrennt werden.
        Column(Modifier.fillMaxHeight().heightIn(min = 88.dp).padding(horizontal = 12.dp, vertical = 8.dp), verticalArrangement = Arrangement.SpaceBetween) {
            Text(item.tileName, style = MaterialTheme.typography.titleSmall, maxLines = 3, overflow = TextOverflow.Ellipsis)
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(present?.quantityText ?: "je ${item.unit}", style = MaterialTheme.typography.bodySmall.copy(fontFeatureSettings = tabular), maxLines = 1,
                    color = if (present != null) tones.success else tones.textSecondary, fontWeight = if (present != null) FontWeight.Bold else null,
                    modifier = Modifier.weight(1f))
                Icon(if (present != null) Icons.Filled.CheckCircle else Icons.Filled.AddCircle, null, Modifier.size(24.dp),
                    tint = if (present != null) tones.success else MaterialTheme.colorScheme.primary)
            }
        }
    }
}

/** Lieferart und Termin einmal für die ganze Liste statt je Position; Abweichungen in der Bearbeitung der Position. */
@Composable
private fun BasketOptions(drafts: List<ShoppingLine>, list: ShoppingList) {
    val delivery = drafts.map { it.delivery }.distinct().singleOrNull()
    val days = drafts.map { it.neededBy }.distinct()
    SectionHeader("Für alle Positionen")
    SectionCard {
        Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().testTag("shoppingAllDelivery")) {
                MaterialDeliveryMode.entries.forEachIndexed { index, mode ->
                    SegmentedButton(selected = delivery == mode, onClick = { list.change { it.withDelivery(mode) } }, icon = {},
                        shape = SegmentedButtonDefaults.itemShape(index, MaterialDeliveryMode.entries.size), modifier = Modifier.heightIn(min = 48.dp)) {
                        Text(mode.shortTitle, maxLines = 1)
                    }
                }
            }
            DateField("Benötigt bis (freiwillig)", days.singleOrNull(), if (days.size > 1) "Unterschiedliche Termine. Ein neues Datum gilt für alle." else null) { day ->
                list.change { it.withNeededBy(day) }
            }
        }
    }
}

/**
 * Suchleiste (Material 3, angedockt): Vorschläge aus dem Materialstamm bzw. Lexware Office, zuletzt verwendetes Material oben, der
 * Suchtext als freie Position. Ein Tipp übernimmt, die Leiste bleibt offen; schon übernommene Vorschläge zeigen die Menge.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun MaterialSearch(
    list: ShoppingList, lines: List<ShoppingLine>, query: String, onQuery: (String) -> Unit, expanded: Boolean, onExpanded: (Boolean) -> Unit,
    floor: String?, add: (ShoppingSuggestion) -> Unit,
) {
    val focus = remember { FocusRequester() }
    LaunchedEffect(expanded) { if (expanded) runCatching { focus.requestFocus() } }
    DockedSearchBar(
        inputField = {
            SearchBarDefaults.InputField(
                query = query, onQueryChange = onQuery,
                onSearch = { text -> ShoppingSuggestions.best(text, list.catalog, list.recents)?.let(add) },
                expanded = expanded, onExpandedChange = onExpanded,
                placeholder = { Text("Material suchen oder eingeben") },
                leadingIcon = {
                    if (expanded) IconButton(onClick = { onExpanded(false) }) { Icon(Icons.AutoMirrored.Filled.ArrowBack, "Suche schließen") }
                    else Icon(Icons.Filled.Search, null)
                },
                trailingIcon = { if (query.isNotEmpty()) IconButton(onClick = { onQuery("") }) { Icon(Icons.Filled.Close, "Eingabe löschen") } },
                modifier = Modifier.focusRequester(focus).testTag("shoppingAdd"),
            )
        },
        expanded = expanded, onExpandedChange = onExpanded,
        colors = SearchBarDefaults.colors(containerColor = tones.card),
        modifier = Modifier.fillMaxWidth().testTag("shoppingSearch"),
    ) {
        val items = ShoppingSuggestions.list(query, list.catalog, list.recents, frequent = ShoppingSuggestions.frequent(lines))
        val frequent = items.filter { it.isFrequent }
        val recent = items.filter { it.recent && !it.isFrequent }
        val others = items.filter { !it.recent && !it.isFrequent }
        val wanted = Floors.normalize(floor)
        LazyColumn(Modifier.fillMaxWidth().heightIn(max = 460.dp)) {
            if (items.isEmpty()) item { Secondary("Tippen Sie die Bezeichnung ein, z. B. Randdämmstreifen.", Modifier.padding(16.dp)) }
            listOf("Häufig auf dieser Baustelle" to frequent, "Zuletzt verwendet" to recent,
                (if (query.isBlank()) "Artikel" else "Vorschläge") to others).forEach { (title, group) ->
                if (group.isNotEmpty()) {
                    item(key = "title-$title") {
                        Text(title, style = MaterialTheme.typography.labelLarge, color = tones.textSecondary,
                            modifier = Modifier.padding(start = 16.dp, top = 12.dp, bottom = 4.dp))
                    }
                    items(group, key = { "$title-${it.id}" }) { suggestion ->
                        val present = lines.firstOrNull { it.draft && suggestion.matches(it) && it.unit == suggestion.unit && it.floor == wanted }
                        ListItem(
                            headlineContent = { Text(if (suggestion.isFree && !suggestion.recent) "„${suggestion.name}“" else suggestion.name, maxLines = 2, overflow = TextOverflow.Ellipsis) },
                            supportingContent = { Text(suggestion.detail, maxLines = 1, overflow = TextOverflow.Ellipsis) },
                            leadingContent = {
                                Icon(when {
                                    suggestion.isFrequent -> Icons.Outlined.Star
                                    suggestion.isFree -> Icons.Outlined.EditNote
                                    suggestion.recent -> Icons.Outlined.History
                                    else -> Icons.Outlined.Inventory2
                                }, null, tint = tones.textSecondary)
                            },
                            trailingContent = {
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    if (present != null) Text(present.quantityText, color = tones.success, fontWeight = FontWeight.SemiBold,
                                        style = MaterialTheme.typography.bodyMedium.copy(fontFeatureSettings = tabular), modifier = Modifier.padding(end = 8.dp))
                                    Icon(if (present != null) Icons.Filled.CheckCircle else Icons.Filled.AddCircle, null,
                                        tint = if (present != null) tones.success else MaterialTheme.colorScheme.primary)
                                }
                            },
                            colors = ListItemDefaults.colors(containerColor = Color.Transparent),
                            modifier = Modifier.clickable(onClickLabel = "Hinzufügen") { add(suggestion) }.semantics {
                                contentDescription = "${suggestion.name} hinzufügen"
                                if (present != null) stateDescription = "auf der Liste, ${present.quantityText}"
                            }.testTag("shoppingSuggestion"),
                        )
                    }
                }
            }
        }
    }
}

/** Geschoss für neue Positionen als Chip mit Menü. */
@Composable
private fun FloorChoice(floors: List<String>, floor: String?, onSelect: (String?) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Row(Modifier.fillMaxWidth().padding(top = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Box {
            AssistChip(onClick = { open = true }, label = { Text(floor?.let { "Geschoss $it" } ?: "Geschoss wählen") },
                leadingIcon = { Icon(Icons.Outlined.Layers, null, Modifier.size(18.dp)) },
                trailingIcon = { Icon(Icons.Filled.ArrowDropDown, null, Modifier.size(18.dp)) },
                modifier = Modifier.heightIn(min = 48.dp).testTag("shoppingFloor"))
            DropdownMenu(open, { open = false }) {
                DropdownMenuItem(text = { Text("Ohne Angabe") }, onClick = { onSelect(null); open = false },
                    leadingIcon = if (floor == null) ({ Icon(Icons.Filled.Check, null) }) else null)
                floors.forEach { choice ->
                    DropdownMenuItem(text = { Text(choice) }, onClick = { onSelect(choice); open = false },
                        leadingIcon = if (Floors.same(choice, floor)) ({ Icon(Icons.Filled.Check, null) }) else null)
                }
            }
        }
        Secondary("gilt für neue Positionen", Modifier.padding(start = 12.dp), maxLines = 1)
    }
}

/** Stand als Symbol: Kreis in Akzentfarbe (offen), Uhr (angefordert), Wagen (bestellt), grüner Haken (geliefert), Kreuz (abgelehnt). */
@Composable
private fun ShoppingStatusIcon(line: ShoppingLine, modifier: Modifier = Modifier) {
    val (icon, tint) = when (line.group) {
        ShoppingGroup.Open -> Icons.Outlined.Circle to MaterialTheme.colorScheme.primary
        ShoppingGroup.Requested -> Icons.Outlined.Schedule to tones.textTertiary
        ShoppingGroup.InProgress -> Icons.Outlined.Autorenew to MaterialTheme.colorScheme.primary
        ShoppingGroup.Ordered -> Icons.Outlined.ShoppingCart to tones.warning
        ShoppingGroup.Delivered -> Icons.Filled.CheckCircle to tones.success
        ShoppingGroup.Rejected -> Icons.Outlined.Cancel to tones.danger
    }
    Icon(icon, null, tint = tint, modifier = modifier)
}

/** Roter Hintergrund beim Wischen nach links (Entfernen). */
@Composable
private fun DeleteBackground() {
    Box(Modifier.fillMaxSize().background(tones.danger).padding(horizontal = 24.dp), contentAlignment = Alignment.CenterEnd) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.Delete, null, tint = Color.White)
            Spacer(Modifier.width(8.dp))
            Text("Entfernen", color = Color.White, fontWeight = FontWeight.SemiBold)
        }
    }
}

/** Menge direkt in der Zeile: Minus, Zahl, Plus in einer getönten Kapsel. */
@Composable
private fun QuantityStepper(line: ShoppingLine, onChange: (ShoppingLine) -> Unit) {
    Row(Modifier.clip(RoundedCornerShape(50)).background(tones.fill).semantics(mergeDescendants = false) { stateDescription = line.quantityText },
        verticalAlignment = Alignment.CenterVertically) {
        IconButton(onClick = { onChange(line.step(-1.0)) }, enabled = line.quantity > 1, modifier = Modifier.size(48.dp)) {
            Icon(Icons.Filled.Remove, "Weniger", Modifier.size(18.dp))
        }
        Text(ShoppingLine.text(line.quantity), textAlign = TextAlign.Center, fontWeight = FontWeight.SemiBold,
            style = MaterialTheme.typography.bodyLarge.copy(fontFeatureSettings = tabular), modifier = Modifier.widthIn(min = 28.dp).testTag("shoppingQuantity"))
        IconButton(onClick = { onChange(line.step(1.0)) }, modifier = Modifier.size(48.dp)) { Icon(Icons.Filled.Add, "Mehr", Modifier.size(18.dp)) }
    }
}

/** Einheit direkt in der Zeile als Chip mit Menü. */
@Composable
private fun UnitChip(line: ShoppingLine, onChange: (ShoppingLine) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Box(Modifier.padding(start = 6.dp)) {
        AssistChip(onClick = { open = true }, label = { Text(line.unit) },
            trailingIcon = { Icon(Icons.Filled.ArrowDropDown, "Einheit wählen", Modifier.size(18.dp)) }, modifier = Modifier.testTag("shoppingUnit"))
        DropdownMenu(open, { open = false }) {
            ShoppingUnits.choices(line.unit).forEach { unit ->
                DropdownMenuItem(text = { Text(unit) }, onClick = { open = false; if (unit != line.unit) onChange(line.copy(unit = unit)) },
                    leadingIcon = if (unit == line.unit) ({ Icon(Icons.Filled.Check, null) }) else null)
            }
        }
    }
}

/** Position auf „Ihrer Liste“: Material und Zusatz über die ganze Breite (Antippen bearbeitet), darunter Menge und Einheit. Wischen entfernt. */
@Composable
private fun DraftRow(line: ShoppingLine, onChange: (ShoppingLine) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit) {
    val delete by rememberUpdatedState(onDelete)
    val state = rememberSwipeToDismissBoxState(confirmValueChange = { value ->
        if (value == SwipeToDismissBoxValue.EndToStart) { delete(); true } else false
    })
    SwipeToDismissBox(state, enableDismissFromStartToEnd = false, backgroundContent = { DeleteBackground() }) {
        Column(Modifier.fillMaxWidth().background(tones.card).clickable(onClickLabel = "Bearbeiten", onClick = onEdit)
            .padding(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 4.dp).testTag("shoppingDraft")) {
            Row(verticalAlignment = Alignment.Top) {
                Column(Modifier.weight(1f)) {
                    Text(line.description, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                    line.metaText?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
                }
                Icon(Icons.Outlined.Edit, null, Modifier.padding(start = 8.dp).size(18.dp), tint = MaterialTheme.colorScheme.primary)
            }
            Row(Modifier.padding(top = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                QuantityStepper(line, onChange)
                UnitChip(line, onChange)
            }
        }
    }
}

/**
 * Angeforderte Position: links das Symbol des Stands, daneben Material und Zusatz, rechts die Menge; „Erhalten“ als Knopf in der Zeile,
 * sobald man sie abhaken darf. Nach rechts wischen hakt ab bzw. öffnet wieder, nach links wischen entfernt; Antippen öffnet die
 * Bearbeitung, langes Drücken bietet jeden Stand.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun ShoppingRow(line: ShoppingLine, editable: Boolean, deletable: Boolean, onChange: (ShoppingLine) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit,
                        onRequestAgain: (() -> Unit)? = null) {
    val offersReceipt = editable && !line.isChecked && line.status != MaterialRequestStatus.Rejected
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
        if (state.dismissDirection == SwipeToDismissBoxValue.EndToStart) DeleteBackground()
        else Box(Modifier.fillMaxSize().background(if (line.isChecked) tones.textTertiary else tones.success).padding(horizontal = 24.dp),
            contentAlignment = Alignment.CenterStart) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(if (line.isChecked) Icons.AutoMirrored.Filled.Undo else Icons.Filled.Check, null, tint = Color.White)
                Spacer(Modifier.width(8.dp))
                Text(if (line.isChecked) "Öffnen" else "Erhalten", color = Color.White, fontWeight = FontWeight.SemiBold)
            }
        }
    }) {
        Box {
            ListItem(
                headlineContent = {
                    Text(line.description, color = if (line.isChecked) tones.textSecondary else MaterialTheme.colorScheme.onSurface)
                },
                supportingContent = if (line.metaText != null || offersReceipt) ({
                    Column {
                        line.metaText?.let { Text(it, maxLines = 2, overflow = TextOverflow.Ellipsis) }
                        if (offersReceipt) FilledTonalButton(onClick = { onChange(line.toggled()) }, contentPadding = PaddingValues(horizontal = 16.dp),
                            modifier = Modifier.padding(top = 4.dp).heightIn(min = 44.dp).testTag("shoppingReceived")) {
                            Icon(Icons.Filled.Check, null, Modifier.size(18.dp))
                            Spacer(Modifier.width(8.dp))
                            Text("Erhalten")
                        }
                    }
                }) else null,
                leadingContent = { ShoppingStatusIcon(line, Modifier.size(24.dp).semantics { contentDescription = line.statusText }) },
                trailingContent = {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(line.quantityText, style = MaterialTheme.typography.bodyMedium.copy(fontFeatureSettings = tabular), color = tones.textSecondary,
                            textAlign = TextAlign.End, modifier = Modifier.testTag("shoppingQuantity"))
                        if (line.locked) Icon(Icons.Outlined.Lock, "In einer Bestellung, Änderungen nur durch das Büro", Modifier.padding(start = 8.dp).size(16.dp),
                            tint = tones.textTertiary)
                    }
                },
                colors = ListItemDefaults.colors(containerColor = tones.card),
                modifier = Modifier.combinedClickable(onClick = onEdit, onLongClickLabel = "Stand ändern", onLongClick = { menu = true }),
            )
            DropdownMenu(menu, { menu = false }) {
                if (editable) {
                    listOf(MaterialRequestStatus.Requested, MaterialRequestStatus.FromStock, MaterialRequestStatus.Ordered, MaterialRequestStatus.Delivered,
                        MaterialRequestStatus.Done).forEach { status ->
                        DropdownMenuItem(text = { Text(line.copy(status = status).statusText) }, onClick = { menu = false; onChange(line.copy(status = status)) },
                            leadingIcon = if (status == line.status) ({ Icon(Icons.Filled.Check, null) }) else null)
                    }
                    HorizontalDivider()
                }
                DropdownMenuItem(text = { Text(if (editable) "Bearbeiten" else "Ansehen") }, leadingIcon = { Icon(Icons.Outlined.Edit, null) },
                    onClick = { menu = false; onEdit() })
                if (onRequestAgain != null) DropdownMenuItem(text = { Text("Erneut anfordern") }, leadingIcon = { Icon(Icons.Outlined.Replay, null) },
                    onClick = { menu = false; onRequestAgain() })
                if (deletable) DropdownMenuItem(text = { Text(if (line.canWithdraw) "Anforderung zurückziehen" else "Entfernen", color = tones.danger) },
                    leadingIcon = { Icon(Icons.Filled.Delete, null, tint = tones.danger) }, onClick = { menu = false; onDelete() })
            }
        }
    }
}

/**
 * Position bearbeiten als Blatt von unten: Material, Menge mit Plus und Minus, Einheit, Geschoss, Lieferart (Lieferung auf die Baustelle oder
 * Abholung im Lager), Wunschtermin, kurze Bemerkung und optional ein Foto. Bei angeforderten Positionen darunter der Verlauf, „Erneut
 * anfordern“ und, solange offen, „Anforderung zurückziehen“. Keine Preise.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun ShoppingLineSheet(
    line: ShoppingLine, floors: List<String>, canRemove: Boolean, canEdit: Boolean = true, onSave: (ShoppingLine) -> Unit, onRemove: () -> Unit,
    onRequestAgain: (() -> Unit)? = null, onPhoto: ((ByteArray, ShoppingLine) -> String?)? = null, onDismiss: () -> Unit,
) {
    val parts = remember(line.id) { ShoppingNote.split(line.notes, floors) }
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var description by remember(line.id) { mutableStateOf(line.description) }
    var quantity by remember(line.id) { mutableStateOf(ShoppingLine.text(line.quantity)) }
    var unit by remember(line.id) { mutableStateOf(line.unit) }
    var floor by remember(line.id) { mutableStateOf(parts.first) }
    var note by remember(line.id) { mutableStateOf(parts.second) }
    var delivery by remember(line.id) { mutableStateOf(line.delivery) }
    var neededBy by remember(line.id) { mutableStateOf(line.neededBy) }
    var photoId by remember(line.id) { mutableStateOf(line.photoFileId) }
    var units by remember { mutableStateOf(false) }
    val parsed = FuelReceiptDraft.number(quantity)?.takeIf { it > 0 }
    val valid = description.isNotBlank() && parsed != null
    val current = { line.copy(description = description.trim(), quantity = parsed ?: line.quantity, unit = unit, deliveryMode = delivery, neededBy = neededBy,
        photoFileId = photoId).withNote(floor, note) }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri ->
        if (uri == null || onPhoto == null) return@rememberLauncherForActivityResult
        scope.launch {
            val bytes = withContext(Dispatchers.IO) {
                runCatching { context.contentResolver.openInputStream(uri)?.use { it.readBytes() } }.getOrNull()?.let(Images::preparePhoto)
            }
            if (bytes != null) withContext(Dispatchers.IO) { onPhoto?.invoke(bytes, current()) }?.let { photoId = it }
        }
    }
    fun step(delta: Double) {
        quantity = ShoppingLine.text(maxOf(1.0, Math.round(((parsed ?: line.quantity) + delta) * 1000) / 1000.0))
    }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 24.dp).navigationBarsPadding().imePadding()
            .testTag("shoppingSheet"), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text(if (line.draft) "Noch nicht angefordert" else "Position, ${line.statusText}", style = MaterialTheme.typography.titleLarge)
            OutlinedTextField(description, { description = it.take(300) }, label = { Text("Material") }, enabled = canEdit, modifier = Modifier.fillMaxWidth())
            line.articleNumber?.let { Secondary("Art.-Nr. $it") }
            Row(verticalAlignment = Alignment.CenterVertically) {
                OutlinedTextField(quantity, { quantity = it.take(10) }, label = { Text("Menge") }, singleLine = true, enabled = canEdit,
                    textStyle = MaterialTheme.typography.bodyLarge.copy(fontFeatureSettings = tabular),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal), modifier = Modifier.weight(1f).testTag("shoppingEditQuantity"))
                IconButton(onClick = { step(-1.0) }, enabled = canEdit && (parsed ?: 1.0) > 1) { Icon(Icons.Filled.Remove, "Weniger") }
                IconButton(onClick = { step(1.0) }, enabled = canEdit) { Icon(Icons.Filled.Add, "Mehr") }
                Box {
                    AssistChip(onClick = { if (canEdit) units = true }, label = { Text(unit) }, enabled = canEdit,
                        trailingIcon = { Icon(Icons.Filled.ArrowDropDown, "Einheit wählen", Modifier.size(18.dp)) })
                    DropdownMenu(units, { units = false }) {
                        ShoppingUnits.choices(unit).forEach { choice ->
                            DropdownMenuItem(text = { Text(choice) }, onClick = { unit = choice; units = false },
                                leadingIcon = if (choice == unit) ({ Icon(Icons.Filled.Check, null) }) else null)
                        }
                    }
                }
            }
            if (canEdit) {
                Text("Geschoss", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                FloorChips(floors, floor, onSelect = { floor = it })
            } else floor?.let { Secondary("Geschoss $it") }
            Text("Lieferart", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
            if (!canEdit) Secondary(delivery.title) else SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().testTag("shoppingDelivery")) {
                MaterialDeliveryMode.entries.forEachIndexed { index, mode ->
                    SegmentedButton(selected = delivery == mode, onClick = { if (canEdit) delivery = mode },
                        shape = SegmentedButtonDefaults.itemShape(index, MaterialDeliveryMode.entries.size), modifier = Modifier.heightIn(min = 48.dp)) {
                        Text(mode.shortTitle, maxLines = 1)
                    }
                }
            }
            if (canEdit) DateField("Benötigt bis (optional)", neededBy) { neededBy = it }
            else neededBy?.let { Secondary("Benötigt bis ${runCatching { java.time.LocalDate.parse(it).format(java.time.format.DateTimeFormatter.ofPattern("dd.MM.yyyy")) }.getOrDefault(it)}") }
            OutlinedTextField(note, { note = it.take(400) }, label = { Text("Bemerkung (optional)") }, enabled = canEdit, modifier = Modifier.fillMaxWidth())
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (photoId != null) {
                    Icon(Icons.Outlined.AddPhotoAlternate, null, tint = tones.success)
                    Text("Foto angehängt", modifier = Modifier.padding(start = 8.dp).weight(1f))
                    if (canEdit) TextButton(onClick = { photoId = null }, modifier = Modifier.testTag("shoppingPhotoRemove")) { Text("Entfernen", color = tones.danger) }
                } else if (canEdit && onPhoto != null) {
                    OutlinedButton(onClick = { picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                        modifier = Modifier.testTag("shoppingPhotoAdd")) {
                        Icon(Icons.Outlined.AddPhotoAlternate, null)
                        Spacer(Modifier.width(8.dp))
                        Text("Foto hinzufügen (optional)")
                    }
                }
            }
            if (!line.draft) {
                Text("Verlauf", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(tones.card).padding(12.dp).testTag("shoppingHistory"),
                    verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    line.timeline.forEach { step ->
                        Column {
                            Row {
                                Text(step.title, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
                                Text(step.atText, style = MaterialTheme.typography.bodySmall.copy(fontFeatureSettings = tabular), color = tones.textSecondary)
                            }
                            step.detail?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
                        }
                    }
                }
            }
            if (onRequestAgain != null) OutlinedButton(onClick = onRequestAgain, modifier = Modifier.fillMaxWidth().testTag("shoppingRequestAgain")) {
                Icon(Icons.Outlined.Replay, null)
                Spacer(Modifier.width(8.dp))
                Text("Erneut anfordern")
            }
            Row(Modifier.fillMaxWidth().padding(bottom = 16.dp), verticalAlignment = Alignment.CenterVertically) {
                if (canRemove) TextButton(onClick = onRemove, modifier = Modifier.testTag("shoppingWithdraw")) {
                    Text(if (line.canWithdraw) "Zurückziehen" else "Entfernen", color = tones.danger)
                }
                Spacer(Modifier.weight(1f))
                TextButton(onClick = onDismiss) { Text(if (canEdit) "Abbrechen" else "Schließen") }
                if (canEdit) Button(onClick = { onSave(current()) }, enabled = valid, modifier = Modifier.padding(start = 8.dp).testTag("shoppingEditSave")) {
                    Text("Speichern")
                }
            }
        }
    }
}

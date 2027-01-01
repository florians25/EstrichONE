package de.estrichone.android.ui

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.ExperimentalFoundationApi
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
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.text.KeyboardActions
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
import androidx.compose.material.icons.outlined.Star
import androidx.compose.material.icons.outlined.Replay
import androidx.compose.material3.AssistChip
import androidx.compose.material3.Checkbox
import androidx.compose.material3.DockedSearchBar
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ListItem
import androidx.compose.material3.ListItemDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.ModalBottomSheet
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
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import de.estrichone.core.MaterialEntryParser
import de.estrichone.core.MaterialEntry
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.input.ImeAction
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
import de.estrichone.core.MaterialGroup
import de.estrichone.core.MaterialMerchants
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
import de.estrichone.core.materialMerchants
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
    /** Vorbelegter Text im Eingabefeld. */
    var text: String = ""

    /** Vorgewählte Materialgruppe. */
    var group: String = MaterialGroup.OTHER
}

/** Ziffern gleich breit (Mengen untereinander). */
private val tabular = "tnum"

/** Materialbedarf einer Bauakte: Zeilen, Artikel, Speichern. */
private class ShoppingList(val session: de.estrichone.android.Session, val bauakteId: String) {
    val recorder = ShoppingListRecorder(session.store)
    var catalog by mutableStateOf(recorder.cachedCatalog())
    var recents by mutableStateOf(recorder.recents())
    var revision by mutableStateOf(0)
    var merchants by mutableStateOf(recorder.merchants())

    /** Gruppen aus den Wertelisten (Sand, Zement, Dämmung, Sonstiges). */
    val groups = MaterialGroup.all(session.service.valueLists())

    /** Gerade eingetippte Händler, noch nicht gespeichert. */
    val typed = mutableStateMapOf<String, String>()

    /** Eben angehakte Positionen bleiben in ihrem Abschnitt stehen, bis der Reiter gewechselt wird. */
    val pinned = mutableStateMapOf<String, ShoppingGroup>()

    fun merchant(line: ShoppingLine): String = typed[line.id] ?: line.orderedFrom.orEmpty()

    /** Getippte Händler speichern; ohne Haken „Bestellt“ entfallen sie. */
    fun saveMerchants(model: AppModel) {
        if (typed.isEmpty()) return
        val current = recorder.lines(bauakteId, server).associateBy { it.id }
        typed.toMap().forEach { (id, text) ->
            val line = current[id]?.takeIf { it.isOrdered }
            val changed = line?.orderedFrom(text)
            if (changed != null && changed != line && save(changed, model)) changed.orderedFrom?.let { merchants = recorder.rememberMerchant(it) }
            typed -= id
        }
    }

    /** Zuletzt geladener Stand vom Server. */
    var server: List<de.estrichone.core.MaterialRequest>? = null

    fun read(text: String, group: MaterialGroup?): MaterialEntry? =
        MaterialEntryParser.single(text, group, groups, recents + catalog?.articles.orEmpty().map { ShoppingSuggestion.of(it) })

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

    /** Erkannte Positionen aus Text oder Diktat auf die Liste setzen. */
    fun add(entries: List<MaterialEntry>, floor: String?) {
        val known = recents + catalog?.articles.orEmpty().map { ShoppingSuggestion.of(it) }
        recorder.setBasket(recorder.basket(bauakteId).added(entries, floor, known), bauakteId)
        entries.forEach { recorder.rememberRecent(it.suggestion(known)) }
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
    list.server = server.value
    val lines by session.local(b.id, list.revision, server.value) { list.recorder.lines(b.id, server.value) }
    LaunchedEffect(b.id, access.canRequest) {
        if (access.canRequest) runCatching { withContext(Dispatchers.IO) { session.api.orderCatalog() } }.getOrNull()?.let {
            list.recorder.rememberCatalog(it)
            list.catalog = it
        }
        if (access.canManage) runCatching { withContext(Dispatchers.IO) { session.api.materialMerchants() } }.getOrNull()?.let {
            list.recorder.setMerchants(it)
            list.merchants = it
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
 * Vollbild-Ansicht „Material“ einer Bauakte (aus „Erfassen“, „Heute“ und der Bauakte) mit zwei Reitern. „Anfordern“: oben die Gruppe
 * (Sand, Zement, Dämmung, Sonstiges) und die freie Eingabe mit Diktat, darunter „Ihre Liste“ mit Menge und Einheit, einmal Lieferart und Termin für alle Positionen und unten der große
 * Knopf „Anfordern“ (Outbox, auch ohne Verbindung). Artikel aus dem Stamm und „Letzte Anforderung übernehmen“ stehen nachrangig darunter.
 * „Stand“: angeforderte Positionen
 * nach Stand; das Büro hakt „Bestellt“ an und trägt bei Bedarf den Händler ein. Antippen öffnet die Bearbeitung, wischen und langes Drücken bieten die übrigen Aktionen. Auf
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
    val inputText = rememberSaveable { mutableStateOf(ShoppingPreset.text) }
    val inputKey = rememberSaveable { mutableStateOf(ShoppingPreset.group) }
    val inputQuantity = rememberSaveable { mutableStateOf<Double?>(null) }
    val inputUnit = rememberSaveable { mutableStateOf<String?>(null) }
    val input = remember { MaterialInput(inputText, inputKey, inputQuantity, inputUnit) }
    val drafts = ShoppingOverview.draftCount(lines)
    val sections = ShoppingOverview.sections(lines, list.pinned.toMap())
    // „Alle anzeigen“ beginnt mit dem Stand, solange nichts auf der Liste steht; sonst „Anfordern“.
    var tab by remember { mutableStateOf(if (!focus && lines.isNotEmpty() && drafts == 0) MaterialTab.Status else MaterialTab.Request) }
    LaunchedEffect(tab) {
        list.saveMerchants(model)
        list.pinned.clear()
    }
    DisposableEffect(list) { onDispose { list.saveMerchants(model) } }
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
    val addEntry = {
        input.entry(list)?.let {
            list.add(listOf(it), floor)
            input.clear()
            haptics.performHapticFeedback(HapticFeedbackType.Confirm)
        }
        Unit
    }
    val requestAll = {
        list.saveMerchants(model)
        if (input.isPending(list)) addEntry()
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
                list.saveMerchants(model)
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
        val count = drafts + if (input.isPending(list)) 1 else 0
        if (access.canRequest && count > 0 && !searching && (tab == MaterialTab.Request || isTabletLayout())) SendBar(count, requestAll)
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
                                    if (line.draft) DraftRow(line, list.takeIf { access.canManage }, onChange = { list.save(it, model) }, onEdit = { editing = line }, onDelete = { list.delete(line, model) })
                                    else {
                                        val editable = access.canRequest && line.canChange(access.canManage)
                                        ShoppingRow(line, list, editable = editable, decides = access.canManage && !line.locked, deletable = access.canRequest && line.canRemove(access.canManage),
                                            onChange = {
                                                if (it.isChecked && !line.isChecked) haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                                                if (it.status != line.status && line.id !in list.pinned) list.pinned[line.id] = line.group
                                                list.save(it, model)
                                            },
                                            onEdit = { editing = line }, onDelete = { list.delete(line, model) },
                                            onRequestAgain = if (access.canRequest) ({ list.requestAgain(line, model); tab = MaterialTab.Request }) else null)
                                    }
                                }
                            }
                        }
                    }
                    val hint = if (access.canManage && section.group == ShoppingGroup.Requested) "Bestelltes anhaken und bei Bedarf den Händler eintragen."
                        else if (access.canRequest) section.group.hint.takeIf { section.group != ShoppingGroup.Open } else if (section == sections.last()) "Nur Ansicht. Anfordern dürfen Sie in dieser Bauakte nicht." else null
                    if (hint != null) item(key = "hint-${section.group}") { Secondary(hint, Modifier.padding(horizontal = 4.dp, vertical = 6.dp)) }
                }
            }
            val requested = sections.filter { it.group != ShoppingGroup.Open }
            val open = sections.filter { it.group == ShoppingGroup.Open }
            val entry: LazyListScope.() -> Unit = {
                item(key = "entry") { MaterialEntryCard(list, input, floor, floors, { floor = it }, addEntry) }
                rows(open)
                if (drafts > 0) item(key = "options") { BasketOptions(lines.filter { it.draft }, list) }
                item(key = "more") { MoreMaterial(list, lines) { searching = true } }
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
                        if (searching) search() else LazyColumn(contentPadding = listPadding, modifier = Modifier.fillMaxWidth()) { entry() }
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
                    if (searching) search() else LazyColumn(contentPadding = listPadding, modifier = Modifier.fillMaxWidth()) {
                        if (tab == MaterialTab.Request) entry() else state()
                    }
                }
            }
        }
    }
    editing?.let { line ->
        ShoppingLineSheet(line, floors, canRemove = access.canRequest && line.canRemove(access.canManage),
            canEdit = access.canRequest && line.canChange(access.canManage),
            merchants = list.merchants.takeIf { access.canManage && !line.locked },
            onSave = {
                if (!line.draft && it.status != line.status && line.id !in list.pinned) list.pinned[line.id] = line.group
                list.typed -= line.id
                if (list.save(it, model)) it.orderedFrom?.let { name -> list.merchants = list.recorder.rememberMerchant(name) }
                editing = null
            }, onRemove = { list.delete(line, model); editing = null },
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
                Text(if (count == 1) "Anfordern" else "$count Positionen anfordern", style = MaterialTheme.typography.titleMedium)
            }
        }
    }
}

/** Eingabe der nächsten Position; [quantity] und [unit] nur, wenn von Hand gewählt, sonst aus dem Text bzw. der Gruppe. */
private class MaterialInput(text: androidx.compose.runtime.MutableState<String>, key: androidx.compose.runtime.MutableState<String>,
                            quantity: androidx.compose.runtime.MutableState<Double?>, unit: androidx.compose.runtime.MutableState<String?>) {
    var text by text
    var key by key
    var quantity by quantity
    var unit by unit

    fun group(list: ShoppingList): MaterialGroup = list.groups.firstOrNull { it.key == key } ?: list.groups.first()

    /** Position, wie sie auf die Liste kommt. */
    fun entry(list: ShoppingList): MaterialEntry? = list.read(text, group(list))?.let { MaterialEntry(quantity ?: it.quantity, unit ?: it.unit, it.name) }

    /** Eingetippt, aber noch nicht auf der Liste: „Anfordern“ nimmt die Position mit. */
    fun isPending(list: ShoppingList) = text.isNotBlank() && entry(list) != null

    /** Neue Menge oder Einheit im Text ersetzt die Auswahl von Hand. */
    fun type(value: String, list: ShoppingList) {
        val before = list.read(text, group(list))
        val now = list.read(value, group(list))
        if (now != null && now.quantity != 1.0 && now.quantity != before?.quantity) quantity = null
        if (now?.unit != null && now.unit != group(list).unit && now.unit != before?.unit) unit = null
        text = value
    }

    fun clear() {
        text = ""
        quantity = null
        unit = null
    }
}

/**
 * „Was wird gebraucht?“: Gruppe antippen, Material tippen oder diktieren, Menge und Einheit daneben. Die Eingabetaste, „Auf die Liste“ oder das
 * Ende des Diktats legen die eine Position auf die Liste. Darunter das Geschoss für neue Positionen.
 */
@Composable
private fun MaterialEntryCard(list: ShoppingList, input: MaterialInput, floor: String?, floors: List<String>, onFloor: (String?) -> Unit, onAdd: () -> Unit) {
    val group = input.group(list)
    val entry = input.entry(list)
    SectionHeader("Was wird gebraucht?")
    SectionCard(padding = PaddingValues(16.dp)) {
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            GroupTabs(list.groups, group) { input.key = it.key }
            OutlinedTextField(input.text, { value -> if (value.endsWith("\n")) onAdd() else input.type(value.take(300), list) }, maxLines = 4,
                placeholder = { Text(group.placeholder) }, textStyle = MaterialTheme.typography.bodyLarge,
                shape = RoundedCornerShape(16.dp),
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences),
                trailingIcon = { DictationButton { spoken -> input.type(appendDictation(input.text, spoken), list); onAdd() } },
                modifier = Modifier.fillMaxWidth().semantics { contentDescription = "Material eingeben" }.testTag("materialEntry"))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                AmountField(entry?.quantity ?: input.quantity ?: 1.0, Modifier.weight(1f)) { input.quantity = it }
                UnitField(entry?.unit ?: input.unit ?: group.unit ?: ShoppingUnits.DEFAULT, Modifier.weight(1f)) { input.unit = it }
            }
            Button(onClick = onAdd, enabled = entry != null, modifier = Modifier.fillMaxWidth().heightIn(min = 52.dp).testTag("materialEntryAdd")) {
                Icon(Icons.Filled.Add, null, Modifier.size(20.dp))
                Spacer(Modifier.width(8.dp))
                Text(if (input.text.isBlank() && !group.isFree) "${group.label} auf die Liste" else "Auf die Liste", style = MaterialTheme.typography.titleMedium)
            }
            FloorChoice(floors, floor, onFloor)
        }
    }
}

/** Menge der neuen Position: Minus, Zahl zum Antippen und Überschreiben, Plus. */
@Composable
private fun AmountField(value: Double, modifier: Modifier, onChange: (Double) -> Unit) {
    var focused by remember { mutableStateOf(false) }
    var typed by remember { mutableStateOf("") }
    // Wert von außen geändert (Position übernommen, Menge im Text): die getippte Zahl gilt nicht mehr.
    LaunchedEffect(value) { if (FuelReceiptDraft.number(typed) != value) typed = "" }
    val step = { delta: Double ->
        typed = ""
        onChange(maxOf(1.0, Math.round((value + delta) * 1000) / 1000.0))
    }
    Row(modifier.clip(RoundedCornerShape(16.dp)).background(tones.fill), verticalAlignment = Alignment.CenterVertically) {
        IconButton(onClick = { step(-1.0) }, enabled = value > 1, modifier = Modifier.size(48.dp)) { Icon(Icons.Filled.Remove, "Menge verringern", Modifier.size(18.dp)) }
        // Antippen leert das Feld: „20“ eintippen, ohne die alte Zahl zu löschen.
        androidx.compose.foundation.text.BasicTextField(if (focused && typed.isNotEmpty()) typed else if (focused) "" else ShoppingLine.text(value), { text ->
            typed = text.take(10)
            FuelReceiptDraft.number(typed)?.takeIf { it > 0 }?.let(onChange)
        }, singleLine = true, textStyle = MaterialTheme.typography.bodyLarge.copy(textAlign = TextAlign.Center, fontWeight = FontWeight.SemiBold,
            fontFeatureSettings = tabular, color = MaterialTheme.colorScheme.onSurface), cursorBrush = androidx.compose.ui.graphics.SolidColor(MaterialTheme.colorScheme.primary),
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
            decorationBox = { field ->
                Box(contentAlignment = Alignment.Center) {
                    if (focused && typed.isEmpty()) Text(ShoppingLine.text(value), style = MaterialTheme.typography.bodyLarge, color = tones.textSecondary)
                    field()
                }
            },
            modifier = Modifier.weight(1f).onFocusChanged { typed = ""; focused = it.isFocused }.semantics { contentDescription = "Menge" }.testTag("materialEntryQuantity"))
        IconButton(onClick = { step(1.0) }, modifier = Modifier.size(48.dp)) { Icon(Icons.Filled.Add, "Menge erhöhen", Modifier.size(18.dp)) }
    }
}

/** Einheit der neuen Position als Auswahl, gleich breit wie die Menge. */
@Composable
private fun UnitField(unit: String, modifier: Modifier, onChange: (String) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Box(modifier) {
        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(tones.fill).clickable(onClickLabel = "Einheit wählen") { open = true }
            .heightIn(min = 48.dp).padding(horizontal = 16.dp).testTag("materialEntryUnit"), verticalAlignment = Alignment.CenterVertically) {
            Text(unit, style = MaterialTheme.typography.bodyLarge, maxLines = 1, modifier = Modifier.weight(1f))
            Icon(Icons.Filled.ArrowDropDown, null)
        }
        DropdownMenu(open, { open = false }) {
            ShoppingUnits.choices(unit).forEach { choice ->
                DropdownMenuItem(text = { Text(choice) }, onClick = { open = false; onChange(choice) },
                    leadingIcon = if (choice == unit) ({ Icon(Icons.Filled.Check, null) }) else null)
            }
        }
    }
}

/** Materialgruppen als gleich breite Reiter. */
@Composable
private fun GroupTabs(groups: List<MaterialGroup>, selected: MaterialGroup, onSelect: (MaterialGroup) -> Unit) {
    Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(tones.fill).padding(3.dp).selectableGroup().testTag("materialGroup")) {
        groups.chunked(4).forEach { row ->
            Row(Modifier.fillMaxWidth()) {
                row.forEach { group ->
                    val on = group == selected
                    Box(Modifier.weight(1f).heightIn(min = 48.dp).clip(RoundedCornerShape(10.dp))
                        .background(if (on) MaterialTheme.colorScheme.primary else Color.Transparent)
                        .selectable(on, role = Role.Tab) { onSelect(group) }.padding(horizontal = 2.dp), contentAlignment = Alignment.Center) {
                        Text(group.label, style = MaterialTheme.typography.labelLarge, maxLines = 1, overflow = TextOverflow.Ellipsis,
                            color = if (on) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface)
                    }
                }
                repeat(4.coerceAtMost(groups.size) - row.size) { Spacer(Modifier.weight(1f)) }
            }
        }
    }
}

/** Weitere Wege zur Liste, bewusst nachrangig: Artikel aus dem Stamm und die letzte Anforderung. */
@Composable
private fun MoreMaterial(list: ShoppingList, lines: List<ShoppingLine>, onArticles: () -> Unit) {
    val last = if (lines.any { it.draft }) emptyList() else ShoppingOverview.lastRequest(lines)
    SectionCard(Modifier.padding(top = 16.dp)) {
        if (last.isNotEmpty()) {
            RowItem("Letzte Anforderung übernehmen", icon = Icons.Outlined.Replay, subtitle = if (last.size == 1) "1 Position" else "${last.size} Positionen",
                onClick = { list.change { basket -> last.fold(basket) { all, line -> all.appended(line.copyForRequest()) } } },
                modifier = Modifier.testTag("shoppingRepeatLast"))
            RowDivider()
        }
        RowItem("Aus Artikeln wählen", icon = Icons.Filled.Search, showChevron = true, onClick = onArticles, modifier = Modifier.testTag("materialArticles"))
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
 * Artikelsuche (Material 3, angedockt; über „Aus Artikeln wählen“): Vorschläge aus dem Materialstamm bzw. Lexware Office, zuletzt verwendetes Material oben, der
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
                placeholder = { Text("Artikel suchen") },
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
        Secondary("gilt für neue Positionen", Modifier.padding(start = 12.dp), maxLines = 2)
    }
}

/** Stand als Symbol: Kreis in Akzentfarbe (noch nicht angefordert), Uhr (offen), Kiste (aus Lager), grüner Haken (bestellt), Kreuz (abgelehnt). */
@Composable
internal fun ShoppingStatusIcon(line: ShoppingLine, modifier: Modifier = Modifier) {
    val (icon, tint) = when (line.group) {
        ShoppingGroup.Open -> Icons.Outlined.Circle to MaterialTheme.colorScheme.primary
        ShoppingGroup.Requested -> Icons.Outlined.Schedule to tones.textTertiary
        ShoppingGroup.InProgress -> Icons.Outlined.Inventory2 to MaterialTheme.colorScheme.primary
        ShoppingGroup.Ordered, ShoppingGroup.Delivered -> Icons.Filled.CheckCircle to tones.success
        ShoppingGroup.Rejected -> Icons.Outlined.Cancel to tones.danger
    }
    Icon(icon, null, tint = tint, modifier = modifier)
}

/** Kästchen „Bestellt“ hinter einer Position; die ganze Fläche ist antippbar. */
@Composable
internal fun OrderedCheck(name: String, checked: Boolean, enabled: Boolean = true, onChange: (Boolean) -> Unit) {
    Row(Modifier.clip(RoundedCornerShape(8.dp)).toggleable(checked, enabled = enabled, role = Role.Checkbox, onValueChange = onChange)
        .heightIn(min = 48.dp).padding(end = 8.dp).semantics { contentDescription = "$name: Bestellt" }.testTag("materialOrdered"),
        verticalAlignment = Alignment.CenterVertically) {
        Checkbox(checked, onCheckedChange = null, enabled = enabled, modifier = Modifier.padding(end = 10.dp))
        Text("Bestellt", style = MaterialTheme.typography.titleSmall, color = MaterialTheme.colorScheme.onSurface, maxLines = 1)
    }
}

/** „Bestellt bei“: freier Text, darunter höchstens drei zuletzt eingetragene Händler zum Antippen ([suggests]: auch ohne Eingabe). */
@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun MerchantField(name: String, text: String, merchants: List<String>, suggests: Boolean, onText: (String) -> Unit, onDone: () -> Unit,
                           modifier: Modifier = Modifier, enabled: Boolean = true) {
    val focus = LocalFocusManager.current
    var focused by remember { mutableStateOf(false) }
    val matches = if (focused || (suggests && text.isBlank())) MaterialMerchants.matches(merchants, text) else emptyList()
    Column(modifier.fillMaxWidth()) {
        OutlinedTextField(text, { onText(it.take(200)) }, label = { Text("Bestellt bei (optional)") }, singleLine = true, enabled = enabled,
            shape = RoundedCornerShape(12.dp), keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Done),
            keyboardActions = KeyboardActions(onDone = { focus.clearFocus() }),
            modifier = Modifier.fillMaxWidth().onFocusChanged {
                if (focused && !it.isFocused) onDone()
                focused = it.isFocused
            }.semantics { contentDescription = "$name: Bestellt bei" }.testTag("materialMerchant"))
        if (matches.isNotEmpty()) FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            matches.forEach { merchant ->
                AssistChip(onClick = {
                    onText(merchant)
                    focus.clearFocus()
                    onDone()
                }, label = { Text(merchant, maxLines = 1, overflow = TextOverflow.Ellipsis) }, enabled = enabled, modifier = Modifier.heightIn(min = 40.dp)
                    .semantics { contentDescription = "Bestellt bei $merchant" })
            }
        }
    }
}

/** Büro: Kästchen „Bestellt“ mit dem Händler darunter, ausnahmsweise „Aus Lager“; bei anderem Stand „Wieder öffnen“. */
@Composable
internal fun MaterialDecision(name: String, status: MaterialRequestStatus, merchant: String, merchants: List<String>, suggests: Boolean, enabled: Boolean = true,
                              onMerchant: (String) -> Unit, onDone: () -> Unit, onDecide: (MaterialRequestStatus) -> Unit) {
    val ordered = status == MaterialRequestStatus.Ordered
    if (!ordered && status != MaterialRequestStatus.Requested) {
        TextButton(onClick = { onDecide(MaterialRequestStatus.Requested) }, enabled = enabled, contentPadding = PaddingValues(horizontal = 0.dp),
            modifier = Modifier.heightIn(min = 44.dp).testTag("materialReopen")) { Text("Wieder öffnen") }
        return
    }
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
        OrderedCheck(name, ordered, enabled) { onDecide(if (it) MaterialRequestStatus.Ordered else MaterialRequestStatus.Requested) }
        if (!ordered) TextButton(onClick = { onDecide(MaterialRequestStatus.FromStock) }, enabled = enabled, contentPadding = PaddingValues(start = 12.dp),
            modifier = Modifier.heightIn(min = 48.dp).testTag("materialFromStock")) { Text("Aus Lager", maxLines = 1) }
    }
    if (ordered) MerchantField(name, merchant, merchants, suggests, onMerchant, onDone, Modifier.padding(bottom = 8.dp), enabled)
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

/**
 * Position auf „Ihrer Liste“: Material und Zusatz über die ganze Breite (Antippen bearbeitet), darunter Menge und Einheit, im Büro ([office])
 * auch „Bestellt“ mit Händler. Wischen entfernt.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun DraftRow(line: ShoppingLine, office: ShoppingList?, onChange: (ShoppingLine) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit) {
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
                    line.metaText(merchant = office == null)?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
                }
                Icon(Icons.Outlined.Edit, null, Modifier.padding(start = 8.dp).size(18.dp), tint = MaterialTheme.colorScheme.primary)
            }
            val model = LocalModel.current
            // Schmale Anzeige oder große Schrift: das Kästchen in die nächste Zeile.
            FlowRow(Modifier.fillMaxWidth().padding(top = 4.dp), horizontalArrangement = Arrangement.SpaceBetween) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    QuantityStepper(line, onChange)
                    UnitChip(line, onChange)
                }
                if (office != null) OrderedCheck(line.description, line.isOrdered) { onChange(line.ordered(it)) }
            }
            if (office != null && line.isOrdered) MerchantField(line.description, office.merchant(line), office.merchants, suggests = true,
                onText = { office.typed[line.id] = it }, onDone = { office.saveMerchants(model) }, modifier = Modifier.padding(bottom = 8.dp))
        }
    }
}

/**
 * Angeforderte Position: links das Symbol des Stands, daneben Material und Zusatz, rechts die Menge. Das Büro ([decides]) erledigt sie in der
 * Zeile mit dem Kästchen „Bestellt“ (mit Händler) oder „Aus Lager“, auch durch Wischen nach rechts; nach links wischen entfernt. Antippen öffnet die Bearbeitung,
 * langes Drücken bietet dieselben Schritte.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun ShoppingRow(line: ShoppingLine, list: ShoppingList, editable: Boolean, decides: Boolean, deletable: Boolean, onChange: (ShoppingLine) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit,
                        onRequestAgain: (() -> Unit)? = null) {
    var menu by remember { mutableStateOf(false) }
    val model = LocalModel.current
    val meta = line.metaText(merchant = !decides)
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
    SwipeToDismissBox(state, enableDismissFromStartToEnd = decides, enableDismissFromEndToStart = deletable, backgroundContent = {
        if (state.dismissDirection == SwipeToDismissBoxValue.EndToStart) DeleteBackground()
        else Box(Modifier.fillMaxSize().background(if (line.isChecked) tones.textTertiary else tones.success).padding(horizontal = 24.dp),
            contentAlignment = Alignment.CenterStart) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(if (line.isChecked) Icons.AutoMirrored.Filled.Undo else Icons.Filled.Check, null, tint = Color.White)
                Spacer(Modifier.width(8.dp))
                Text(if (line.isChecked) "Wieder öffnen" else "Bestellt", color = Color.White, fontWeight = FontWeight.SemiBold)
            }
        }
    }) {
        Box {
            ListItem(
                headlineContent = {
                    Text(line.description, color = if (line.isChecked) tones.textSecondary else MaterialTheme.colorScheme.onSurface)
                },
                supportingContent = if (meta != null || decides) ({
                    Column {
                        meta?.let { Text(it, maxLines = 2, overflow = TextOverflow.Ellipsis) }
                        if (decides) MaterialDecision(line.description, line.status, list.merchant(line), list.merchants, suggests = line.id in list.pinned,
                            onMerchant = { list.typed[line.id] = it }, onDone = { list.saveMerchants(model) }) { onChange(line.deciding(it)) }
                    }
                }) else null,
                // Mit dem Kästchen „Bestellt“ in der Zeile wäre das Symbol doppelt.
                leadingContent = if (decides && (line.status == MaterialRequestStatus.Requested || line.isOrdered)) null else ({
                    ShoppingStatusIcon(line, Modifier.size(24.dp).semantics { contentDescription = line.statusText })
                }),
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
                if (decides) {
                    listOf(MaterialRequestStatus.Requested, MaterialRequestStatus.Ordered, MaterialRequestStatus.FromStock).forEach { status ->
                        DropdownMenuItem(text = { Text(status.siteTitle) }, onClick = { menu = false; onChange(line.deciding(status)) },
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
    merchants: List<String>? = null, onRequestAgain: (() -> Unit)? = null, onPhoto: ((ByteArray, ShoppingLine) -> String?)? = null, onDismiss: () -> Unit,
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
    var ordered by remember(line.id) { mutableStateOf(line.isOrdered) }
    var merchant by remember(line.id) { mutableStateOf(line.orderedFrom.orEmpty()) }
    val decidesOrder = merchants != null && (line.isOrdered || line.status == MaterialRequestStatus.Requested)
    var units by remember { mutableStateOf(false) }
    val parsed = FuelReceiptDraft.number(quantity)?.takeIf { it > 0 }
    val valid = description.isNotBlank() && parsed != null
    val current = { line.copy(description = description.trim(), quantity = parsed ?: line.quantity, unit = unit, deliveryMode = delivery, neededBy = neededBy,
        photoFileId = photoId).withNote(floor, note).let { if (decidesOrder) it.ordered(ordered).run { if (ordered) orderedFrom(merchant) else this } else it } }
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
            if (decidesOrder) {
                OrderedCheck(description, ordered) { ordered = it }
                if (ordered) MerchantField(description, merchant, merchants.orEmpty(), suggests = true, onText = { merchant = it }, onDone = {})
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

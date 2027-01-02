package de.estrichone.android.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Group
import androidx.compose.material.icons.outlined.Refresh
import androidx.compose.material.icons.outlined.TaskAlt
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.android.AppModel
import de.estrichone.android.Session
import de.estrichone.core.Dates
import de.estrichone.core.PieceworkCare
import de.estrichone.core.PieceworkEntry
import de.estrichone.core.PieceworkSiteDay
import de.estrichone.core.PieceworkState
import de.estrichone.core.Timesheet
import de.estrichone.core.TimesheetAction
import de.estrichone.core.TimesheetEditing
import de.estrichone.core.TimesheetInputException
import de.estrichone.core.TimesheetMath
import de.estrichone.core.TimesheetMonth
import de.estrichone.core.TimesheetRow
import de.estrichone.core.TimesheetStatus
import de.estrichone.core.initials
import de.estrichone.core.saveTimesheet
import de.estrichone.core.timesheet
import de.estrichone.core.timesheetWorkflow
import de.estrichone.core.timesheets
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.time.LocalDate

/**
 * Daten der Akkordpflege (wie PieceworkModel auf iOS): alle übergebenen und gepflegten Stundenzettel eines Monats. Gespeichert wird
 * nacheinander und immer auf den neuesten Stand eines Stundenzettels, damit schnelle Eingaben sich nicht überholen.
 */
class PieceworkModel(private val session: Session, private val app: AppModel) {
    var month by mutableStateOf(TimesheetMonth.standard(LocalDate.now(Dates.zone)))
        private set
    var load by mutableStateOf<Load<List<Timesheet>>>(Load.Loading)
        private set
    var isSaving by mutableStateOf(false)
        private set
    /** Eingebaute Fläche laut Tagesbericht, Schlüssel „Bauakte|Tag“. */
    private var reported = emptyMap<String, Double>()
    private val order = Mutex()

    val sheets: List<Timesheet> get() = (load as? Load.Done)?.value.orEmpty()
    val open: List<Timesheet> get() = sheets.filter { it.status == TimesheetStatus.Piecework }
    val done: List<Timesheet> get() = sheets.filter { it.status == TimesheetStatus.PieceworkDone }
    val siteDays: List<PieceworkSiteDay> get() = PieceworkCare.siteDays(open)

    fun sheet(id: String): Timesheet? = sheets.firstOrNull { it.id == id }
    fun siteDay(id: String): PieceworkSiteDay? = siteDays.firstOrNull { it.id == id }
    fun rows(sheet: Timesheet): List<TimesheetRow> = TimesheetEditing.rows(sheet)
    fun summary(sheet: Timesheet) = PieceworkCare.summary(rows(sheet), sheet.pieceRate)
    fun reportedArea(row: TimesheetRow): Double? = row.bauakteId?.let { reported["$it|${row.date}"] }

    /** Kolleginnen und Kollegen auf derselben Baustelle am selben Tag. */
    fun colleagues(sheet: Timesheet, row: TimesheetRow): List<Timesheet> {
        val key = PieceworkCare.siteKey(row) ?: return emptyList()
        return open.filter { other -> other.id != sheet.id && rows(other).any { it.date == row.date && it.minutes > 0 && PieceworkCare.siteKey(it) == key } }
    }

    fun change(month: TimesheetMonth) {
        this.month = month
        load = Load.Loading
    }

    suspend fun refresh() {
        val wanted = month
        val result = attempt {
            coroutineScope {
                val ids = session.api.timesheets(wanted).filter { it.status == TimesheetStatus.Piecework || it.status == TimesheetStatus.PieceworkDone }.mapNotNull { it.timesheetId }
                ids.map { async { session.api.timesheet(it) } }.awaitAll().sortedBy { it.employeeName }
            }
        }
        // Inzwischen ein anderer Monat gewählt: Ergebnis verwerfen.
        if (wanted != month) return
        if (result is Load.Failed && load is Load.Done) app.error(result.message) else load = result
        reported = open.flatMap { sheet -> sheet.days.mapNotNull { it.bauakteId } }.toSet().flatMap { id ->
            session.service.diary(id).mapNotNull { entry -> entry.day?.let { "$id|$it" to entry.journal.totalArea }?.takeIf { it.second > 0 } }
        }.groupBy({ it.first }, { it.second }).mapValues { it.value.sum() }
    }

    /** Tage eines Stundenzettels sichern; [rate] setzt den Akkordsatz des Monats. */
    suspend fun save(id: String, entries: Map<String, PieceworkEntry>, rate: Double? = null): Boolean = order.withLock {
        val sheet = sheet(id) ?: return false
        val request = try { TimesheetEditing.saveRequest(sheet, PieceworkCare.apply(entries, rows(sheet)), rate?.let { TimesheetMath.number(it) }) } catch (e: TimesheetInputException) {
            app.error(e.message.orEmpty())
            return false
        }
        isSaving = true
        val result = attempt { session.api.saveTimesheet(id, request) }
        when (result) {
            is Load.Done -> replace(result.value)
            is Load.Failed -> {
                app.error(result.message)
                // Neuer Stand vom Server, damit ein zweiter Versuch gelingt.
                (attempt { session.api.timesheet(id) } as? Load.Done)?.let { replace(it.value) }
            }
            Load.Loading -> Unit
        }
        isSaving = false
        return result is Load.Done
    }

    /** Fertig: zurück an das Büro. */
    suspend fun finish(id: String): Boolean = order.withLock {
        isSaving = true
        val result = attempt { session.api.timesheetWorkflow(id, TimesheetAction.Return) }
        isSaving = false
        if (result is Load.Done) { replace(result.value); app.message(TimesheetAction.Return.doneText) }
        if (result is Load.Failed) app.error(result.message)
        return result is Load.Done
    }

    fun adopt(sheet: Timesheet) = session.scope.launch {
        val entries = PieceworkCare.suggestions(rows(sheet), sheet.pieceRate)
        if (save(sheet.id, entries)) app.message(if (entries.size == 1) "1 Vorschlag übernommen" else "${entries.size} Vorschläge übernommen")
    }

    fun launch(action: suspend () -> Unit) = session.scope.launch { action() }

    private fun replace(sheet: Timesheet) { (load as? Load.Done)?.let { done -> load = Load.Done(done.value.map { if (it.id == sheet.id) sheet else it }) } }
}

/** Ein gemeinsames Modell für alle Seiten der Akkordpflege, solange die Anmeldung besteht. */
@Composable
private fun rememberPiecework(): PieceworkModel {
    val session = LocalSession.current
    val app = LocalModel.current
    val model = remember(session) { session.memo.getOrPut("piecework") { PieceworkModel(session, app) } as PieceworkModel }
    LaunchedEffect(model, model.month, model.load is Load.Loading) { if (model.load is Load.Loading) model.refresh() }
    return model
}

/** Lädt beim ersten Öffnen neu, zeigt bis dahin den letzten Stand. */
@Composable
private fun PieceworkState(model: PieceworkModel, content: @Composable () -> Unit) = LoadView(model.load, onRetry = { model.launch { model.refresh() } }, screen = "Akkordpflege", content = content)

private val PieceworkState.tone: Tone
    get() = when (this) {
        PieceworkState.Done -> Tone.Green
        PieceworkState.Suggestion -> Tone.Amber
        PieceworkState.MissingArea, PieceworkState.None -> Tone.Grey
    }

/** Akkordpflege: übergebene Stundenzettel je Mitarbeiter oder je Baustelle; auf dem Tablet links die Liste, rechts die Tage als Tabelle. */
@Composable
fun PieceworkScreen() {
    val model = rememberPiecework()
    val nav = LocalNav.current
    var sites by rememberSaveable { mutableStateOf(false) }
    var selectedSheet by rememberSaveable { mutableStateOf<String?>(null) }
    var selectedSite by rememberSaveable { mutableStateOf<String?>(null) }
    var menu by remember { mutableStateOf(false) }
    val sheetId = selectedSheet?.takeIf { model.sheet(it) != null } ?: (model.open.firstOrNull() ?: model.done.firstOrNull())?.id
    val siteDays = model.siteDays
    val siteId = selectedSite?.takeIf { id -> siteDays.any { it.id == id } } ?: siteDays.firstOrNull()?.id
    val switch: @Composable () -> Unit = {
        SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
            SegmentedButton(selected = !sites, onClick = { sites = false }, shape = segmentShape(0, 2)) { Text("Mitarbeiter", maxLines = 1) }
            SegmentedButton(selected = sites, onClick = { sites = true }, shape = segmentShape(1, 2), modifier = Modifier.testTag("pieceworkSites")) { Text("Baustellen", maxLines = 1) }
        }
    }
    val empty: @Composable () -> Unit = { EmptyState(Icons.Outlined.TaskAlt, "Nichts zu pflegen", "Für ${model.month.title} hat das Büro noch keinen Stundenzettel übergeben.") }
    val noSite: @Composable () -> Unit = { EmptyState(Icons.Outlined.Apartment, "Keine Baustelle offen", "In den übergebenen Stundenzetteln steht keine Baustelle mit Fläche.") }
    ScreenScaffold("Akkordpflege", actions = {
        Box {
            IconButton(onClick = { menu = true }, modifier = Modifier.testTag("pieceworkMenu")) { Icon(Icons.Filled.MoreVert, "Aktionen") }
            DropdownMenu(menu, { menu = false }) {
                DropdownMenuItem(text = { Text("Neu laden") }, leadingIcon = { Icon(Icons.Outlined.Refresh, null) }, onClick = { menu = false; model.launch { model.refresh() } })
                if (!sites && sheetId != null) DropdownMenuItem(text = { Text("Stundenzettel ansehen") }, leadingIcon = { Icon(Icons.Outlined.Description, null) },
                    onClick = { menu = false; nav.push(Route.Timesheet(sheetId)) })
            }
        }
    }) { padding ->
        BoxWithConstraints(Modifier.fillMaxSize()) {
            val wide = maxWidth >= 900.dp
            val side = if (wide) PaddingValues(start = 16.dp, end = 16.dp, top = padding.calculateTopPadding() + 8.dp, bottom = padding.calculateBottomPadding() + 24.dp) else padding.content()
            val list: @Composable (Modifier) -> Unit = { modifier ->
                LazyColumn(modifier.testTag("piecework"), contentPadding = side) {
                    item(key = "head") {
                        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                            MonthBar(model.month) { selectedSheet = null; selectedSite = null; model.change(it) }
                            switch()
                            if (!wide) MetricBar(listOf("${model.open.size}" to "zu pflegen", "${model.done.size}" to "gepflegt",
                                "${TimesheetMath.number(model.sheets.sumOf { model.summary(it).done }, 0)} €" to "Akkord"))
                        }
                    }
                    if (model.load !is Load.Done || model.sheets.isEmpty()) item(key = "state") { PieceworkState(model, empty) }
                    else if (!sites) {
                        listOf("Zu pflegen" to model.open, "Gepflegt" to model.done).filter { it.second.isNotEmpty() }.forEach { (title, people) ->
                            item(key = title) { SectionHeader(title) }
                            itemsIndexed(people, key = { _, sheet -> sheet.id }) { index, sheet ->
                                val sums = model.summary(sheet)
                                val isOpen = sheet.status == TimesheetStatus.Piecework
                                CardSlot(index, people.size) {
                                    PersonRow(sheet.employeeName, if (isOpen) Tone.Amber else Tone.Green,
                                        if (!isOpen) "Zurück an das Büro" else PieceworkCare.handedOverText(sheet)?.let { "Übergeben am $it" } ?: "In der Akkordpflege",
                                        selected = wide && sheet.id == sheetId, tag = "piecework-${sheet.employeeName}",
                                        onClick = { if (wide) selectedSheet = sheet.id else nav.push(Route.PieceworkSheet(sheet.id)) }) {
                                        if (isOpen) TextChip(if (sums.open > 0) "${sums.open} offen" else "Vollständig", if (sums.open > 0) Tone.Amber else Tone.Green)
                                        else Amount(sums.done)
                                    }
                                }
                            }
                        }
                    } else if (siteDays.isEmpty()) item(key = "no-site") { noSite() }
                    else siteDays.groupBy { it.date }.forEach { (date, days) ->
                        item(key = date) { SectionHeader(TimesheetEditing.longDayTitle(date)) }
                        itemsIndexed(days, key = { _, day -> day.id }) { index, day ->
                            CardSlot(index, days.size) { SiteRow(day, wide, wide && day.id == siteId) { if (wide) selectedSite = day.id else nav.push(Route.PieceworkSite(day.id)) } }
                        }
                    }
                }
            }
            if (!wide) list(Modifier.readable())
            else Row(Modifier.fillMaxSize()) {
                list(Modifier.width(330.dp).fillMaxHeight())
                Box(Modifier.width(1.dp).fillMaxHeight().background(tones.separator))
                Box(Modifier.weight(1f).fillMaxHeight().padding(top = padding.calculateTopPadding())) {
                    when {
                        model.load !is Load.Done -> Unit
                        !sites && sheetId != null -> key(sheetId) { PieceworkTable(model, sheetId, padding.calculateBottomPadding().value.toInt()) { nav.push(Route.PieceworkDay(sheetId, it)) } }
                        sites && siteId != null -> key(siteId) { PieceworkSiteContent(model, siteId, showsTitle = true) }
                        sites && model.sheets.isNotEmpty() -> noSite()
                    }
                }
            }
        }
    }
}

// Zeilen

@Composable
private fun Amount(value: Double, color: Color = Color.Unspecified) =
    Text(TimesheetMath.money(value), style = MaterialTheme.typography.bodyMedium.tabular, fontWeight = FontWeight.SemiBold, color = color, maxLines = 1)

@Composable
private fun PersonRow(name: String, tone: Tone, detail: String, selected: Boolean = false, tag: String = "", onClick: (() -> Unit)?, trailing: @Composable () -> Unit = {}) {
    Row(Modifier.fillMaxWidth().background(if (selected) tones.infoSoft else Color.Transparent).heightIn(min = 62.dp)
        .then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier).padding(horizontal = 14.dp, vertical = 10.dp)
        .semantics(mergeDescendants = true) { this.selected = selected }.testTag(tag), verticalAlignment = Alignment.CenterVertically) {
        Avatar(initials(name), 42.dp, tone.soft, tone.ink)
        Column(Modifier.weight(1f).padding(horizontal = 12.dp)) {
            Text(name, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            Secondary(detail)
        }
        trailing()
    }
}

@Composable
private fun StateColumn(state: PieceworkState, amount: Double?) {
    Column(horizontalAlignment = Alignment.End, verticalArrangement = Arrangement.spacedBy(3.dp)) {
        amount?.let { Amount(it, if (state == PieceworkState.Suggestion) tones.warning else Color.Unspecified) }
        TextChip(state.title, state.tone)
    }
}

@Composable
private fun SiteRow(day: PieceworkSiteDay, compact: Boolean, selected: Boolean, onClick: () -> Unit) {
    Row(Modifier.fillMaxWidth().background(if (selected) tones.infoSoft else Color.Transparent).heightIn(min = 60.dp).clickable(onClick = onClick).padding(horizontal = 14.dp, vertical = 10.dp)
        .semantics(mergeDescendants = true) { this.selected = selected }.testTag("pieceworkSite-${day.date}"), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(end = 12.dp)) {
            Text(day.site, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            Secondary(listOfNotNull(day.area?.let { "${PieceworkCare.areaText(it)} m²" }, PieceworkCare.workersText(day.members.size)).joinToString(", "))
        }
        StateColumn(day.state, day.amount.takeIf { !compact && day.state == PieceworkState.Done })
    }
}

/** Ergebnis in Markenblau: links die Rechnung, rechts der Betrag. */
@Composable
private fun ResultCard(title: String, detail: String?, amount: Double?, modifier: Modifier = Modifier, onClick: (() -> Unit)? = null) {
    Row(modifier.fillMaxWidth().clip(RoundedCornerShape(CardRadius)).background(tones.brand).then(if (onClick != null) Modifier.clickable(onClickLabel = "Betrag von Hand ändern", onClick = onClick) else Modifier)
        .padding(horizontal = 16.dp, vertical = 13.dp).semantics(mergeDescendants = true) {}, verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(end = 12.dp)) {
            listOfNotNull(title, detail).forEach { Text(it, style = MaterialTheme.typography.bodyMedium, color = Color(0xFFDCECFF)) }
        }
        Text(TimesheetMath.money(amount ?: 0.0), style = MaterialTheme.typography.titleLarge.tabular, fontWeight = FontWeight.Bold, color = Color.White, maxLines = 1)
    }
}

@Composable
private fun NumberField(title: String, unit: String, text: String, tag: String, modifier: Modifier = Modifier, origin: String? = null, onChange: (String) -> Unit) {
    WizardField(title, modifier, origin) {
        OutlinedTextField(text, onChange, Modifier.fillMaxWidth().testTag(tag), singleLine = true, placeholder = { Text("0") }, suffix = { Text(unit) }, isError = TimesheetMath.parseAmount(text).isInvalid,
            textStyle = LocalTextStyle.current.tabular, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal))
    }
}

/** Anzahl mit Minus und Plus. */
@Composable
private fun WorkerStepper(value: Int, onChange: (Int) -> Unit) {
    val shape = RoundedCornerShape(FieldRadius)
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).clip(shape).background(tones.card).border(1.dp, tones.fieldBorder, shape).padding(horizontal = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        @Composable
        fun Step(plus: Boolean) {
            val enabled = if (plus) value < 99 else value > 1
            Box(Modifier.size(44.dp).clip(RoundedCornerShape(10.dp)).background(tones.infoSoft).clickable(enabled = enabled) { onChange(value + if (plus) 1 else -1) }, contentAlignment = Alignment.Center) {
                Icon(if (plus) Icons.Filled.Add else Icons.Filled.Remove, if (plus) "Ein Arbeiter mehr" else "Ein Arbeiter weniger", tint = if (enabled) MaterialTheme.colorScheme.primary else tones.textTertiary)
            }
        }
        Step(false)
        Text("$value", style = MaterialTheme.typography.titleMedium.tabular, textAlign = TextAlign.Center, modifier = Modifier.weight(1f).testTag("pieceworkWorkers"))
        Step(true)
    }
}

/** Betrag von Hand eintragen. */
@Composable
private fun AmountDialog(title: String, initial: Double?, onRecalculate: (() -> Unit)? = null, onDismiss: () -> Unit, onApply: (Double?) -> Unit) {
    var text by remember { mutableStateOf(initial?.let { TimesheetMath.number(it) }.orEmpty()) }
    val parsed = TimesheetMath.parseAmount(text)
    AlertDialog(onDismissRequest = onDismiss, title = { Text(title) }, text = {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(text, { text = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text("Betrag in Euro") }, isError = parsed.isInvalid, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal))
            if (onRecalculate != null) TextButton(onClick = { onDismiss(); onRecalculate() }) { Text("Wieder berechnen") }
        }
    }, confirmButton = { TextButton(onClick = { onDismiss(); onApply(parsed.value) }, enabled = !parsed.isInvalid) { Text("Übernehmen") } },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } })
}

/** Rückfrage vor der Rückgabe, mit Hinweis auf offene Vorschläge. */
@Composable
private fun FinishDialog(model: PieceworkModel, sheetId: String, onDismiss: () -> Unit, onDone: () -> Unit) {
    val open = model.sheet(sheetId)?.let { model.summary(it).open } ?: 0
    ConfirmDialog("Zurück an das Büro geben?", when (open) { 0 -> ""; 1 -> "Es ist noch 1 Tag offen. "; else -> "Es sind noch $open Tage offen. " } + "Danach kann nur noch das Büro den Akkord ändern.",
        "Zurück an das Büro", { model.launch { if (model.finish(sheetId)) onDone() } }, onDismiss, destructive = false)
}

// Mitarbeiter

/** Ein Mitarbeiter auf dem Telefon: Summen, Vorschläge übernehmen, Tage nach Wochen. */
@Composable
fun PieceworkEmployeeScreen(sheetId: String) {
    val model = rememberPiecework()
    val nav = LocalNav.current
    var menu by remember { mutableStateOf(false) }
    var finishes by remember { mutableStateOf(false) }
    val sheet = model.sheet(sheetId)
    ScreenScaffold(sheet?.employeeName ?: "Akkordpflege", actions = {
        Box {
            IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, "Aktionen") }
            DropdownMenu(menu, { menu = false }) {
                DropdownMenuItem(text = { Text("Stundenzettel ansehen") }, leadingIcon = { Icon(Icons.Outlined.Description, null) }, onClick = { menu = false; nav.push(Route.Timesheet(sheetId)) })
            }
        }
    }, bottomBar = {
        if (sheet?.can?.giveBack == true) SaveFooter {
            Button(onClick = { finishes = true }, enabled = !model.isSaving, modifier = Modifier.weight(1f).heightIn(min = 50.dp).testTag("pieceworkFinish")) { Text("Fertig, zurück an das Büro") }
        }
    }) { padding ->
        if (sheet == null) {
            Column(Modifier.padding(padding.content())) { PieceworkState(model) { EmptyState(Icons.Outlined.TaskAlt, "Nicht mehr in der Akkordpflege") } }
            return@ScreenScaffold
        }
        val rows = model.rows(sheet)
        val sums = PieceworkCare.summary(rows, sheet.pieceRate)
        LazyColumn(Modifier.readable().testTag("pieceworkEmployee"), contentPadding = padding.content()) {
            item(key = "head") {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    MetricBar(listOf(TimesheetMath.money(sums.done) to "Akkord", "${PieceworkCare.areaText(sums.doneArea)} m²" to "Fläche", "${sums.open}" to "offen"))
                    if (sheet.can.editPiecework && sums.open > 0) AdoptButton(model, sheet, sums.open, Modifier.fillMaxWidth())
                }
            }
            PieceworkCare.weeks(rows).forEach { week ->
                item(key = "week-${week.number}") {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        SectionHeader(week.title, Modifier.weight(1f))
                        Text(week.rangeText, style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.primary, modifier = Modifier.padding(top = 12.dp, end = 4.dp))
                    }
                }
                itemsIndexed(week.rows, key = { _, row -> row.date }) { index, row ->
                    CardSlot(index, week.rows.size) { DayRow(row, sheet.pieceRate, if (sheet.can.editPiecework) ({ nav.push(Route.PieceworkDay(sheet.id, row.date)) }) else null) }
                }
            }
        }
    }
    if (finishes) FinishDialog(model, sheetId, { finishes = false }) { nav.back() }
}

@Composable
private fun AdoptButton(model: PieceworkModel, sheet: Timesheet, count: Int, modifier: Modifier = Modifier) =
    OutlinedButton(onClick = { model.adopt(sheet) }, enabled = !model.isSaving, modifier = modifier.heightIn(min = 50.dp).testTag("pieceworkAdopt")) {
        Text(if (count == 1) "1 Vorschlag übernehmen" else "$count Vorschläge übernehmen", maxLines = 1)
    }

@Composable
private fun DayRow(row: TimesheetRow, rate: Double?, onClick: (() -> Unit)?) {
    Row(Modifier.fillMaxWidth().heightIn(min = 62.dp).then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier).padding(horizontal = 14.dp, vertical = 10.dp)
        .semantics(mergeDescendants = true) {}.testTag("pieceworkDay-${row.date}"), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(end = 12.dp)) {
            Text("${TimesheetEditing.longDayTitle(row.date).substringBefore(',')}, ${TimesheetEditing.shortDate(row.date)}", style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            Secondary(listOfNotNull(row.site.ifBlank { null }, "${PieceworkCare.hoursText(row.minutes)} Std.").joinToString(", "))
            row.area?.let { Secondary("${PieceworkCare.areaText(it)} m², ${PieceworkCare.workersText(row.workers ?: 1)}") }
        }
        StateColumn(PieceworkCare.state(row, rate), PieceworkCare.amount(row, rate))
    }
}

// Tag

/** Akkord an einem Tag: Fläche, Arbeiter und Satz ergeben den Betrag; auf Wunsch gleich für die Kolonne. */
@Composable
fun PieceworkDayScreen(sheetId: String, startDate: String) {
    val model = rememberPiecework()
    val app = LocalModel.current
    val nav = LocalNav.current
    val focus = LocalFocusManager.current
    var date by rememberSaveable { mutableStateOf(startDate) }
    val sheet = model.sheet(sheetId)
    val row = sheet?.let { s -> model.rows(s).firstOrNull { it.date == date } }
    if (sheet == null || row == null) {
        ScreenScaffold("Akkord am Tag") { padding -> Column(Modifier.padding(padding.content())) { PieceworkState(model) { EmptyState(Icons.Outlined.TaskAlt, "Nicht mehr in der Akkordpflege") } } }
        return
    }
    key(date) {
        val reported = model.reportedArea(row)
        val colleagues = model.colleagues(sheet, row)
        val firstArea = remember { row.area ?: reported }
        var areaText by remember { mutableStateOf(firstArea?.let(PieceworkCare::areaText).orEmpty()) }
        var workers by remember { mutableIntStateOf(row.workers ?: (colleagues.size + 1)) }
        var rateText by remember { mutableStateOf(sheet.pieceRate?.let { TimesheetMath.number(it) }.orEmpty()) }
        // Von Hand eingetragener Betrag, sonst gilt die Rechnung.
        var manual by remember { mutableStateOf(row.piece?.takeIf { it != TimesheetMath.pieceSuggestion(firstArea, workers, sheet.pieceRate) }) }
        var asksAmount by remember { mutableStateOf(false) }
        // Kolonne: Wer an diesem Tag noch keinen Betrag hat, bekommt ihn gleich mit.
        var shared by remember { mutableStateOf(colleagues.filter { other -> model.rows(other).any { it.date == date && it.piece == null } }.map { it.id }.toSet()) }
        val area = TimesheetMath.parseAmount(areaText).value
        val rate = TimesheetMath.parseAmount(rateText).value
        val amount = manual ?: TimesheetMath.pieceSuggestion(area, workers, rate)
        val next = PieceworkCare.nextOpen(model.rows(sheet), date, sheet.pieceRate)

        fun save() {
            if (TimesheetMath.parseAmount(areaText).isInvalid || TimesheetMath.parseAmount(rateText).isInvalid) { app.error("Bitte prüfen Sie Fläche und Satz."); return }
            focus.clearFocus()
            // Ohne Fläche ist es kein Akkordtag, dann bleibt auch die Anzahl der Arbeiter leer.
            val entry = PieceworkEntry(area, workers.takeIf { area != null || manual != null }, amount)
            model.launch {
                // Der Satz gilt für den Tag; nur wenn im Monat noch keiner steht, wird er dort übernommen.
                if (!model.save(sheetId, mapOf(date to entry), rate.takeIf { sheet.pieceRate == null })) return@launch
                if (shared.map { model.save(it, mapOf(date to entry)) }.any { !it }) return@launch
                val following = model.sheet(sheetId)?.let { PieceworkCare.nextOpen(model.rows(it), date, it.pieceRate) }
                if (following != null) { app.message("Gesichert"); date = following } else { app.message("Gesichert, alle Tage sind gepflegt"); nav.back() }
            }
        }
        ScreenScaffold("Akkord am Tag", bottomBar = {
            if (!keyboardOpen()) SaveFooter {
                OutlinedButton(onClick = { nav.back() }, enabled = !model.isSaving, modifier = Modifier.width(116.dp).heightIn(min = 50.dp)) { Text("Zurück") }
                Button(onClick = { save() }, enabled = !model.isSaving, modifier = Modifier.weight(1f).heightIn(min = 50.dp).testTag("pieceworkSave")) { Text(if (next == null) "Sichern" else "Sichern und weiter") }
            }
        }) { padding ->
            Box(Modifier.formKeyboard(padding).fillMaxSize(), contentAlignment = Alignment.TopCenter) {
                Column(Modifier.widthIn(max = 760.dp).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 14.dp).testTag("pieceworkDayView"), verticalArrangement = Arrangement.spacedBy(14.dp)) {
                    SectionCard {
                        RowItem(TimesheetEditing.longDayTitle(date), subtitle = listOfNotNull(sheet.employeeName, "${row.startText} bis ${row.endText}".takeIf { row.startText.isNotEmpty() && row.endText.isNotEmpty() },
                            "${PieceworkCare.hoursText(row.minutes)} Std.").joinToString(", "))
                        RowDivider()
                        RowItem(row.site.ifBlank { "Keine Baustelle angegeben" }, icon = Icons.Outlined.Apartment, subtitle = "Aus dem Stundenzettel")
                    }
                    NumberField("Eingebaute Fläche", "m²", areaText, "pieceworkArea", origin = "aus dem Tagesbericht".takeIf { reported != null && area == reported }) { areaText = it }
                    Row(horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                        WizardField("Arbeiter", Modifier.weight(1f)) { WorkerStepper(workers) { workers = it } }
                        NumberField("Satz je m²", "€", rateText, "pieceworkRate", Modifier.weight(1f)) { rateText = it }
                    }
                    ResultCard("Akkord für ${sheet.employeeName}", if (manual != null) "Von Hand eingetragen" else if (area == null || rate == null) "Fläche und Satz fehlen"
                        else "${PieceworkCare.areaText(area)} m² x ${TimesheetMath.number(rate)} €, geteilt durch $workers", amount, Modifier.testTag("pieceworkAmount")) { asksAmount = true }
                    if (colleagues.isNotEmpty()) SectionCard {
                        colleagues.forEachIndexed { index, other ->
                            if (index > 0) RowDivider()
                            val toggle = { on: Boolean -> shared = if (on) shared + other.id else shared - other.id }
                            RowItem("Auch für ${other.employeeName}", icon = Icons.Outlined.Group, iconTint = Tone.Green.ink, iconBackground = Tone.Green.soft, subtitle = "Gleiche Baustelle, gleicher Tag",
                                onClick = { toggle(other.id !in shared) }, trailing = { Switch(other.id in shared, toggle) })
                        }
                    }
                    Secondary("Der Betrag kann von Hand geändert werden. Zeiten pflegt das Büro.", Modifier.padding(horizontal = 2.dp))
                }
            }
        }
        if (asksAmount) AmountDialog("Betrag von Hand eintragen", amount, { manual = null }, { asksAmount = false }) { manual = it }
    }
}

// Baustelle

@Composable
fun PieceworkSiteScreen(siteId: String) {
    val model = rememberPiecework()
    // Name merken: Nach dem Sichern kann die Baustelle aus der Liste fallen.
    var title by remember { mutableStateOf("Baustelle") }
    LaunchedEffect(model.siteDay(siteId)?.site) { model.siteDay(siteId)?.let { title = it.site } }
    ScreenScaffold(title) { padding -> Box(Modifier.formKeyboard(padding).fillMaxSize()) { PieceworkSiteContent(model, siteId, showsTitle = false) } }
}

private data class Share(val id: String, val name: String, val minutes: Int, val amount: Double, val isAdded: Boolean = false)

/** Akkord einer Kolonne an einem Tag: einmal Fläche und Satz, der Betrag verteilt sich auf alle. */
@Composable
private fun PieceworkSiteContent(model: PieceworkModel, siteId: String, showsTitle: Boolean) {
    val app = LocalModel.current
    val focus = LocalFocusManager.current
    var day by remember { mutableStateOf<PieceworkSiteDay?>(null) }
    var areaText by remember { mutableStateOf("") }
    var rateText by remember { mutableStateOf("") }
    var shares by remember { mutableStateOf(emptyList<Share>()) }
    var editing by remember { mutableStateOf<Share?>(null) }
    var adds by remember { mutableStateOf(false) }
    fun total() = PieceworkCare.crewAmount(TimesheetMath.parseAmount(areaText).value, TimesheetMath.parseAmount(rateText).value) ?: 0.0
    fun distribute(list: List<Share> = shares) { val parts = PieceworkCare.split(total(), list.size); shares = list.mapIndexed { index, share -> share.copy(amount = parts[index]) } }
    fun difference() = Math.round((total() - shares.sumOf { it.amount }) * 100) / 100.0
    LaunchedEffect(model.load is Load.Done) {
        val found = model.siteDay(siteId)?.takeIf { day == null } ?: return@LaunchedEffect
        areaText = (found.area ?: found.members.firstNotNullOfOrNull { model.reportedArea(it.row) })?.let(PieceworkCare::areaText).orEmpty()
        rateText = found.pieceRate?.let { TimesheetMath.number(it) }.orEmpty()
        shares = found.members.map { Share(it.sheetId, it.name, it.row.minutes, it.row.piece ?: 0.0) }
        // Schon vollständig gepflegt: vorhandene Aufteilung zeigen, sonst gleich verteilen.
        if (found.state != PieceworkState.Done || difference() != 0.0) distribute()
        day = found
    }
    val current = day
    if (current == null) {
        Column(Modifier.padding(16.dp)) { PieceworkState(model) { EmptyState(Icons.Outlined.Apartment, "Keine Baustelle offen") } }
        return
    }
    val total = total()
    val difference = difference()
    Column(Modifier.fillMaxSize()) {
        Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.TopCenter) {
            Column(Modifier.widthIn(max = 760.dp).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 14.dp).testTag("pieceworkSiteView"), verticalArrangement = Arrangement.spacedBy(14.dp)) {
                Column(Modifier.padding(horizontal = 2.dp)) {
                    if (showsTitle) Text(current.site, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
                    Secondary(TimesheetEditing.longDayTitle(current.date))
                }
                Row(horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                    NumberField("Fläche", "m²", areaText, "pieceworkSiteArea", Modifier.weight(1f)) { areaText = it; distribute() }
                    NumberField("Satz je m²", "€", rateText, "pieceworkSiteRate", Modifier.weight(1f)) { rateText = it; distribute() }
                }
                ResultCard("Gesamt für die Kolonne", null, total)
                Column {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text("Aufteilung", style = SectionTitle, modifier = Modifier.weight(1f).padding(start = 4.dp))
                        TextButton(onClick = { distribute() }, modifier = Modifier.testTag("pieceworkDistribute")) { Text("Gleich verteilen") }
                    }
                    SectionCard {
                        shares.forEachIndexed { index, share ->
                            if (index > 0) RowDivider()
                            PersonRow(share.name, Tone.Blue, if (share.minutes > 0) "${PieceworkCare.hoursText(share.minutes)} Std." else "Keine Arbeitszeit an diesem Tag", onClick = { editing = share }) { Amount(share.amount) }
                        }
                    }
                }
                Box {
                    OutlinedButton(onClick = { adds = true }, modifier = Modifier.fillMaxWidth().heightIn(min = 50.dp).testTag("pieceworkAddPerson")) { Text("Person hinzufügen") }
                    DropdownMenu(adds, { adds = false }) {
                        val others = model.open.filter { sheet -> shares.none { it.id == sheet.id } }
                        others.forEach { sheet ->
                            DropdownMenuItem(text = { Text(sheet.employeeName) }, onClick = {
                                adds = false
                                distribute(shares + Share(sheet.id, sheet.employeeName, model.rows(sheet).firstOrNull { it.date == current.date }?.minutes ?: 0, 0.0, isAdded = true))
                            })
                        }
                        if (others.isEmpty()) DropdownMenuItem(text = { Text("Alle übergebenen Personen sind dabei") }, onClick = { adds = false })
                    }
                }
                when {
                    total <= 0 -> WizardNote("Tragen Sie Fläche und Satz ein, der Betrag verteilt sich dann auf alle.", tones.infoSoft)
                    difference > 0 -> WizardNote("Es fehlen noch ${TimesheetMath.money(difference)} bis zum Gesamtbetrag.", tones.warningSoft)
                    difference < 0 -> WizardNote("Die Aufteilung liegt ${TimesheetMath.money(-difference)} über dem Gesamtbetrag.", tones.warningSoft)
                    shares.map { it.amount }.distinct().size == 1 -> WizardNote("Summe passt: ${shares.size} x ${TimesheetMath.money(shares.first().amount)} ergibt ${TimesheetMath.money(total)}.", tones.successSoft)
                    else -> WizardNote("Summe passt: Die Aufteilung ergibt ${TimesheetMath.money(total)}.", tones.successSoft)
                }
            }
        }
        if (!keyboardOpen()) SaveFooter {
            Button(onClick = {
                focus.clearFocus()
                val list = shares
                val area = TimesheetMath.parseAmount(areaText).value
                model.launch {
                    val saved = list.map { model.save(it.id, mapOf(current.date to PieceworkEntry(area, list.size, it.amount))) }
                    if (saved.all { it }) app.message(if (list.size == 1) "Für 1 Person gesichert" else "Für ${list.size} Personen gesichert")
                }
            }, enabled = !model.isSaving && total > 0 && difference == 0.0 && shares.isNotEmpty(), modifier = Modifier.weight(1f).heightIn(min = 50.dp).testTag("pieceworkSaveAll")) { Text("Für alle sichern") }
        }
    }
    editing?.let { share ->
        AmountDialog(share.name, share.amount, null, { editing = null }) { value -> shares = shares.map { if (it.id == share.id) it.copy(amount = value ?: 0.0) else it } }
    }
}

// Tabelle (Tablet)

/** Tage eines Mitarbeiters als Tabelle; Fläche und Arbeiter lassen sich direkt eintragen und werden beim Verlassen des Felds gesichert. */
@Composable
private fun PieceworkTable(model: PieceworkModel, sheetId: String, bottom: Int, onDay: (String) -> Unit) {
    val sheet = model.sheet(sheetId) ?: return
    val app = LocalModel.current
    var finishes by remember { mutableStateOf(false) }
    val all = model.rows(sheet)
    val rows = PieceworkCare.weeks(all).flatMap { it.rows }
    val sums = PieceworkCare.summary(all, sheet.pieceRate)
    fun commit(row: TimesheetRow, areaText: String? = null, workersText: String? = null) {
        if (areaText?.let { TimesheetMath.parseAmount(it).isInvalid } == true || workersText?.let { TimesheetMath.parseWorkers(it).isInvalid } == true) {
            app.error("Bitte prüfen Sie die Eingabe am ${row.dayText}.")
            return
        }
        model.launch {
            // Neuester Stand des Tages: Das andere Feld kann gerade erst gesichert worden sein.
            val now = model.sheet(sheetId)?.let { s -> model.rows(s).firstOrNull { it.date == row.date } } ?: row
            val entry = PieceworkCare.recalculated(now, if (areaText != null) TimesheetMath.parseAmount(areaText).value else now.area,
                if (workersText != null) TimesheetMath.parseWorkers(workersText).value else now.workers, sheet.pieceRate)
            model.save(sheetId, mapOf(row.date to entry))
        }
    }
    LazyColumn(Modifier.fillMaxSize().testTag("pieceworkTable"), contentPadding = PaddingValues(start = 18.dp, end = 18.dp, top = 8.dp, bottom = (bottom + 24).dp)) {
        item(key = "head") {
            Column(Modifier.padding(bottom = 12.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Column(Modifier.weight(1f)) {
                        Text(sheet.employeeName, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Secondary("${sheet.monthTitle}, ${sheet.pieceRate?.let { "Satz ${TimesheetMath.number(it)} € je m²" } ?: "noch ohne Satz"}", maxLines = 1)
                    }
                    if (sheet.can.editPiecework && sums.open > 0) AdoptButton(model, sheet, sums.open)
                    if (sheet.can.giveBack) Button(onClick = { finishes = true }, enabled = !model.isSaving, modifier = Modifier.heightIn(min = 50.dp).testTag("pieceworkFinish")) { Text("Zurück an das Büro", maxLines = 1) }
                }
                MetricBar(listOf(TimesheetMath.money(sums.done) to "Akkord gepflegt", TimesheetMath.money(sums.suggested) to "Vorschläge", "${PieceworkCare.areaText(sums.area)} m²" to "Fläche", sums.hoursText to "Stunden"))
            }
        }
        item(key = "columns") {
            CardSlot(0, 2) {
                @Composable
                fun Head(text: String) = Text(text, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, color = tones.textSecondary, maxLines = 1)
                TableLine(Modifier.heightIn(min = 40.dp), { Head("Tag") }, { Head("Zeit") }, { Head("Std.") }, { Head("Baustelle") }, { Head("m²") }, { Head("Arbeiter") }, { Head("Akkord") }, { Head("Stand") })
            }
        }
        itemsIndexed(rows, key = { _, row -> row.date }) { index, row ->
            val state = PieceworkCare.state(row, sheet.pieceRate)
            val edits = sheet.can.editPiecework
            val style = MaterialTheme.typography.bodyMedium.tabular
            @Composable
            fun Value(text: String, bold: Boolean = false) = Text(text, style = style, fontWeight = if (bold) FontWeight.SemiBold else null, maxLines = 1, overflow = TextOverflow.Ellipsis)
            CardSlot(index + 1, rows.size + 2) {
                TableLine(Modifier.heightIn(min = 52.dp).then(if (edits) Modifier.clickable(onClickLabel = "Akkord am Tag öffnen") { onDay(row.date) } else Modifier),
                    { Value(row.dayText, bold = true) }, { Value(if (row.startText.isEmpty() || row.endText.isEmpty()) "" else "${row.startText} bis ${row.endText}") },
                    { Value(PieceworkCare.hoursText(row.minutes)) }, { Value(row.site) },
                    { if (state != PieceworkState.None) DraftCell(row.area?.let(PieceworkCare::areaText).orEmpty(), "Fläche am ${row.dayText}", KeyboardType.Decimal, edits) { commit(row, areaText = it) } },
                    { if (state != PieceworkState.None) DraftCell(row.workersText, "Arbeiter am ${row.dayText}", KeyboardType.Number, edits) { commit(row, workersText = it) } },
                    { PieceworkCare.amount(row, sheet.pieceRate)?.let { Amount(it, if (state == PieceworkState.Suggestion) tones.warning else Color.Unspecified) } },
                    { TextChip(state.title, state.tone) })
            }
        }
        item(key = "sum") {
            CardSlot(rows.size + 1, rows.size + 2) {
                @Composable
                fun Sum(text: String) = Text(text, style = MaterialTheme.typography.bodyMedium.tabular, fontWeight = FontWeight.Bold, maxLines = 1)
                TableLine(Modifier.background(tones.infoSoft).heightIn(min = 50.dp), { Sum("Summe") }, {}, { Sum(sums.hoursText) }, {}, { Sum(PieceworkCare.areaText(sums.area)) }, {}, { Sum(TimesheetMath.money(sums.total)) }, {})
            }
        }
        item(key = "note") { Secondary("Vorschlag aus Fläche, Satz und Anzahl der Arbeiter. Zeiten und Baustellen pflegt das Büro.", Modifier.padding(start = 2.dp, top = 12.dp)) }
    }
    if (finishes) FinishDialog(model, sheetId, { finishes = false }) {}
}

/** Zelle mit eigenem Entwurf; gesichert wird erst beim Verlassen des Felds. */
@Composable
private fun DraftCell(text: String, label: String, keyboard: KeyboardType, enabled: Boolean, onCommit: (String) -> Unit) {
    var draft by remember(text) { mutableStateOf(text) }
    TableField(draft, { draft = it }, label, keyboard = keyboard, enabled = enabled) { if (draft != text) onCommit(draft) }
}

/** Spalten der Tabelle, überall gleich breit. */
@Composable
private fun TableLine(modifier: Modifier, day: @Composable () -> Unit, time: @Composable () -> Unit, hours: @Composable () -> Unit, site: @Composable () -> Unit, area: @Composable () -> Unit,
                      workers: @Composable () -> Unit, amount: @Composable () -> Unit, state: @Composable () -> Unit) {
    Row(modifier.fillMaxWidth().padding(horizontal = 14.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.width(78.dp)) { day() }
        Box(Modifier.width(108.dp)) { time() }
        Box(Modifier.width(40.dp), contentAlignment = Alignment.CenterEnd) { hours() }
        Box(Modifier.weight(1f).padding(start = 8.dp)) { site() }
        Box(Modifier.width(72.dp), contentAlignment = Alignment.CenterEnd) { area() }
        Box(Modifier.width(62.dp), contentAlignment = Alignment.CenterEnd) { workers() }
        Box(Modifier.width(92.dp), contentAlignment = Alignment.CenterEnd) { amount() }
        Box(Modifier.width(98.dp), contentAlignment = Alignment.CenterEnd) { state() }
    }
}

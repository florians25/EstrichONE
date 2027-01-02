package de.estrichone.android.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.outlined.Euro
import androidx.compose.material.icons.outlined.Group
import androidx.compose.material.icons.outlined.PictureAsPdf
import androidx.compose.material.icons.outlined.Refresh
import androidx.compose.material.icons.outlined.Schedule
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Checkbox
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Switch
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
import androidx.compose.ui.focus.FocusDirection
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.ApiDate
import de.estrichone.core.ApiException
import de.estrichone.core.Dates
import de.estrichone.core.Timesheet
import de.estrichone.core.TimesheetAccess
import de.estrichone.core.TimesheetAction
import de.estrichone.core.TimesheetCopyOptions
import de.estrichone.core.TimesheetDayPosition
import de.estrichone.core.TimesheetDayTone
import de.estrichone.core.TimesheetEditMode
import de.estrichone.core.TimesheetEditing
import de.estrichone.core.TimesheetField
import de.estrichone.core.TimesheetInputException
import de.estrichone.core.TimesheetKindChoice
import de.estrichone.core.TimesheetListItem
import de.estrichone.core.TimesheetMath
import de.estrichone.core.TimesheetMonth
import de.estrichone.core.TimesheetPieceworkUser
import de.estrichone.core.TimesheetRow
import de.estrichone.core.TimesheetStatus
import de.estrichone.core.createTimesheet
import de.estrichone.core.initials
import de.estrichone.core.saveTimesheet
import de.estrichone.core.timesheet
import de.estrichone.core.timesheetPdf
import de.estrichone.core.timesheetPieceworkUsers
import de.estrichone.core.timesheetWorkflow
import de.estrichone.core.timesheets
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate

/** Bereich „Stundenzettel“: Wer nur den Akkord pflegt, sieht gleich die Akkordpflege, das Büro die Monatsübersicht. */
@Composable
fun TimesheetAreaScreen() {
    val session = LocalSession.current
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    if (TimesheetAccess(modules, permissions).isPieceworkOnly) PieceworkScreen() else TimesheetListScreen()
}

/** Farbe des Status: Bearbeitung blau, Akkordpflege bernstein, gepflegt türkis, abgeschlossen grün. */
val TimesheetStatus.tone: Tone
    get() = when (this) {
        TimesheetStatus.Draft -> Tone.Blue
        TimesheetStatus.Piecework -> Tone.Amber
        TimesheetStatus.PieceworkDone -> Tone.Turquoise
        TimesheetStatus.Closed -> Tone.Green
    }

/** Zahlen untereinander auf gleicher Breite. */
internal val TextStyle.tabular: TextStyle get() = copy(fontFeatureSettings = "tnum")

/** Monat gut sichtbar über der Liste; Blättern mit den Pfeilen, Tippen auf den Monat öffnet die Auswahl. */
@Composable
internal fun MonthBar(month: TimesheetMonth, onChange: (TimesheetMonth) -> Unit) {
    var open by remember { mutableStateOf(false) }
    SectionCard {
        Row(Modifier.fillMaxWidth().padding(horizontal = 4.dp, vertical = 2.dp), verticalAlignment = Alignment.CenterVertically) {
            IconButton(onClick = { onChange(month.previous) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowLeft, "Vormonat") }
            Box(Modifier.weight(1f), contentAlignment = Alignment.Center) {
                TextButton(onClick = { open = true }) {
                    Text(month.title, style = MaterialTheme.typography.titleMedium, color = MaterialTheme.colorScheme.onSurface, modifier = Modifier.testTag("timesheetMonth"))
                }
                DropdownMenu(open, { open = false }) {
                    TimesheetMonth.recent(LocalDate.now(Dates.zone)).forEach { entry ->
                        DropdownMenuItem(text = { Text(entry.title, fontWeight = if (entry == month) FontWeight.SemiBold else null) }, onClick = { open = false; onChange(entry) })
                    }
                }
            }
            IconButton(onClick = { onChange(month.next) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, "Folgemonat") }
        }
    }
}

/** Monatsübersicht aller Mitarbeiter, nach Status gruppiert. Nur online. */
@Composable
fun TimesheetListScreen() {
    val session = LocalSession.current
    val nav = LocalNav.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val standard = remember { TimesheetMonth.standard(LocalDate.now(Dates.zone)) }
    var year by rememberSaveable { mutableStateOf(standard.year) }
    var number by rememberSaveable { mutableStateOf(standard.month) }
    val month = TimesheetMonth(year, number)
    var search by rememberSaveable { mutableStateOf("") }
    var creating by remember { mutableStateOf<TimesheetListItem?>(null) }
    val list = rememberRefreshable("timesheets-$year-$number") { session.api.timesheets(month) }
    val access = TimesheetAccess(modules, permissions)
    val canCreate = "timesheets.edit" in permissions
    ScreenScaffold("Stundenzettel") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable().testTag("timesheetList")) {
            item(key = "head") {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    MonthBar(month) { year = it.year; number = it.month }
                    if ("timesheets.piecework" in permissions) SectionCard {
                        RowItem("Akkordpflege", icon = Icons.Outlined.Euro, iconTint = Tone.Amber.ink, iconBackground = Tone.Amber.soft, subtitle = "Flächen und Beträge eintragen",
                            showChevron = true, modifier = Modifier.testTag("openPiecework"), onClick = { nav.push(Route.Piecework) })
                    }
                    SearchField(search, { search = it }, "Mitarbeiter suchen")
                }
            }
            val items = list.value
            val shown = TimesheetEditing.filter(items.orEmpty(), search)
            if (shown.isEmpty()) item(key = "state") {
                LoadView(list.load, onRetry = { list.refresh() }, screen = "Stundenzettel") {
                    EmptyState(Icons.Outlined.Group, if (items.isNullOrEmpty()) "Keine Mitarbeiter" else "Nichts gefunden",
                        if (items.isNullOrEmpty()) "Für ${month.title} gibt es keine beschäftigten Mitarbeiter." else null)
                }
            }
            TimesheetEditing.sections(shown, access.isPieceworkOnly).forEach { section ->
                item(key = "section-${section.status}") { SectionHeader("${section.title} (${section.items.size})") }
                itemsIndexed(section.items, key = { _, item -> item.employeeId }) { index, item ->
                    CardSlot(index, section.items.size) {
                        TimesheetListRow(item, when {
                            item.timesheetId != null -> ({ nav.push(Route.Timesheet(item.timesheetId!!)) })
                            canCreate -> ({ creating = item })
                            else -> null
                        })
                    }
                }
            }
        }
    }
    creating?.let { item ->
        ConfirmDialog("Stundenzettel anlegen?", "Für ${item.employeeName} entsteht der Stundenzettel ${month.title}, vorbelegt mit Feiertagen, Abwesenheiten und Planung.", "Anlegen", {
            scope.launch {
                when (val result = attempt { session.api.createTimesheet(item.employeeId, month) }) {
                    is Load.Done -> { list.refresh(); nav.push(Route.Timesheet(result.value.id)) }
                    is Load.Failed -> model.error(result.message)
                    Load.Loading -> Unit
                }
            }
        }, { creating = null }, destructive = false)
    }
}

/** Zeile der Monatsübersicht: Name mit Personalnummer, rechts Stunden und Status. */
@Composable
private fun TimesheetListRow(item: TimesheetListItem, onClick: (() -> Unit)?) {
    val detail = listOfNotNull(item.personnelNumber?.let { "Pers.-Nr. $it" }, "Noch kein Stundenzettel".takeIf { item.timesheetId == null },
        item.piece.takeIf { it != 0.0 }?.let { "Akkord ${TimesheetMath.money(it)}" }, item.pieceworkUserName?.takeIf { item.status == TimesheetStatus.Piecework }?.let { "bei $it" }).joinToString(", ")
    Row(Modifier.fillMaxWidth().heightIn(min = 62.dp).then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier).padding(horizontal = 14.dp, vertical = 10.dp)
        .semantics(mergeDescendants = true) {}.testTag("timesheet-${item.employeeName}"), verticalAlignment = Alignment.CenterVertically) {
        Avatar(initials(item.employeeName), 40.dp)
        Column(Modifier.weight(1f).padding(horizontal = 12.dp)) {
            Text(item.employeeName, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            Secondary(detail.ifEmpty { "Ohne Personalnummer" })
        }
        item.status?.let { status ->
            Column(horizontalAlignment = Alignment.End) {
                Text(TimesheetMath.hours(item.hours), style = MaterialTheme.typography.bodyMedium.tabular, fontWeight = FontWeight.SemiBold)
                Text(if (status == TimesheetStatus.Piecework) "In der Akkordpflege" else item.statusText.ifEmpty { status.title }, style = MaterialTheme.typography.labelMedium, color = status.tone.ink)
            }
        } ?: if (onClick != null) TextChip("Anlegen", Tone.Blue) else Unit
    }
}

/** Farbe für Tag und Art: Feiertag rot, Krank bernstein, Wochenende grau. */
private val TimesheetDayTone.ink: Color
    @Composable get() = when (this) {
        TimesheetDayTone.Holiday -> tones.danger
        TimesheetDayTone.Sick -> tones.warning
        TimesheetDayTone.Weekend -> tones.textSecondary
        TimesheetDayTone.Normal -> MaterialTheme.colorScheme.onSurface
    }

/** Zart hinterlegte Zeile. */
private val TimesheetDayTone.fill: Color
    @Composable get() = when (this) {
        TimesheetDayTone.Holiday -> tones.dangerSoft.copy(alpha = 0.55f)
        TimesheetDayTone.Sick -> tones.warningSoft.copy(alpha = 0.7f)
        TimesheetDayTone.Weekend -> tones.canvas
        TimesheetDayTone.Normal -> Color.Transparent
    }

/**
 * Ein Stundenzettel: auf dem Tablet die Tage als Tabelle wie im Web, direkt in den Zellen bearbeitbar; auf dem Telefon als Liste, ein
 * Tag je Blatt. Was bearbeitet werden darf, sagt der Server (Büro alles, Akkordpflege nur die Akkordangaben).
 */
@Composable
fun TimesheetScreen(id: String, scene: String? = null) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val model = LocalModel.current
    val context = LocalContext.current
    val focus = LocalFocusManager.current
    val scope = rememberCoroutineScope()
    var load by remember(id) { mutableStateOf<Load<Timesheet>>(Load.Loading) }
    var rows by remember(id) { mutableStateOf(emptyList<TimesheetRow>()) }
    var rateText by remember(id) { mutableStateOf("") }
    var busy by remember { mutableStateOf(false) }
    var menu by remember { mutableStateOf(false) }
    var editing by remember { mutableStateOf<String?>(null) }
    var copying by remember { mutableStateOf<String?>(null) }
    var discards by remember { mutableStateOf(false) }
    var asking by remember { mutableStateOf<TimesheetAction?>(null) }
    var carers by remember { mutableStateOf(emptyList<TimesheetPieceworkUser>()) }

    fun take(sheet: Timesheet) {
        load = Load.Done(sheet)
        rows = TimesheetEditing.rows(sheet)
        rateText = sheet.pieceRate?.let { TimesheetMath.number(it) }.orEmpty()
    }
    LaunchedEffect(id, load is Load.Loading) {
        if (load !is Load.Loading) return@LaunchedEffect
        when (val result = attempt { session.api.timesheet(id) }) {
            is Load.Done -> {
                take(result.value)
                if (scene == "tag") editing = rows.firstOrNull { it.dayType == TimesheetRow.DayType.Workday && it.hasEntry }?.date
            }
            else -> load = result
        }
    }
    val sheet = (load as? Load.Done)?.value
    val mode = sheet?.let { TimesheetEditMode.of(it.can) } ?: TimesheetEditMode.ReadOnly
    val rate = TimesheetMath.parseAmount(rateText).value
    val dirty = sheet != null && TimesheetEditing.hasChanges(sheet, rows, rateText.takeIf { mode.allowsPieceRate })
    fun change(row: TimesheetRow) { rows = rows.map { if (it.date == row.date) row else it } }

    suspend fun save(): Boolean {
        val current = sheet ?: return false
        focus.clearFocus()
        val request = try { TimesheetEditing.saveRequest(current, rows, rateText.takeIf { mode.allowsPieceRate }) } catch (e: TimesheetInputException) {
            model.error(e.message.orEmpty())
            return false
        }
        busy = true
        val result = attempt { session.api.saveTimesheet(current.id, request) }
        busy = false
        if (result is Load.Done) { take(result.value); model.message("Stundenzettel gespeichert") }
        if (result is Load.Failed) model.error(if (result.problem != null) "Keine Verbindung zum Server. Ihre Eingaben bleiben hier erhalten; bitte speichern Sie, sobald eine Verbindung besteht." else result.message)
        return result is Load.Done
    }

    /** Ablaufschritt; nicht gespeicherte Änderungen werden vorher gespeichert. */
    fun run(action: TimesheetAction, userId: String? = null, comment: String? = null) = scope.launch {
        val current = sheet ?: return@launch
        if (dirty && mode.isEditable && !save()) return@launch
        busy = true
        when (val result = attempt { session.api.timesheetWorkflow(current.id, action, userId, comment) }) {
            is Load.Done -> { take(result.value); model.message(action.doneText) }
            is Load.Failed -> model.error(result.message)
            Load.Loading -> Unit
        }
        busy = false
    }

    fun openPdf() = scope.launch {
        val current = sheet ?: return@launch
        busy = true
        val pdf = (attempt { session.api.timesheetPdf(current.id) } as? Load.Done)?.value
        busy = false
        when {
            pdf == null -> model.error("Das PDF erstellt der Server. Bitte mit Verbindung erneut versuchen.")
            !Links.open(context, pdf, "Stundenzettel ${current.monthTitle} ${current.employeeName}.pdf", "application/pdf") -> model.error("Keine App zum Anzeigen von PDF gefunden.")
        }
    }

    fun samePrevious(date: String) { TimesheetEditing.sameAsPrevious(rows, date)?.let(::change) }

    val leave: () -> Unit = { if (dirty) discards = true else nav.back() }
    BackHandler(enabled = dirty) { discards = true }
    ScreenScaffold(sheet?.employeeName ?: "Stundenzettel", onBack = leave, actions = {
        if (dirty && mode.isEditable) HeaderTextButton("Speichern", Modifier.testTag("timesheetSave")) { if (!busy) scope.launch { save() } }
        Box {
            IconButton(onClick = { menu = true }, enabled = sheet != null && !busy, modifier = Modifier.testTag("timesheetActions")) { Icon(Icons.Filled.MoreVert, "Aktionen") }
            DropdownMenu(menu, { menu = false }) {
                sheet?.let { current ->
                    TimesheetAction.available(current.can).forEach { action ->
                        DropdownMenuItem(text = { Text(action.title) }, onClick = {
                            menu = false
                            when (action) {
                                TimesheetAction.HandOver -> scope.launch {
                                    carers = (attempt { session.api.timesheetPieceworkUsers() } as? Load.Done)?.value.orEmpty()
                                    asking = action
                                }
                                TimesheetAction.Close, TimesheetAction.Reopen -> asking = action
                                TimesheetAction.Return, TimesheetAction.Recall -> run(action)
                            }
                        })
                    }
                    RowDivider()
                }
                DropdownMenuItem(text = { Text("PDF ansehen und teilen") }, leadingIcon = { Icon(Icons.Outlined.PictureAsPdf, null) }, onClick = { menu = false; openPdf() })
                DropdownMenuItem(text = { Text("Neu laden") }, leadingIcon = { Icon(Icons.Outlined.Refresh, null) }, enabled = !dirty, onClick = { menu = false; load = Load.Loading })
            }
        }
    }) { padding ->
        BoxWithConstraints(Modifier.fillMaxWidth().fillMaxHeight()) {
            val grid = maxWidth >= 720.dp && LocalDensity.current.fontScale < 1.5f
            if (sheet == null) {
                Column(Modifier.padding(padding.content()).readable()) { LoadView(load, onRetry = { load = Load.Loading }, screen = "Stundenzettel") {} }
                return@BoxWithConstraints
            }
            val totals = TimesheetEditing.totals(rows, sheet.hourlyRateEffective, sheet.supplementEffective)
            val metrics = GridMetrics(maxWidth - 32.dp)
            Column(Modifier.fillMaxWidth().fillMaxHeight().padding(top = padding.calculateTopPadding()).imePadding()) {
                LazyColumn(Modifier.weight(1f).fillMaxWidth().testTag("timesheetDetail"),
                    contentPadding = androidx.compose.foundation.layout.PaddingValues(start = 16.dp, end = 16.dp, top = 8.dp, bottom = if (grid) 16.dp else padding.calculateBottomPadding() + 24.dp)) {
                    item(key = "overview") { TimesheetOverview(sheet, mode, totals.durationText, totals.area, totals.away, rateText, grid) { rateText = it } }
                    item(key = "days-label") { SectionHeader("Tage") }
                    if (grid) {
                        item(key = "days-head") { CardSlot(0, 2) { GridHeader(metrics) } }
                        itemsIndexed(rows, key = { _, row -> row.date }) { index, row ->
                            CardSlot(index + 1, rows.size + 1) { GridRow(row, mode, metrics, rate, ::change) { editing = row.date } }
                        }
                    } else {
                        itemsIndexed(rows, key = { _, row -> row.date }) { index, row ->
                            CardSlot(index, rows.size) { CompactDay(row, if (mode.isEditable) ({ editing = row.date }) else null) }
                        }
                        totals(totals, sheet)
                    }
                    history(sheet)
                }
                if (grid) Column(Modifier.background(tones.card)) {
                    RowDivider()
                    GridTotals(totals, metrics, Modifier.navigationBarsPadding().padding(horizontal = 16.dp))
                }
            }
        }
    }
    editing?.let { date ->
        TimesheetDaySheet(rows, date, mode, rate, onCommit = ::change, onMove = { editing = it }, onCopy = { editing = null; copying = it }, onDismiss = { editing = null })
    }
    copying?.let { date ->
        rows.firstOrNull { it.date == date }?.let { row ->
            TimesheetCopySheet(row, rows.last().date, { copying = null }) { until, options ->
                copying = null
                val result = TimesheetEditing.copy(rows.map { it.normalized() }, date, until, options)
                rows = result.rows
                when (result.dates.size) {
                    0 -> model.error("Kein passender Tag: Übernommen wird nur auf Arbeitstage ohne Art und ohne eigene Einträge.")
                    1 -> model.message("Auf 1 Tag übernommen")
                    else -> model.message("Auf ${result.dates.size} Tage übernommen")
                }
            }
        }
    }
    when (asking) {
        TimesheetAction.HandOver -> AlertDialog(onDismissRequest = { asking = null }, title = { Text("Zur Akkordpflege übergeben") }, text = {
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text("Wer pflegt den Akkord? Die Person erhält eine Benachrichtigung.")
                (carers.map { it.id to it.name } + (null to "Alle mit dem Recht „Akkord pflegen“")).forEach { (user, name) ->
                    ChoiceButton(name, false, Modifier.fillMaxWidth()) { asking = null; run(TimesheetAction.HandOver, user) }
                }
            }
        }, confirmButton = {}, dismissButton = { TextButton(onClick = { asking = null }) { Text("Abbrechen") } })
        TimesheetAction.Close -> ConfirmDialog("Stundenzettel abschließen?",
            "Stundenlohn und Zuschlag werden festgeschrieben. Danach lässt sich der Stundenzettel nur nach dem Wiederöffnen ändern.", "Abschließen", { run(TimesheetAction.Close) }, { asking = null }, destructive = false)
        TimesheetAction.Reopen -> {
            var reason by remember { mutableStateOf("") }
            AlertDialog(onDismissRequest = { asking = null }, title = { Text("Wieder öffnen") }, text = {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    Text("Bitte geben Sie einen Grund an. Er erscheint im Verlauf des Stundenzettels.")
                    OutlinedTextField(reason, { reason = it }, label = { Text("Grund") }, modifier = Modifier.fillMaxWidth())
                }
            }, confirmButton = { TextButton(onClick = { asking = null; run(TimesheetAction.Reopen, comment = reason.trim()) }, enabled = reason.isNotBlank()) { Text("Wieder öffnen") } },
                dismissButton = { TextButton(onClick = { asking = null }) { Text("Abbrechen") } })
        }
        else -> Unit
    }
    if (discards) ConfirmDialog("Änderungen verwerfen?", "Die Eingaben sind noch nicht gespeichert.", "Änderungen verwerfen", { nav.back() }, { discards = false })
}

/** Kopf: Kennzahlen, Status, Monat, Lohn und Akkordsatz. */
@Composable
private fun TimesheetOverview(sheet: Timesheet, mode: TimesheetEditMode, duration: String, area: Double, away: Int, rateText: String, wide: Boolean, onRate: (String) -> Unit) {
    val editsRate = mode.allowsPieceRate
    val rateField: @Composable () -> Unit = {
        Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Text("Akkordsatz je m²", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
            OutlinedTextField(rateText, onRate, singleLine = true, isError = TimesheetMath.parseAmount(rateText).isInvalid, placeholder = { Text("Offen") }, suffix = { Text("€") },
                textStyle = LocalTextStyle.current.tabular.copy(textAlign = TextAlign.End), keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                modifier = Modifier.width(150.dp).testTag("timesheetPieceRate"))
        }
    }
    val left: @Composable () -> Unit = {
        RowItem("Status", trailing = { TextChip(sheet.statusText.ifEmpty { sheet.status.title }, sheet.status.tone, Modifier.testTag("timesheetStatus")) })
        RowDivider()
        RowItem("Monat", value = sheet.monthTitle)
        sheet.personnelNumber?.let { RowDivider(); RowItem("Personalnummer", value = it) }
    }
    val right: @Composable () -> Unit = {
        RowItem("Stundenlohn", subtitle = sheet.rateSource.ifEmpty { null }, value = TimesheetMath.money(sheet.hourlyRateEffective))
        RowDivider()
        if (editsRate) rateField() else RowItem("Akkordsatz je m²", value = sheet.pieceRate?.let(TimesheetMath::money) ?: "Nicht gesetzt")
        sheet.pieceworkUserName?.let { RowDivider(); RowItem("Akkordpflege", value = it) }
    }
    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        MetricBar(listOf("$duration Std." to "Arbeitszeit", "${TimesheetMath.number(area)} m²" to "Akkordfläche", "$away" to "Tage auswärts"))
        if (wide) Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            SectionCard(Modifier.weight(1f)) { left() }
            SectionCard(Modifier.weight(1f)) { right() }
        } else SectionCard { left(); RowDivider(); right() }
        when {
            mode == TimesheetEditMode.Piecework -> Secondary("In der Akkordpflege sind nur die Akkordangaben änderbar.", Modifier.padding(horizontal = 4.dp))
            mode == TimesheetEditMode.ReadOnly -> Secondary(if (sheet.status == TimesheetStatus.Closed) "Der Stundenzettel ist abgeschlossen."
                else "Sie können diesen Stundenzettel in diesem Status nur ansehen.", Modifier.padding(horizontal = 4.dp))
        }
    }
}

private fun LazyListScope.totals(totals: de.estrichone.core.TimesheetRowTotals, sheet: Timesheet) {
    item(key = "totals-label") { SectionHeader("Summen") }
    item(key = "totals") {
        val values = listOfNotNull("Arbeitsdauer" to "${totals.durationText} Std.", "Lohn" to TimesheetMath.money(totals.wage),
            ("Lohn gesamt" to TimesheetMath.money(totals.total)).takeIf { sheet.supplementEffective != 0.0 }, "Akkord" to TimesheetMath.money(totals.piece),
            "Fläche" to "${TimesheetMath.number(totals.area)} m²", "Tage auswärts" to "${totals.away}")
        SectionCard(Modifier.testTag("timesheetTotals")) {
            values.forEachIndexed { index, (label, value) ->
                if (index > 0) RowDivider()
                RowItem(label, value = value)
            }
        }
    }
}

private fun LazyListScope.history(sheet: Timesheet) {
    val events = sheet.history.orEmpty().take(5)
    if (events.isEmpty()) return
    item(key = "history-label") { SectionHeader("Verlauf") }
    item(key = "history") {
        SectionCard {
            events.forEachIndexed { index, event ->
                if (index > 0) RowDivider()
                RowItem(event.text, subtitle = listOfNotNull(ApiDate.parse(event.at)?.let { Dates.dateTime(it) }, event.userName, event.comment).filter { it.isNotBlank() }.joinToString(", "))
            }
        }
    }
}

/** Telefon: ein Tag je Zeile, Tippen öffnet den Tag. */
@Composable
private fun CompactDay(row: TimesheetRow, onClick: (() -> Unit)?) {
    Row(Modifier.fillMaxWidth().background(row.tone.fill).heightIn(min = 54.dp).then(if (onClick != null) Modifier.clickable(onClickLabel = "Tag bearbeiten", onClick = onClick) else Modifier)
        .padding(horizontal = 14.dp, vertical = 9.dp).semantics(mergeDescendants = true) {}.testTag("timesheetDay-${row.date}"), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        Column(Modifier.width(92.dp)) {
            Text(row.dayText, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold, color = row.tone.ink)
            (row.holidayName ?: row.kind.title.ifEmpty { null })?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = row.tone.ink) }
        }
        Column(Modifier.weight(1f)) {
            if (row.timesSummary.isNotEmpty()) Text(row.timesSummary, style = MaterialTheme.typography.bodyMedium.tabular)
            listOfNotNull(row.site.ifBlank { null }, row.pieceSummary, "Auswärts".takeIf { row.away }).forEach { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
        }
        Text(row.durationText, style = MaterialTheme.typography.bodyMedium.tabular, color = tones.textSecondary)
    }
}

// Tabelle (Tablet)

/** Spaltenbreiten; im Querformat breiter, hochkant steht die Baustelle in einer zweiten Zeile. */
private class GridMetrics(width: Dp) {
    val wide = width >= 1000.dp
    val stacksSite = width < 880.dp
    val day = if (wide) 96.dp else 78.dp
    val time = if (wide) 68.dp else 58.dp
    val pause = if (wide) 60.dp else 52.dp
    val duration = if (wide) 58.dp else 48.dp
    val kind = if (wide) 150.dp else 104.dp
    val piece = if (wide) 96.dp else 78.dp
    val workers = if (wide) 48.dp else 40.dp
    val area = if (wide) 80.dp else 66.dp
    val away = 44.dp
    val spacing = if (wide) 10.dp else 6.dp
}

@Composable
private fun GridLine(metrics: GridMetrics, modifier: Modifier = Modifier, day: @Composable () -> Unit, start: @Composable () -> Unit, end: @Composable () -> Unit, pause: @Composable () -> Unit,
                     duration: @Composable () -> Unit, kind: @Composable () -> Unit, piece: @Composable () -> Unit, workers: @Composable () -> Unit, area: @Composable () -> Unit,
                     site: @Composable () -> Unit, away: @Composable () -> Unit) {
    Row(modifier.fillMaxWidth().padding(horizontal = 12.dp), horizontalArrangement = Arrangement.spacedBy(metrics.spacing), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.width(metrics.day)) { day() }
        Box(Modifier.width(metrics.time), contentAlignment = Alignment.Center) { start() }
        Box(Modifier.width(metrics.time), contentAlignment = Alignment.Center) { end() }
        Box(Modifier.width(metrics.pause), contentAlignment = Alignment.Center) { pause() }
        Box(Modifier.width(metrics.duration), contentAlignment = Alignment.CenterEnd) { duration() }
        Box(Modifier.width(metrics.kind).padding(start = 8.dp)) { kind() }
        Box(Modifier.width(metrics.piece), contentAlignment = Alignment.CenterEnd) { piece() }
        Box(Modifier.width(metrics.workers), contentAlignment = Alignment.Center) { workers() }
        Box(Modifier.width(metrics.area), contentAlignment = Alignment.CenterEnd) { area() }
        if (metrics.stacksSite) Spacer(Modifier.weight(1f)) else Box(Modifier.weight(1f)) { site() }
        Box(Modifier.width(metrics.away), contentAlignment = Alignment.Center) { away() }
    }
}

@Composable
private fun GridHeader(metrics: GridMetrics) {
    @Composable
    fun Head(text: String) = Text(text, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, color = tones.textSecondary, maxLines = 1)
    GridLine(metrics, Modifier.heightIn(min = 40.dp), { Head("Tag") }, { Head("Anfang") }, { Head("Ende") }, { Head("Pause") }, { Head("Dauer") }, { Head("Art") }, { Head("Akkord") }, { Head("Arb.") },
        { Head("m²") }, { Head("Baustelle") }, { Head("Ausw.") })
}

@Composable
private fun GridRow(row: TimesheetRow, mode: TimesheetEditMode, metrics: GridMetrics, rate: Double?, onChange: (TimesheetRow) -> Unit, onOpen: () -> Unit) {
    val small = MaterialTheme.typography.bodyMedium.tabular
    val invalid = row.invalid
    @Composable
    fun Cell(field: TimesheetField, text: String, align: TextAlign = TextAlign.Center, hint: String? = null, change: (String) -> TimesheetRow) {
        if (mode.allows(field)) TableField(text, { onChange(change(it)) }, "${field.title}, ${row.dayText}", align = align, hint = hint, isError = field in invalid,
            keyboard = if (field == TimesheetField.Site) KeyboardType.Text else if (field == TimesheetField.Workers) KeyboardType.Number else KeyboardType.Decimal) { onChange(row.normalized()) }
        else Text(text, style = small, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
    Column(Modifier.background(row.tone.fill).padding(vertical = 5.dp).testTag("timesheetDay-${row.date}")) {
        GridLine(metrics, Modifier.heightIn(min = 42.dp),
            day = {
                Column(Modifier.fillMaxWidth().then(if (mode.isEditable) Modifier.clickable(onClickLabel = "${row.dayText} bearbeiten", onClick = onOpen) else Modifier).padding(vertical = 5.dp)) {
                    Text(row.dayText, style = small, fontWeight = FontWeight.SemiBold, color = row.tone.ink, maxLines = 1)
                    row.holidayName?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = tones.danger, maxLines = 1, overflow = TextOverflow.Ellipsis) }
                }
            },
            start = { Cell(TimesheetField.Start, row.startText) { row.copy(startText = it) } },
            end = { Cell(TimesheetField.End, row.endText) { row.copy(endText = it) } },
            pause = { Cell(TimesheetField.Pause, row.pauseText) { row.copy(pauseText = it) } },
            duration = { Text(row.durationText, style = small, maxLines = 1) },
            kind = { KindCell(row, mode.allows(TimesheetField.Kind)) { onChange(row.copy(kind = it)) } },
            piece = { Cell(TimesheetField.Piece, row.pieceText, TextAlign.End, row.suggestion(rate)?.let { TimesheetMath.number(it) }) { row.copy(pieceText = it) } },
            workers = { Cell(TimesheetField.Workers, row.workersText) { row.copy(workersText = it) } },
            area = { Cell(TimesheetField.Area, row.areaText, TextAlign.End) { row.copy(areaText = it) } },
            site = { Cell(TimesheetField.Site, row.site, TextAlign.Start) { row.copy(site = it, bauakteId = null) } },
            away = { Checkbox(row.away, { onChange(row.copy(away = it)) }, enabled = mode.allows(TimesheetField.Away), modifier = Modifier.semantics { contentDescription = "Auswärts, ${row.dayText}" }) })
        if (metrics.stacksSite && row.site.isNotBlank()) Secondary(row.site, Modifier.padding(start = 12.dp + metrics.day + metrics.spacing, end = 12.dp), maxLines = 1)
    }
}

/** Zahl oder Text direkt in der Tabelle; Enter springt zum gleichen Feld am nächsten Tag, beim Verlassen wird vereinheitlicht ([onDone]). */
@Composable
internal fun TableField(text: String, onChange: (String) -> Unit, label: String, modifier: Modifier = Modifier, align: TextAlign = TextAlign.End, hint: String? = null, isError: Boolean = false,
                        enabled: Boolean = true, keyboard: KeyboardType = KeyboardType.Decimal, onDone: () -> Unit) {
    val focus = LocalFocusManager.current
    var focused by remember { mutableStateOf(false) }
    val shape = RoundedCornerShape(8.dp)
    val style = MaterialTheme.typography.bodyMedium.tabular.copy(textAlign = align, color = if (isError) tones.danger else MaterialTheme.colorScheme.onSurface)
    BasicTextField(text, onChange, enabled = enabled, singleLine = true, textStyle = style, cursorBrush = SolidColor(MaterialTheme.colorScheme.primary),
        keyboardOptions = KeyboardOptions(keyboardType = keyboard, imeAction = ImeAction.Next), keyboardActions = KeyboardActions(onNext = { if (!focus.moveFocus(FocusDirection.Down)) focus.clearFocus() }),
        modifier = modifier.fillMaxWidth().semantics { contentDescription = label }.onFocusChanged {
            if (focused && !it.isFocused) onDone()
            focused = it.isFocused
        },
        decorationBox = { inner ->
            Box(Modifier.fillMaxWidth().heightIn(min = 36.dp).background(if (isError) tones.dangerSoft else tones.card, shape)
                .border(if (focused) 2.dp else 1.dp, if (isError) tones.danger else if (focused) MaterialTheme.colorScheme.primary else tones.fieldBorder, shape).padding(horizontal = 6.dp, vertical = 7.dp),
                contentAlignment = when (align) { TextAlign.End -> Alignment.CenterEnd; TextAlign.Start -> Alignment.CenterStart; else -> Alignment.Center }) {
                if (text.isEmpty() && hint != null) Text(hint, style = style, color = tones.textTertiary, maxLines = 1)
                inner()
            }
        })
}

@Composable
private fun KindCell(row: TimesheetRow, enabled: Boolean, onSelect: (TimesheetKindChoice) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Box {
        Column(Modifier.fillMaxWidth().heightIn(min = 36.dp).then(if (enabled) Modifier.clickable(onClickLabel = "Art wählen") { open = true } else Modifier)
            .semantics(mergeDescendants = true) { contentDescription = "Art, ${row.dayText}: ${row.kind.pickerTitle}" }, verticalArrangement = Arrangement.Center) {
            Text(row.kind.title.ifEmpty { if (enabled) "Arbeit" else "" }, style = MaterialTheme.typography.bodyMedium, color = if (row.kind == TimesheetKindChoice.None) tones.textTertiary else row.tone.ink,
                maxLines = 1, overflow = TextOverflow.Ellipsis)
            row.kindHint?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = tones.textSecondary, maxLines = 1, overflow = TextOverflow.Ellipsis) }
        }
        DropdownMenu(open, { open = false }) {
            TimesheetKindChoice.entries.forEach { choice ->
                DropdownMenuItem(text = { Text(choice.pickerTitle, fontWeight = if (choice == row.kind) FontWeight.SemiBold else null) }, onClick = { open = false; onSelect(choice) })
            }
        }
    }
}

/** Summenzeile, immer sichtbar unter der Tabelle. */
@Composable
private fun GridTotals(totals: de.estrichone.core.TimesheetRowTotals, metrics: GridMetrics, modifier: Modifier) {
    @Composable
    fun Sum(text: String) = Text(text, style = MaterialTheme.typography.bodyMedium.tabular, fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false)
    Column(modifier.padding(vertical = 10.dp).testTag("timesheetGridTotals")) {
        GridLine(metrics, day = { Sum("Summe") }, start = {}, end = {}, pause = {}, duration = { Sum(totals.durationText) }, kind = {}, piece = { Sum(TimesheetMath.number(totals.piece)) }, workers = {},
            area = { Sum(TimesheetMath.number(totals.area)) }, site = { Secondary("Lohn ${TimesheetMath.money(totals.wage)}", maxLines = 1) }, away = { Sum("${totals.away}") })
        if (metrics.stacksSite) Secondary("Lohn ${TimesheetMath.money(totals.wage)}", Modifier.padding(start = 12.dp + metrics.day + metrics.spacing))
    }
}

// Blätter

/** Kopf eines Blatts: Titel, darunter eine Zeile, rechts die Textknöpfe. */
@Composable
internal fun SheetHead(title: String, detail: String? = null, actions: @Composable RowScope.() -> Unit) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
            detail?.let { Secondary(it) }
        }
        actions()
    }
}

/**
 * Ein Tag zum Bearbeiten. Beim Blättern zum Nachbartag wird der gezeigte Tag übernommen; „Abbrechen“ verwirft nur die Änderungen am
 * gezeigten Tag. Gespeichert wird mit „Speichern“ in der Kopfzeile.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun TimesheetDaySheet(rows: List<TimesheetRow>, date: String, mode: TimesheetEditMode, rate: Double?, onCommit: (TimesheetRow) -> Unit, onMove: (String) -> Unit,
                              onCopy: (String) -> Unit, onDismiss: () -> Unit) {
    var row by remember(date) { mutableStateOf(rows.first { it.date == date }) }
    val position = TimesheetDayPosition.of(rows.map { it.date }, date)
    val valid = row.invalid.isEmpty()
    val same = if (mode == TimesheetEditMode.All) TimesheetEditing.sameAsPrevious(rows.map { if (it.date == date) row else it }, date) else null
    fun commit() = onCommit(row.normalized())
    fun go(target: String?) { if (valid && target != null) { commit(); onMove(target) } }

    @Composable
    fun Entry(label: String, field: TimesheetField, text: String, prompt: String, modifier: Modifier, keyboard: KeyboardType = KeyboardType.Decimal, change: (String) -> TimesheetRow) =
        OutlinedTextField(text, { row = change(it) }, modifier.testTag("timesheetField-${field.name}"), enabled = mode.allows(field), singleLine = true, label = { Text(label, maxLines = 1) }, placeholder = { Text(prompt) },
            isError = field in row.invalid, textStyle = LocalTextStyle.current.tabular, keyboardOptions = KeyboardOptions(keyboardType = keyboard, imeAction = ImeAction.Next))

    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxHeight().testTag("timesheetDayEditor")) {
            SheetHead(TimesheetEditing.longDayTitle(date), position?.text) {
                TextButton(onClick = onDismiss) { Text("Abbrechen") }
                TextButton(onClick = { commit(); onDismiss() }, enabled = valid, modifier = Modifier.testTag("timesheetDayDone")) { Text("Fertig", fontWeight = FontWeight.SemiBold) }
            }
            Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 12.dp).imePadding(), verticalArrangement = Arrangement.spacedBy(14.dp)) {
                row.holidayName?.let { WizardNote(it, tones.dangerSoft) }
                Row(horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                    Entry("Anfang", TimesheetField.Start, row.startText, "7:00", Modifier.weight(1f)) { row.copy(startText = it) }
                    Entry("Ende", TimesheetField.End, row.endText, "16:30", Modifier.weight(1f)) { row.copy(endText = it) }
                    Entry("Pause", TimesheetField.Pause, row.pauseText, "0:30", Modifier.weight(1f)) { row.copy(pauseText = it) }
                }
                Secondary("Kurz eingeben genügt: 7 oder 730, Pause in Minuten.", Modifier.padding(horizontal = 2.dp))
                SectionCard {
                    RowItem("Dauer", value = "${row.durationText.ifEmpty { "0:00" }} Std.")
                    same?.let { filled ->
                        RowDivider()
                        RowItem("Wie Vortag", icon = Icons.Outlined.Schedule, subtitle = filled.timesSummary, modifier = Modifier.testTag("timesheetDaySameAsPrevious"), onClick = { row = filled })
                    }
                }
                WizardField("Art") {
                    if (mode.allows(TimesheetField.Kind)) {
                        var open by remember { mutableStateOf(false) }
                        Box {
                            OutlinedTextField(row.kind.pickerTitle, {}, Modifier.fillMaxWidth(), readOnly = true, singleLine = true)
                            Box(Modifier.matchParentSize().clickable(onClickLabel = "Art wählen") { open = true }.testTag("timesheetDayKind"))
                            DropdownMenu(open, { open = false }) {
                                TimesheetKindChoice.entries.forEach { choice -> DropdownMenuItem(text = { Text(choice.pickerTitle) }, onClick = { open = false; row = row.copy(kind = choice) }) }
                            }
                        }
                    } else Text(row.kind.pickerTitle, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.padding(horizontal = 2.dp))
                    row.kindHint?.let { Secondary(it, Modifier.padding(horizontal = 2.dp)) }
                }
                OutlinedTextField(row.site, { row = row.copy(site = it, bauakteId = null) }, Modifier.fillMaxWidth(), enabled = mode.allows(TimesheetField.Site), singleLine = true, label = { Text("Baustelle") },
                    placeholder = { Text("Name oder Ort") }, keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences))
                Row(horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                    Entry("Akkord in €", TimesheetField.Piece, row.pieceText, "0,00", Modifier.weight(1f)) { row.copy(pieceText = it) }
                    Entry("Arbeiter", TimesheetField.Workers, row.workersText, "1", Modifier.weight(1f), KeyboardType.Number) { row.copy(workersText = it) }
                    Entry("m²", TimesheetField.Area, row.areaText, "0,00", Modifier.weight(1f)) { row.copy(areaText = it) }
                }
                val suggestion = row.suggestion(rate)
                if (mode.allows(TimesheetField.Piece) && suggestion != null && row.piece != suggestion) OutlinedButton(onClick = { row = row.copy(pieceText = TimesheetMath.number(suggestion)) },
                    modifier = Modifier.fillMaxWidth().heightIn(min = 50.dp)) { Text("Vorschlag übernehmen: ${TimesheetMath.money(suggestion)}") }
                val edits = mode.allows(TimesheetField.Away)
                SectionCard {
                    RowItem("Auswärts", subtitle = "Mehr als 8 Stunden", onClick = if (edits) ({ row = row.copy(away = !row.away) }) else null,
                        trailing = { Switch(row.away, { row = row.copy(away = it) }, enabled = edits) })
                }
                OutlinedTextField(row.note, { row = row.copy(note = it) }, Modifier.fillMaxWidth(), enabled = mode.allows(TimesheetField.Note), label = { Text("Notiz") }, placeholder = { Text("z. B. Anfahrt geteilt") },
                    maxLines = 4, keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences))
                if (mode == TimesheetEditMode.All) OutlinedButton(onClick = { commit(); onCopy(date) }, enabled = valid, modifier = Modifier.fillMaxWidth().heightIn(min = 50.dp)) { Text("Auf folgende Tage übernehmen") }
            }
            if (!keyboardOpen()) Column(Modifier.background(tones.card)) {
                RowDivider()
                Row(Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 16.dp, vertical = 12.dp), horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                    OutlinedButton(onClick = { go(position?.previous) }, enabled = valid && position?.previous != null, modifier = Modifier.weight(1f).heightIn(min = 50.dp).testTag("timesheetDayPrevious")) { Text("Vorheriger Tag") }
                    OutlinedButton(onClick = { go(position?.next) }, enabled = valid && position?.next != null, modifier = Modifier.weight(1f).heightIn(min = 50.dp).testTag("timesheetDayNext")) { Text("Nächster Tag") }
                }
            }
        }
    }
}

/** „Auf folgende Tage übernehmen“: bis Freitag oder Monatsende, welche Felder, ob Vorhandenes überschrieben wird. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun TimesheetCopySheet(row: TimesheetRow, last: String, onDismiss: () -> Unit, onApply: (String, TimesheetCopyOptions) -> Unit) {
    var options by remember { mutableStateOf(TimesheetCopyOptions()) }
    var week by remember { mutableStateOf(true) }
    val weekEnd = TimesheetEditing.copyUntilWeek(row.date, last)
    @Composable
    fun Option(title: String, checked: Boolean, detail: String? = null, change: (Boolean) -> TimesheetCopyOptions) =
        RowItem(title, subtitle = detail, onClick = { options = change(!checked) }, trailing = { Switch(checked, { options = change(it) }) })
    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxHeight()) {
            SheetHead("Ab ${row.dayText} übernehmen") { TextButton(onClick = onDismiss) { Text("Abbrechen") } }
            Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
                WizardField("Bis") {
                    Row(horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                        ChoiceButton("Ende der Woche, ${TimesheetEditing.shortDate(weekEnd)}", week, Modifier.weight(1f)) { week = true }
                        ChoiceButton("Monatsende, ${TimesheetEditing.shortDate(last)}", !week, Modifier.weight(1f)) { week = false }
                    }
                }
                Secondary("Nur Arbeitstage ohne Abwesenheit.", Modifier.padding(horizontal = 2.dp))
                SectionCard {
                    Option("Anfang, Ende und Pause", options.times) { options.copy(times = it) }
                    RowDivider()
                    Option("Baustelle", options.site) { options.copy(site = it) }
                    RowDivider()
                    Option("Akkord, Arbeiter und m²", options.piece) { options.copy(piece = it) }
                    RowDivider()
                    Option("Auswärts", options.away) { options.copy(away = it) }
                }
                SectionCard { Option("Vorhandene Einträge überschreiben", options.overwrite, "Sonst bleiben Tage mit eigenen Einträgen unverändert.") { options.copy(overwrite = it) } }
            }
            SaveFooter { Button(onClick = { onApply(if (week) weekEnd else last, options) }, enabled = options.copiesAnything, modifier = Modifier.weight(1f).heightIn(min = 50.dp).testTag("timesheetCopyApply")) { Text("Übernehmen") } }
        }
    }
}

/** Feste Leiste am unteren Rand mit den Knöpfen der Seite. */
@Composable
internal fun SaveFooter(content: @Composable RowScope.() -> Unit) {
    Column(Modifier.background(tones.card)) {
        RowDivider()
        Row(Modifier.readable().navigationBarsPadding().padding(horizontal = 16.dp, vertical = 12.dp), horizontalArrangement = Arrangement.spacedBy(9.dp), content = content)
    }
}

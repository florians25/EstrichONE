package de.estrichone.android.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.Assignment
import androidx.compose.material.icons.automirrored.outlined.MenuBook
import androidx.compose.material.icons.filled.CloudDone
import androidx.compose.material.icons.filled.CloudUpload
import androidx.compose.material.icons.filled.Draw
import androidx.compose.material.icons.filled.ErrorOutline
import androidx.compose.material.icons.filled.ExpandLess
import androidx.compose.material.icons.filled.ExpandMore
import androidx.compose.material.icons.outlined.Add
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material.icons.outlined.CalendarMonth
import androidx.compose.material.icons.outlined.Forum
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.People
import androidx.compose.material.icons.outlined.PhotoCamera
import androidx.compose.material.icons.outlined.PhotoLibrary
import androidx.compose.material.icons.outlined.PictureAsPdf
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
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
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import de.estrichone.core.Dates
import de.estrichone.core.DiaryEntry
import de.estrichone.core.DiaryForm
import de.estrichone.core.DiaryReportList
import de.estrichone.core.StartTile
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import java.util.Locale

/**
 * Startkacheln oben auf „Heute“ (Telefon und Tablet) und, auf Tablets (kürzeste Seite ab 600 dp), die Tagesberichte der Bauakte
 * als Liste mit Spalten. Logik in `StartTile` und `DiaryReportList` (Kern, wie iOS).
 */
object TabletStart {
    /** Screenshots: den neuesten Tagesbericht aufgeklappt zeigen. */
    @Volatile
    var expandNewestReport = false
}

/** Tablet-Darstellung? Gilt im Hoch- und Querformat; Telefone (auch quer) bleiben bei der bisherigen Ansicht. */
@Composable
fun isTabletLayout(): Boolean = LocalConfiguration.current.smallestScreenWidthDp >= 600

/** Sehr große Schrift: Kacheln breiter, Tabellenzeilen untereinander. */
@Composable
private fun largeText(): Boolean = LocalDensity.current.fontScale >= 1.5f

private val StartTile.icon: ImageVector
    get() = when (this) {
        StartTile.Jobs -> Icons.AutoMirrored.Outlined.Assignment
        StartTile.Bauakten -> Icons.Outlined.Apartment
        StartTile.Photo -> Icons.Outlined.PhotoCamera
        StartTile.Diary -> Icons.AutoMirrored.Outlined.MenuBook
        StartTile.Material -> Icons.Outlined.Inventory2
        StartTile.Calendar -> Icons.Outlined.CalendarMonth
        StartTile.Customers -> Icons.Outlined.People
        StartTile.Chat -> Icons.Outlined.Forum
        StartTile.NewSite -> Icons.Outlined.Add
    }

// MARK: Startkacheln

/**
 * Ruhige Startfläche mit großen Kacheln für die Hauptbereiche (nur mit Modul und Recht), darunter folgt „Heute“. [wide]: Telefon, zwei
 * breite Kacheln je Zeile mit dem Symbol links, damit der erste Einsatz sichtbar bleibt.
 */
@Composable
fun StartTiles(wide: Boolean = false, shown: (StartTile) -> Boolean = { true }) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val chat by session.chat.collectAsState()
    val tiles = StartTile.available(modules, permissions, chatAvailable = chat?.isAvailable == true).filter(shown)
    if (tiles.isEmpty()) return
    val large = largeText()
    var creating by remember { mutableStateOf(false) }
    if (creating) NewBauakteSheet(onDismiss = { creating = false }) { id -> creating = false; nav.push(Route.Bauakte(id)) }
    BoxWithConstraints(Modifier.fillMaxWidth().padding(top = Space.s, bottom = Space.s).testTag("startTiles")) {
        val gap = if (wide) Space.s else Space.m
        val columns = if (wide) (if (large) 1 else 2) else ((maxWidth / (if (large) 300.dp else 190.dp)).toInt()).coerceIn(2, 4)
        Column(verticalArrangement = Arrangement.spacedBy(gap)) {
            tiles.filter { it != StartTile.NewSite }.chunked(columns).forEach { line ->
                // Alle Kacheln einer Zeile gleich hoch, auch wenn eine Erklärung umbricht.
                Row(Modifier.height(IntrinsicSize.Max), horizontalArrangement = Arrangement.spacedBy(gap)) {
                    line.forEach { tile ->
                        StartTileCard(tile, wide, Modifier.weight(1f).fillMaxHeight()) {
                            when (tile) {
                                StartTile.Jobs -> nav.push(Route.Week)
                                StartTile.Bauakten -> nav.select(Tab.Bauakten)
                                StartTile.Customers -> nav.select(Tab.Customers)
                                StartTile.Chat -> nav.openChat()
                                StartTile.Calendar -> nav.push(Route.Calendar())
                                StartTile.NewSite -> creating = true
                                // Foto, Tagesbericht und Material fragen immer zuerst nach der Baustelle (heutige Einsätze stehen oben).
                                StartTile.Photo -> nav.captureTask = SiteTask.Photo.with(null)
                                StartTile.Diary -> nav.captureTask = SiteTask.Diary.with(null)
                                StartTile.Material -> nav.captureTask = SiteTask.Material.with(null)
                            }
                        }
                    }
                    repeat(columns - line.size) { Spacer(Modifier.weight(1f)) }
                }
            }
            // „Neue Baustelle“ über die ganze Breite, damit unter den Kacheln keine Lücke bleibt.
            if (StartTile.NewSite in tiles) StartTileCard(StartTile.NewSite, true, Modifier.fillMaxWidth()) { creating = true }
        }
    }
}

@Composable
private fun StartTileCard(tile: StartTile, wide: Boolean, modifier: Modifier, onClick: () -> Unit) {
    if (wide) {
        Surface(onClick = onClick, modifier = modifier.heightIn(min = 64.dp).testTag("startTile-${tile.name}"), shape = RoundedCornerShape(16.dp),
            color = tones.card, border = BorderStroke(1.dp, tones.separator)) {
            Row(Modifier.heightIn(min = 64.dp).padding(horizontal = Space.m, vertical = Space.s), verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.size(40.dp).background(tones.infoSoft, CircleShape), contentAlignment = Alignment.Center) {
                    Icon(tile.icon, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(22.dp))
                }
                Text(tile.title, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, maxLines = 2,
                    modifier = Modifier.padding(start = 10.dp).weight(1f))
            }
        }
        return
    }
    // Bedienungshilfen lesen Titel und Zweck der Kachel („Fotos erfassen, Baustelle wählen und fotografieren“).
    Surface(onClick = onClick, modifier = modifier.heightIn(min = 140.dp).testTag("startTile-${tile.name}"),
        shape = RoundedCornerShape(20.dp), color = tones.card, border = BorderStroke(1.dp, tones.separator)) {
        Column(Modifier.padding(horizontal = Space.m, vertical = Space.l), horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(Space.s, Alignment.CenterVertically)) {
            Box(Modifier.size(60.dp).background(tones.infoSoft, CircleShape), contentAlignment = Alignment.Center) {
                Icon(tile.icon, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(30.dp))
            }
            Text(tile.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center)
            Text(tile.detail, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, textAlign = TextAlign.Center)
        }
    }
}

// MARK: Tagesberichte als Liste

private val ColumnMedia = 150.dp
private val ColumnOpen = 104.dp
private val ColumnStatus = 208.dp
private val ColumnChevron = 24.dp

/**
 * Tagesberichte der Bauakte als klare Liste: Datum, Erfasst von, Fotos und Videos, Noch zu tun, Status; neuester Bericht
 * oben. Antippen klappt den Bericht direkt darunter auf (Was wurde gemacht, Noch zu tun, Anmerkungen, Kurzfragen mit
 * Antworten, Fotos, PDF des Tages). Kein Wetter, keine Arbeitszeiten.
 */
@Composable
fun DiaryReportTable(bauakteId: String, entries: List<DiaryEntry>, form: DiaryForm) {
    val session = LocalSession.current
    val people = rememberRefreshable("directory/users") { session.api.directory() }.value
    val names = remember(people) {
        people.orEmpty().associate { it.id.lowercase() to it.displayName } + (session.user.id.lowercase() to session.user.displayName)
    }
    val rows = remember(entries, form, names) { DiaryReportList.rows(entries, names, form.questions) }
    var expanded by rememberSaveable(bauakteId) { mutableStateOf(if (TabletStart.expandNewestReport) rows.firstOrNull()?.id else null) }
    val stacked = largeText()
    SectionCard(Modifier.testTag("diaryReportTable")) {
        Text(if (rows.size == 1) "1 Tagesbericht, neuester oben" else "${rows.size} Tagesberichte, neuester oben",
            style = MaterialTheme.typography.titleSmall, color = tones.textSecondary,
            modifier = Modifier.padding(start = 16.dp, end = 16.dp, top = 14.dp, bottom = if (stacked) 10.dp else 4.dp).semantics { heading() })
        if (!stacked) {
            Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp).clearAndSetSemantics {},
                horizontalArrangement = Arrangement.spacedBy(Space.m)) {
                HeaderText("Datum", Modifier.weight(1f))
                HeaderText("Erfasst von", Modifier.weight(1f))
                HeaderText("Fotos und Videos", Modifier.width(ColumnMedia))
                HeaderText("Noch zu tun", Modifier.width(ColumnOpen))
                HeaderText("Status", Modifier.width(ColumnStatus))
                Spacer(Modifier.width(ColumnChevron))
            }
        }
        rows.forEach { row ->
            HorizontalDivider(color = tones.separator)
            val open = expanded == row.id
            ReportLine(row, open, stacked) { expanded = if (open) null else row.id }
            if (open) ReportDetail(bauakteId, row)
        }
    }
}

@Composable
private fun HeaderText(text: String, modifier: Modifier) {
    Text(text, style = MaterialTheme.typography.labelLarge, color = tones.textSecondary, modifier = modifier)
}

@Composable
private fun ReportLine(row: DiaryReportList.Row, open: Boolean, stacked: Boolean, onClick: () -> Unit) {
    val spoken = "Tagesbericht vom ${row.day?.let { Dates.long(it) } ?: ""}, erfasst von ${row.author}, Fotos und Videos: ${row.mediaText}, " +
        "noch zu tun: ${row.openTasksText}, Status: ${row.status.title}"
    val chevron = @Composable {
        Icon(if (open) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, null, tint = tones.textTertiary, modifier = Modifier.size(ColumnChevron))
    }
    // Eine Ansage je Zeile (Bedienungshilfen), Antippen klappt auf bzw. zu.
    val modifier = Modifier.fillMaxWidth().heightIn(min = 56.dp).testTag("diaryReportRow")
        .clickable(onClickLabel = if (open) "Bericht zuklappen" else "Bericht aufklappen", onClick = onClick)
        .clearAndSetSemantics { contentDescription = spoken }
        .padding(horizontal = 16.dp, vertical = 12.dp)
    if (stacked) {
        Row(modifier, verticalAlignment = Alignment.Top) {
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Text(dayText(row.day), style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                Text("Erfasst von ${row.author}", style = MaterialTheme.typography.bodyMedium)
                Text("Fotos und Videos: ${row.mediaText}", style = MaterialTheme.typography.bodyMedium)
                Text("Noch zu tun: ${row.openTasksText}", style = MaterialTheme.typography.bodyMedium)
                StatusPill(row.status)
            }
            chevron()
        }
    } else {
        Row(modifier, horizontalArrangement = Arrangement.spacedBy(Space.m), verticalAlignment = Alignment.CenterVertically) {
            Text(dayText(row.day), style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
            Text(row.author, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
            Row(Modifier.width(ColumnMedia), verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Outlined.PhotoLibrary, null, tint = tones.textSecondary, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text(row.mediaText, style = MaterialTheme.typography.bodyMedium,
                    color = if (row.photoCount + row.videoCount > 0) MaterialTheme.colorScheme.onSurface else tones.textSecondary)
            }
            Text(row.openTasksText, style = MaterialTheme.typography.bodyMedium, fontWeight = if (row.hasOpenTasks) FontWeight.SemiBold else FontWeight.Normal,
                color = if (row.hasOpenTasks) tones.warning else tones.textSecondary, modifier = Modifier.width(ColumnOpen))
            Box(Modifier.width(ColumnStatus)) { StatusPill(row.status) }
            chevron()
        }
    }
}

@Composable
private fun StatusPill(status: DiaryReportList.Status) {
    val palette = tones
    val (color, background, icon) = when (status) {
        DiaryReportList.Status.Problem -> Triple(palette.danger, palette.dangerSoft, Icons.Filled.ErrorOutline)
        DiaryReportList.Status.Waiting -> Triple(palette.warning, palette.warningSoft, Icons.Filled.CloudUpload)
        DiaryReportList.Status.Signed -> Triple(palette.success, palette.successSoft, Icons.Filled.Draw)
        DiaryReportList.Status.Transferred -> Triple(palette.textSecondary, palette.fill, Icons.Filled.CloudDone)
    }
    Pill(status.title, color, background, icon)
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun ReportDetail(bauakteId: String, row: DiaryReportList.Row) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var loading by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxWidth().background(tones.fill).padding(horizontal = 20.dp, vertical = 16.dp).testTag("diaryReportDetail"),
        verticalArrangement = Arrangement.spacedBy(Space.l)) {
        DetailBlock("Was wurde gemacht?", row.done ?: "Keine Angabe", if (row.done == null) tones.textSecondary else MaterialTheme.colorScheme.onSurface)
        row.openTasks?.let { DetailBlock("Noch zu tun", it, tones.warning) }
        row.remarks?.let { DetailBlock("Anmerkungen", it, MaterialTheme.colorScheme.onSurface) }
        if (row.answers.isNotEmpty()) {
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                DetailHeading("Kurzfragen")
                row.answers.forEach { answer ->
                    Row(Modifier.fillMaxWidth().semantics(mergeDescendants = true) {}, verticalAlignment = Alignment.Top) {
                        Text(answer.question, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                        Spacer(Modifier.width(Space.m))
                        Text(answer.answer, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.End)
                    }
                }
            }
        }
        val files = row.mediaIds.mapNotNull { session.service.file(it) }
        if (files.isNotEmpty()) {
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                DetailHeading("Fotos und Videos")
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    files.forEach { file ->
                        Box {
                            Thumbnail(file, session, 96.dp, Modifier.semantics { contentDescription = if (file.isVideo) "Video öffnen" else "Foto öffnen" }) {
                                nav.push(Route.Photo(file.id))
                            }
                            de.estrichone.core.videoLength(file.durationSeconds)?.let { length ->
                                Text(length, color = Color.White, style = MaterialTheme.typography.labelSmall,
                                    modifier = Modifier.align(Alignment.BottomStart).padding(5.dp)
                                        .background(Color.Black.copy(alpha = 0.6f), RoundedCornerShape(6.dp)).padding(horizontal = 5.dp, vertical = 1.dp))
                            }
                        }
                    }
                }
            }
        }
        // PDF des Tages vom Server (wie „Bericht“, nur dieser Tag); ohne Verbindung ein Hinweis.
        row.day?.let { day ->
            OutlinedButton(enabled = !loading, modifier = Modifier.heightIn(min = 48.dp).testTag("diaryReportPdf"), onClick = {
                scope.launch {
                    loading = true
                    val query = mapOf<String, String?>("from" to day.toString(), "to" to day.toString())
                    val pdf = runCatching { withContext(Dispatchers.IO) { session.api.bytes("bauakten/$bauakteId/diary/report.pdf", query) } }.getOrNull()
                    loading = false
                    when {
                        pdf == null -> model.error("Das PDF erstellt der Server. Bitte mit Verbindung erneut versuchen.")
                        !de.estrichone.android.support.Links.open(context, pdf, "Tagesbericht $day.pdf", "application/pdf") ->
                            model.error("Keine App zum Anzeigen von PDF gefunden.")
                    }
                }
            }) {
                if (loading) CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp) else Icon(Icons.Outlined.PictureAsPdf, null)
                Spacer(Modifier.width(Space.s))
                Text("PDF dieses Tages")
            }
        }
    }
}

@Composable
private fun DetailHeading(text: String) {
    Text(text, style = MaterialTheme.typography.titleSmall, color = tones.textSecondary, modifier = Modifier.semantics { heading() })
}

@Composable
private fun DetailBlock(title: String, text: String, color: Color) {
    Column(Modifier.fillMaxWidth().semantics(mergeDescendants = true) {}, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        DetailHeading(title)
        Text(text, style = MaterialTheme.typography.bodyLarge, color = color)
    }
}

private val shortDay = DateTimeFormatter.ofPattern("EEE, dd.MM.yyyy", Locale.GERMANY)

/** „Heute“, „Gestern“, sonst „Fr., 11.12.2026“. */
private fun dayText(day: LocalDate?): String {
    day ?: return ""
    val today = LocalDate.now(Dates.zone)
    return when (day) {
        today -> "Heute"
        today.minusDays(1) -> "Gestern"
        else -> day.format(shortDay)
    }
}

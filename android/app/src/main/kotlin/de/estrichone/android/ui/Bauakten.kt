package de.estrichone.android.ui

import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.heightIn
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.rememberCoroutineScope
import kotlinx.coroutines.launch
import de.estrichone.core.onlineBauakten
import androidx.compose.material.icons.outlined.Visibility
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material3.TextButton
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.DropdownMenu
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.FilterList
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextField
import androidx.compose.material3.TextFieldDefaults
import androidx.compose.runtime.Composable
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.platform.testTag
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteRights
import de.estrichone.core.Dates
import de.estrichone.core.PlannedJob
import de.estrichone.core.SiteList
import de.estrichone.core.allOnlineBauakten
import java.time.LocalDate

/**
 * Baustellen wie auf iOS: Umschalter „Meine“ (zuständig oder als Beteiligter eingetragen), „Alle“ (auch nicht zugeteilte, online geladen)
 * und „Archiv“, Suche, Filter nach Status als Symbol im Kopf. Heute eingeplante zuerst, dann je Status ein Abschnitt.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun BauaktenScreen(selected: String?) {
    val session = LocalSession.current
    val nav = LocalNav.current
    var search by rememberSaveable { mutableStateOf("") }
    var filter by rememberSaveable { mutableStateOf(SiteList.Filter.Running) }
    var creating by remember { mutableStateOf(false) }
    val granted by session.permissions.collectAsState()
    val stored by session.local { session.service.bauakten() }
    // Reiter: zuletzt gewählter; beim ersten Start „Meine“, ohne eigene laufende Baustellen „Alle“.
    val prefs = LocalModel.current.prefs
    val syncStatus by session.status.collectAsState()
    val memberOf by produceState(session.mySites.cached(), syncStatus.outcome) {
        value = kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) { session.mySites.load(session.api) }
    }
    val own = remember(stored, memberOf) { stored.filter { de.estrichone.core.MySites.contains(it, session.user.id, memberOf) } }
    var chosen by remember { mutableStateOf(prefs.siteListMine) }
    val mine = chosen ?: (stored.isEmpty() || own.any { !it.phase.isClosed })
    // Die Suche geht immer über alle Baustellen.
    val all = if (mine && search.isBlank()) own else stored
    val today = LocalDate.now(Dates.zone)
    val plan by produceState<List<PlannedJob>>(session.cachedWeekPlan()?.assignments.orEmpty(), nav.planChanged) { value = session.weekPlan()?.assignments.orEmpty() }
    val next = remember(plan) { SiteList.nextJobs(plan, today.toString()) }
    val todayIds = next.filterValues { it.day == today.toString() }.keys
    val customers by session.local { session.service.contacts().associateBy { it.id } }
    val list = remember(all, customers, search, filter, next) {
        SiteList.ordered(
            all.filter { it.matches(search, customers[it.customerId]) && (search.isNotBlank() || SiteList.matches(filter, it.phase, it.id.lowercase() in todayIds)) },
            { it.id.lowercase() }, { it.status }, { it.number }, next, today.toString(),
        )
    }
    val enabledPhases by session.enabledPhases.collectAsState()
    val counts = remember(all, next) { SiteList.Filter.entries.associateWith { f -> all.count { SiteList.matches(f, it.phase, it.id.lowercase() in todayIds) } } }
    val status by session.status.collectAsState()
    val scope = rememberCoroutineScope()
    val listState = androidx.compose.foundation.lazy.rememberLazyListState()
    // „Alle Baustellen“ und Suche: auch nicht zugeteilte vom Server (nicht auf dem Gerät, nur ansehen), soweit die Rechte sie zeigen.
    val withOld = filter == SiteList.Filter.Done || filter == SiteList.Filter.All
    val online by produceState<List<de.estrichone.core.BauakteListItem>>(emptyList(), search, stored, mine, withOld) {
        if (search.isBlank() && mine) {
            value = emptyList()
            return@produceState
        }
        if (search.isNotBlank()) kotlinx.coroutines.delay(400)
        val local = stored.map { it.id.lowercase() }.toSet()
        value = runCatching { kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) { if (search.isBlank()) session.api.allOnlineBauakten(if (withOld) "all" else "active") else session.api.onlineBauakten(search, status = "all") } }
            .getOrDefault(emptyList()).filter { it.id.lowercase() !in local }
    }

    val others = remember(online, filter, search) { online.filter { search.isNotBlank() || SiteList.matches(filter, it.phase, isToday = false) } }

    LaunchedEffect(nav.createsSite) {
        if (nav.createsSite) {
            nav.createsSite = false
            creating = true
        }
    }
    val searchFocus = remember { androidx.compose.ui.focus.FocusRequester() }
    LaunchedEffect(nav.opensSearch) {
        if (nav.opensSearch) {
            nav.opensSearch = false
            kotlinx.coroutines.delay(200)
            runCatching { searchFocus.requestFocus() }
        }
    }

    val archive = filter == SiteList.Filter.Done
    var filterMenu by remember { mutableStateOf(false) }
    val filtered = filter != SiteList.Filter.Running && !archive
    ScreenScaffold("Baustellen", root = true, floating = {
        if (BauakteRights.orUnknown(granted).createsBauakten) ExtendedFloatingActionButton(onClick = { creating = true }, icon = { Icon(Icons.Outlined.Apartment, null) }, text = { Text("Neue Bauakte") })
    }, actions = {
        Box {
            IconButton(onClick = { filterMenu = true }, modifier = Modifier.testTag("siteFilter")) {
                Icon(Icons.Filled.FilterList, if (filtered) "Filter, ${filter.title}" else "Filter")
            }
            DropdownMenu(filterMenu, { filterMenu = false }) {
                // Filter je Status nur für aktivierte Status mit Bauakten; Bauakten in deaktivierten stehen unter „Laufend“ und „Alle“.
                SiteList.Filter.entries.filter { it.always || ((counts[it] ?: 0) > 0 && SiteList.enabled(it, enabledPhases)) || filter == it }.forEach { f ->
                    DropdownMenuItem(text = { Text("${f.title} (${counts[f] ?: 0})", fontWeight = if (f == filter) FontWeight.SemiBold else null) },
                        leadingIcon = { if (f == filter) Icon(Icons.Filled.Check, "Gewählt") }, onClick = { filterMenu = false; filter = f })
                }
            }
        }
    }) { padding ->
        // Nach unten ziehen: sofort abgleichen (neue Bauakten, Änderungen aus dem Büro).
        PullToRefreshBox(isRefreshing = status.running, onRefresh = { scope.launch { session.synchronize() } }, modifier = Modifier.fillMaxSize()) {
        LazyColumn(state = listState, contentPadding = padding.content()) {
            item(key = "search", contentType = "search") {
                OfflineBanner(session)
                SearchField(search, { search = it }, "Nummer, Bauvorhaben, Kunde, Ort", Modifier.focusRequester(searchFocus))
                // Die Suche geht über alle Baustellen, dann ohne Umschalter.
                if (search.isBlank()) SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().padding(top = 10.dp).testTag("siteOwner")) {
                    SegmentedButton(selected = !archive && mine, onClick = { chosen = true; prefs.siteListMine = true; if (archive) filter = SiteList.Filter.Running },
                        shape = segmentShape(0, 3)) { Text("Meine", maxLines = 1) }
                    SegmentedButton(selected = !archive && !mine, onClick = { chosen = false; prefs.siteListMine = false; if (archive) filter = SiteList.Filter.Running },
                        shape = segmentShape(1, 3)) { Text("Alle", maxLines = 1) }
                    SegmentedButton(selected = archive, onClick = { filter = SiteList.Filter.Done }, shape = segmentShape(2, 3)) { Text("Archiv", maxLines = 1) }
                }
                if (filtered && search.isBlank()) Row(Modifier.fillMaxWidth().padding(top = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                    Text("Filter: ${filter.title}", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.weight(1f))
                    TextButton(onClick = { filter = SiteList.Filter.Running }) { Text("Zurücksetzen") }
                }
            }
            if (list.isEmpty() && others.isEmpty()) {
                item(key = "empty") {
                    EmptyState(Icons.Outlined.Apartment, if (archive) "Keine abgeschlossenen Bauakten" else if (search.isBlank()) "Keine Baustellen in „${filter.title}“" else "Keine Bauakte gefunden",
                        if (search.isBlank() && archive) "Abgeschlossene, stornierte und abgelehnte Bauakten erscheinen hier."
                        else if (search.isBlank() && mine) "Hier stehen Baustellen, für die Sie zuständig oder als Beteiligter eingetragen sind. Alle weiteren finden Sie unter „Alle“."
                        else if (search.isBlank()) "Wählen Sie einen anderen Filter oder legen Sie eine neue Bauakte an."
                        else "Suche nach Nummer, Bauvorhaben, Adresse, Kunde oder Kundennummer.")
                }
            }
            val todayList = list.filter { it.id.lowercase() in todayIds }
            // Jede Zeile ein eigenes Listenelement mit fester ID: auch bei Hunderten Bauakten wird nur das Sichtbare gezeichnet.
            fun group(id: String, title: String, rows: List<Bauakte>) {
                item(key = "label-$id", contentType = "label") { GroupLabel(title) }
                itemsIndexed(rows, key = { _, b -> "$id-${b.id}" }, contentType = { _, _ -> "bauakte" }) { index, b ->
                    CardSlot(index, rows.size) {
                        BauakteRow(b, customers[b.customerId], next[b.id.lowercase()], selected == b.id, today) { nav.set(nav.tab, listOf(Route.Bauakte(b.id))) }
                    }
                }
            }
            if (todayList.isNotEmpty() && filter != SiteList.Filter.Today) group("today", "Heute im Einsatz (${todayList.size})", todayList)
            val rest = list.filter { it !in todayList || filter == SiteList.Filter.Today }
            // Laufende Baustellen je Status ein Abschnitt, sonst eine Liste.
            if (search.isBlank() && filter == SiteList.Filter.Running) rest.groupBy { it.phase }.toSortedMap(compareBy { it.order }).forEach { (phase, rows) ->
                group("phase-${phase.raw}", "${phase.label} (${rows.size})", rows)
            } else if (rest.isNotEmpty()) group("rest", if (search.isBlank()) "${filter.title} (${rest.size})" else "Treffer (${rest.size})", rest)
            if (others.isNotEmpty()) {
                item(key = "label-online", contentType = "label") { GroupLabel("Weitere Baustellen (${others.size}, nur ansehen)") }
                itemsIndexed(others, key = { _, b -> "online-${b.id}" }, contentType = { _, _ -> "online" }) { index, b ->
                    CardSlot(index, others.size) {
                        Row(Modifier.fillMaxWidth().clickable { nav.set(nav.tab, listOf(Route.Bauakte(b.id.lowercase()))) }
                            .padding(horizontal = 16.dp, vertical = 12.dp), verticalAlignment = Alignment.CenterVertically) {
                            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                                Text(b.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 2, overflow = TextOverflow.Ellipsis)
                                Secondary(listOfNotNull(b.number ?: "ohne Nummer", b.city?.ifBlank { null } ?: b.street).joinToString(", "), maxLines = 1)
                            }
                            PhaseChip(b.phase)
                            Icon(Icons.Outlined.Visibility, "Nur ansehen", tint = tones.textSecondary, modifier = Modifier.padding(start = 8.dp))
                        }
                    }
                }
            }
        }
        }
    }
    if (creating) NewBauakteSheet(onDismiss = { creating = false }) { id -> creating = false; nav.set(nav.tab, listOf(Route.Bauakte(id))) }
}

/** Kompakte Zeile: Bauvorhaben, darunter Nummer und Ort, heutiger bzw. nächster Termin in Blau; rechts der Status. */
@OptIn(androidx.compose.foundation.ExperimentalFoundationApi::class)
@Composable
fun BauakteRow(b: Bauakte, customer: de.estrichone.core.Contact?, job: PlannedJob?, selected: Boolean = false, today: LocalDate = LocalDate.now(Dates.zone), onClick: () -> Unit) {
    var menu by remember { mutableStateOf(false) }
    Row(
        Modifier.fillMaxWidth().background(if (selected) tones.infoSoft else Color.Transparent)
            .combinedClickable(onClick = onClick, onLongClickLabel = "Aktionen", onLongClick = { menu = true })
            .heightIn(min = 64.dp).padding(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        // Langes Drücken: für Planer Einplanen, dazu Route, Foto, Tagebuch, Mangel direkt aus der Liste.
        Box { SiteQuickMenu(menu, { menu = false }, b.id, b.addressLine, b.latitude, b.longitude) }
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Text(b.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Secondary(listOfNotNull(b.numberText, b.city?.trim()?.ifEmpty { null } ?: b.addressLine).joinToString(", "), maxLines = 1)
            if (job != null) Text(SiteList.appointmentText(job, today), maxLines = 1, overflow = TextOverflow.Ellipsis,
                color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelLarge)
        }
        Spacer(Modifier.width(8.dp))
        SyncMark(b.syncState)
        PhaseChip(b.phase, Modifier.padding(start = 8.dp))
    }
}

/** Suchfeld wie auf iOS: Kartenfläche mit Rahmen, abgerundet. */
@Composable
fun SearchField(value: String, onChange: (String) -> Unit, placeholder: String, modifier: Modifier = Modifier) {
    TextField(
        value = value, onValueChange = onChange, singleLine = true, placeholder = { Text(placeholder, maxLines = 1, overflow = TextOverflow.Ellipsis) },
        leadingIcon = { Icon(Icons.Filled.Search, null) },
        trailingIcon = { if (value.isNotEmpty()) IconButton(onClick = { onChange("") }) { Icon(Icons.Filled.Close, "Suche leeren") } },
        shape = RoundedCornerShape(FieldRadius), modifier = modifier.fillMaxWidth().border(1.dp, tones.separator, RoundedCornerShape(FieldRadius)),
        colors = TextFieldDefaults.colors(
            focusedContainerColor = tones.card, unfocusedContainerColor = tones.card,
            focusedIndicatorColor = Color.Transparent, unfocusedIndicatorColor = Color.Transparent,
        ),
    )
}

/** Ähnliche Kunden: gleicher Nachname bzw. Name enthalten, bevorzugt im selben Ort (wie DuplicateFinder auf iOS). */
fun duplicates(contacts: List<de.estrichone.core.Contact>, name: String, city: String): List<de.estrichone.core.Contact> {
    val words = name.lowercase().split(' ', ',', '-').filter { it.length >= 3 && it !in setOf("familie", "herr", "frau", "gmbh", "und") }
    if (words.isEmpty()) return emptyList()
    return contacts.filter { c -> val n = c.name.lowercase(); words.any { n.contains(it) } }
        .sortedByDescending { it.city.equals(city.trim(), ignoreCase = true) }.take(3)
}

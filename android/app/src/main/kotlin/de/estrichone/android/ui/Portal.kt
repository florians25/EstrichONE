package de.estrichone.android.ui

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.pdf.PdfRenderer
import android.net.Uri
import android.os.ParcelFileDescriptor
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.automirrored.outlined.Logout
import androidx.compose.material.icons.automirrored.outlined.Send
import androidx.compose.material.icons.outlined.AccountCircle
import androidx.compose.material.icons.outlined.AddAPhoto
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material.icons.outlined.CalendarMonth
import androidx.compose.material.icons.outlined.Call
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.Close
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Directions
import androidx.compose.material.icons.outlined.DoneAll
import androidx.compose.material.icons.outlined.Done
import androidx.compose.material.icons.outlined.Email
import androidx.compose.material.icons.outlined.EventAvailable
import androidx.compose.material.icons.outlined.Image
import androidx.compose.material.icons.outlined.Info
import androidx.compose.material.icons.outlined.NoteAdd
import androidx.compose.material.icons.outlined.Person
import androidx.compose.material.icons.outlined.PhotoLibrary
import androidx.compose.material.icons.outlined.PictureAsPdf
import androidx.compose.material.icons.outlined.Refresh
import androidx.compose.material.icons.outlined.Schedule
import androidx.compose.material.icons.outlined.Search
import androidx.compose.material.icons.outlined.Share
import androidx.compose.material.icons.outlined.Upload
import androidx.compose.material.icons.outlined.UploadFile
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.PrimaryScrollableTabRow
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.material3.Tab
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import de.estrichone.android.AppModel
import de.estrichone.android.Session
import de.estrichone.android.support.Links
import de.estrichone.core.ApiException
import de.estrichone.core.Portal
import de.estrichone.core.PortalBadge
import de.estrichone.core.PortalFile
import de.estrichone.core.PortalMessage
import de.estrichone.core.PortalProfile
import de.estrichone.core.PortalSite
import de.estrichone.core.PortalSiteDetail
import de.estrichone.core.companyLogo
import de.estrichone.core.portalCalendar
import de.estrichone.core.portalFile
import de.estrichone.core.portalMessage
import de.estrichone.core.portalProfile
import de.estrichone.core.portalSite
import de.estrichone.core.portalSites
import de.estrichone.core.portalUpload
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File

/** Reiter einer Baustelle im Portal. */
enum class PortalTab(val title: String) { Overview("Übersicht"), Documents("Pläne und Dokumente"), Photos("Fotos"), Appointments("Termine"), Messages("Nachrichten") }

private enum class SiteFilter(val title: String) { All("Alle"), News("Neuigkeiten"), Week("Termine in 7 Tagen") }

/**
 * Subunternehmerportal (docs/subunternehmerportal.md): Für ein Portalkonto ersetzt es Reiter und Abgleich. Begrüßung, Karten der
 * freigegebenen Baustellen mit dezenten Kennzeichen (neue Dateien, neue Antworten, Ablauf), je Baustelle Reiter für Übersicht, Pläne
 * und Dokumente, Fotos, Termine und Nachrichten. Alles online; Freigabe, Zeitraum und Bereiche prüft der Server bei jeder Anfrage.
 */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun PortalScreen(model: AppModel, session: Session, initialSite: String? = null, initialTab: PortalTab = PortalTab.Overview) {
    val context = LocalContext.current
    var profile by remember { mutableStateOf<PortalProfile?>(null) }
    var logo by remember { mutableStateOf<ImageBitmap?>(null) }
    var sites by remember { mutableStateOf<List<PortalSite>>(emptyList()) }
    var loading by remember { mutableStateOf(true) }
    var error by remember { mutableStateOf<String?>(null) }
    var openSite by remember { mutableStateOf(initialSite) }
    var menu by remember { mutableStateOf(false) }
    var confirmSignOut by remember { mutableStateOf(false) }
    var query by remember { mutableStateOf("") }
    var filter by remember { mutableStateOf(SiteFilter.All) }
    val scope = rememberCoroutineScope()

    suspend fun load() {
        loading = true
        try {
            val loaded = session.api.portalProfile()
            profile = loaded
            sites = session.api.portalSites()
            error = null
            if (loaded.hasLogo && logo == null) {
                logo = withContext(Dispatchers.IO) {
                    runCatching { session.api.companyLogo() }.getOrNull()?.let { BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() }
                }
            }
        } catch (e: Exception) {
            error = e.message ?: "Die Baustellen konnten nicht geladen werden."
        }
        loading = false
    }
    LaunchedEffect(Unit) { load() }

    val current = openSite
    if (current != null) {
        BackHandler { openSite = null; scope.launch { load() } }
        PortalSiteScreen(session, sites.firstOrNull { it.id == current }, current, if (current == initialSite) initialTab else PortalTab.Overview) {
            openSite = null
            scope.launch { load() }
        }
        return
    }

    val today = Portal.today()
    val week = java.time.LocalDate.parse(today).plusDays(7).toString()
    val visible = sites.filter { site ->
        val text = listOfNotNull(site.number, site.title, site.address).joinToString(" ")
        (query.isBlank() || text.contains(query.trim(), ignoreCase = true)) && when (filter) {
            SiteFilter.All -> true
            SiteFilter.News -> site.badges.isNotEmpty()
            SiteFilter.Week -> site.nextAppointment?.let { it.date <= week && it.isUpcoming(today) } ?: false
        }
    }

    Scaffold(
        containerColor = tones.canvas,
        topBar = {
            HeaderStatusBar()
            TopAppBar(
                title = {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                        val image = logo
                        if (image != null) {
                            Image(image, "Logo ${profile?.companyName ?: ""}", modifier = Modifier.clip(RoundedCornerShape(8.dp)).background(Color.White).padding(4.dp).heightIn(max = 28.dp).widthIn(max = 96.dp), contentScale = ContentScale.Fit)
                        } else {
                            Icon(Icons.Outlined.Apartment, null, tint = Color.White)
                        }
                        Column {
                            Text(profile?.companyName ?: "Subunternehmerportal", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold, maxLines = 1)
                            Text("Subunternehmerportal", style = MaterialTheme.typography.bodySmall, color = HeaderSecondary)
                        }
                    }
                },
                modifier = Modifier.background(headerBrush()), colors = headerColors(),
                actions = {
                    IconButton(onClick = { menu = true }, modifier = Modifier.testTag("portalAccount")) { Icon(Icons.Outlined.AccountCircle, "Konto") }
                    DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                        DropdownMenuItem(text = { Text(session.user.displayName) }, onClick = {}, enabled = false, leadingIcon = { Icon(Icons.Outlined.Person, null) })
                        DropdownMenuItem(text = { Text("Alle Termine in den Kalender") }, enabled = sites.isNotEmpty(), onClick = {
                            menu = false
                            scope.launch {
                                session.api.portalCalendar()?.let { if (!Links.open(context, it, "Termine.ics", "text/calendar")) Links.share(context, it, "Termine.ics", "text/calendar") }
                            }
                        }, leadingIcon = { Icon(Icons.Outlined.EventAvailable, null) })
                        DropdownMenuItem(text = { Text("Aktualisieren") }, onClick = { menu = false; scope.launch { load() } },
                            leadingIcon = { Icon(Icons.Outlined.Refresh, null) })
                        DropdownMenuItem(text = { Text("Abmelden") }, onClick = { menu = false; confirmSignOut = true },
                            leadingIcon = { Icon(Icons.AutoMirrored.Outlined.Logout, null) })
                    }
                },
            )
        },
    ) { padding ->
        PullToRefreshBox(isRefreshing = loading && sites.isNotEmpty(), onRefresh = { scope.launch { load() } }, modifier = Modifier.padding(padding).fillMaxSize()) {
            LazyColumn(contentPadding = PaddingValues(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
                item {
                    Column(Modifier.padding(bottom = Space.s)) {
                        val hour = java.time.LocalTime.now(de.estrichone.core.Dates.zone).hour
                        Text(Portal.greeting(profile?.displayName ?: session.user.displayName, hour), style = MaterialTheme.typography.headlineSmall,
                            fontWeight = FontWeight.SemiBold, modifier = Modifier.testTag("portalGreeting"))
                        profile?.let {
                            Text("${it.subcontractorName}: ${if (sites.size == 1) "1 freigegebene Baustelle" else "${sites.size} freigegebene Baustellen"} von ${it.companyName}.",
                                style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
                        }
                    }
                }
                if (sites.size > 1) {
                    item {
                        OutlinedTextField(query, { query = it }, placeholder = { Text("Baustelle, Ort oder Nummer suchen") }, singleLine = true,
                            leadingIcon = { Icon(Icons.Outlined.Search, null) }, modifier = Modifier.fillMaxWidth())
                    }
                    item {
                        Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                            SiteFilter.entries.forEach { f -> FilterChip(selected = filter == f, onClick = { filter = f }, label = { Text(f.title) }) }
                        }
                    }
                }
                if (loading && sites.isEmpty()) {
                    item { Box(Modifier.fillMaxWidth().padding(Space.xl), contentAlignment = Alignment.Center) { CircularProgressIndicator() } }
                } else if (sites.isEmpty()) {
                    item {
                        EmptyState(Icons.Outlined.Apartment, "Zurzeit keine Baustelle freigegeben",
                            "Sobald das Büro Ihnen eine Baustelle freigibt, erscheint sie hier. Bei Fragen wenden Sie sich an Ihren Ansprechpartner.")
                    }
                } else if (visible.isEmpty()) {
                    item { EmptyState(Icons.Outlined.Search, "Keine passende Baustelle", "Bitte passen Sie Suche oder Filter an.") }
                }
                items(visible, key = { it.id }) { site -> PortalSiteCard(site) { openSite = site.id } }
                error?.let { item { Text(it, color = MaterialTheme.colorScheme.error) } }
            }
        }
    }

    if (confirmSignOut) {
        AlertDialog(
            onDismissRequest = { confirmSignOut = false },
            title = { Text("Abmelden?") },
            text = { Text("Abmelden beendet die Sitzung auf diesem Gerät.") },
            confirmButton = { TextButton(onClick = { confirmSignOut = false; model.signOut() }) { Text("Abmelden") } },
            dismissButton = { TextButton(onClick = { confirmSignOut = false }) { Text("Abbrechen") } },
        )
    }
}

/** Karte einer Baustelle: Titel, Adresse, Zeitraum, nächster Termin und Kennzeichen. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun PortalSiteCard(site: PortalSite, onOpen: () -> Unit) {
    SectionCard(Modifier.testTag("portalSite").clip(RoundedCornerShape(CardRadius)).clickable(onClickLabel = "Baustelle öffnen", onClick = onOpen),
        padding = PaddingValues(Space.l)) {
        Row(verticalAlignment = Alignment.Top, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
            Box(Modifier.size(44.dp).clip(RoundedCornerShape(12.dp)).background(tones.infoSoft), contentAlignment = Alignment.Center) {
                Icon(Icons.Outlined.Apartment, null, tint = MaterialTheme.colorScheme.primary)
            }
            Column(Modifier.weight(1f)) {
                site.number?.let { Text(it, style = MaterialTheme.typography.labelMedium, color = tones.textSecondary) }
                Text(site.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                Text(site.address.ifBlank { "Adresse folgt" }, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
            }
        }
        Spacer(Modifier.height(Space.m))
        PortalFact(Icons.Outlined.Schedule, "Freigabe", site.period)
        Spacer(Modifier.height(Space.s))
        PortalFact(Icons.Outlined.CalendarMonth, "Nächster Termin", site.nextAppointment?.let { "${it.text}: ${it.title}" } ?: "Kein Termin geplant")
        if (site.badges.isNotEmpty()) {
            Spacer(Modifier.height(Space.m))
            PortalBadges(site.badges)
        }
    }
}

@Composable
private fun PortalFact(icon: ImageVector, label: String, value: String, tint: Color = tones.textSecondary) {
    Row(verticalAlignment = Alignment.Top, horizontalArrangement = Arrangement.spacedBy(Space.s)) {
        Icon(icon, null, tint = tint, modifier = Modifier.size(18.dp).padding(top = 2.dp))
        Column {
            Text(label, style = MaterialTheme.typography.labelSmall, color = tones.textSecondary)
            Text(value, style = MaterialTheme.typography.bodyMedium)
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun PortalBadges(badges: List<PortalBadge>) {
    FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        badges.forEach { badge ->
            val warning = badge.kind == PortalBadge.Kind.Expiry
            val color = if (warning) tones.warning else MaterialTheme.colorScheme.primary
            Row(Modifier.clip(CircleShape).background(if (warning) tones.warningSoft else tones.infoSoft).padding(horizontal = Space.s, vertical = Space.xs),
                verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.xs)) {
                Icon(when (badge.kind) {
                    PortalBadge.Kind.Files -> Icons.Outlined.NoteAdd
                    PortalBadge.Kind.Messages -> Icons.Outlined.ChatBubbleOutline
                    PortalBadge.Kind.Expiry -> Icons.Outlined.Schedule
                }, null, tint = color, modifier = Modifier.size(14.dp))
                Text(badge.text, style = MaterialTheme.typography.labelMedium, color = color, fontWeight = FontWeight.SemiBold)
            }
        }
    }
}

/** Datei aus dem Portal, die gerade angesehen wird (PDF oder Bild im Vollbild). */
private data class Viewing(val file: PortalFile, val bytes: ByteArray)

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
private fun PortalSiteScreen(session: Session, summary: PortalSite?, siteId: String, initialTab: PortalTab, back: () -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val snackbar = remember { SnackbarHostState() }
    var detail by remember { mutableStateOf<PortalSiteDetail?>(null) }
    var error by remember { mutableStateOf<String?>(null) }
    var progress by remember { mutableStateOf<Pair<Int, Int>?>(null) }
    var message by remember { mutableStateOf("") }
    var tab by remember { mutableStateOf(initialTab) }
    var query by remember { mutableStateOf("") }
    var viewing by remember { mutableStateOf<Viewing?>(null) }
    var gallery by remember { mutableStateOf<Int?>(null) }
    var uploadMenu by remember { mutableStateOf(false) }
    val site = detail?.site ?: summary

    suspend fun load() {
        try {
            detail = session.api.portalSite(siteId)
            error = null
        } catch (e: ApiException) {
            error = if (e.status == 404) "Diese Baustelle ist nicht (mehr) für Sie freigegeben." else e.message
        } catch (e: Exception) {
            error = e.message
        }
    }
    LaunchedEffect(siteId) { load() }

    fun upload(files: List<Triple<ByteArray, String, String>>, kind: String) {
        if (files.isEmpty()) return
        scope.launch {
            progress = 0 to files.size
            val failed = mutableListOf<String>()
            files.forEachIndexed { i, (bytes, name, type) ->
                try {
                    session.api.portalUpload(siteId, bytes, name, type, if (kind == "auto") (if (type.startsWith("image/") && type != "image/heic") "photo" else "document") else kind)
                } catch (e: Exception) {
                    failed += "$name: ${e.message}"
                }
                progress = (i + 1) to files.size
            }
            progress = null
            val done = files.size - failed.size
            error = failed.takeIf { it.isNotEmpty() }?.joinToString("\n")
            load()
            if (done > 0) snackbar.showSnackbar(if (done == 1) "Hochgeladen. Das Büro wird benachrichtigt." else "$done Dateien hochgeladen. Das Büro wird benachrichtigt.")
        }
    }

    fun read(uri: Uri, fallbackName: String): Triple<ByteArray, String, String>? {
        val bytes = runCatching { context.contentResolver.openInputStream(uri)?.use { it.readBytes() } }.getOrNull() ?: return null
        val type = context.contentResolver.getType(uri) ?: "application/octet-stream"
        val name = runCatching {
            context.contentResolver.query(uri, arrayOf(android.provider.OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c ->
                if (c.moveToFirst()) c.getString(0) else null
            }
        }.getOrNull() ?: fallbackName
        return Triple(bytes, name, type)
    }

    var capture by remember { mutableStateOf<Pair<File, Uri>?>(null) }
    val camera = rememberLauncherForActivityResult(ActivityResultContracts.TakePicture()) { ok ->
        val file = capture?.first
        if (ok && file != null) runCatching { file.readBytes() }.getOrNull()?.let { upload(listOf(Triple(it, "Foto.jpg", "image/jpeg")), "photo") }
        file?.delete()
    }
    val pickPhotos = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(20)) { uris: List<Uri> ->
        upload(uris.mapIndexedNotNull { i, uri -> read(uri, "Foto ${i + 1}.jpg") }, "photo")
    }
    val pickDocuments = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris: List<Uri> ->
        upload(uris.mapIndexedNotNull { i, uri -> read(uri, "Dokument ${i + 1}") }, "auto")
    }

    fun open(file: PortalFile) {
        val d = detail
        if (file.isPhoto && d != null) {
            gallery = d.allPhotos.indexOfFirst { it.id == file.id }.coerceAtLeast(0)
            return
        }
        scope.launch {
            try {
                val bytes = session.api.portalFile(siteId, file.id) ?: return@launch
                if (file.isPdf || file.contentType.startsWith("image/")) viewing = Viewing(file, bytes)
                else if (!Links.open(context, bytes, file.name, file.contentType)) Links.share(context, bytes, file.name, file.contentType)
            } catch (e: Exception) {
                error = e.message
            }
        }
    }

    fun calendar() {
        scope.launch {
            val bytes = session.api.portalCalendar(siteId) ?: return@launch
            val name = "${site?.title ?: "Termine"}.ics"
            if (!Links.open(context, bytes, name, "text/calendar")) Links.share(context, bytes, name, "text/calendar")
        }
    }

    val tabs = buildList {
        add(PortalTab.Overview)
        val d = detail
        if (site?.areas?.plans == true || site?.areas?.documents == true || d?.uploads?.any { !it.isPhoto } == true) add(PortalTab.Documents)
        if (site?.areas?.photos == true || site?.areas?.upload == true) add(PortalTab.Photos)
        if (site?.areas?.appointments == true) add(PortalTab.Appointments)
        if (site?.areas?.messages == true) add(PortalTab.Messages)
    }
    if (detail != null && tab !in tabs) tab = PortalTab.Overview

    Scaffold(
        containerColor = tones.canvas,
        snackbarHost = { SnackbarHost(snackbar) },
        topBar = {
            Column {
                HeaderStatusBar()
                TopAppBar(
                    title = { Text(site?.title ?: "Baustelle", style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold, maxLines = 1) },
                    navigationIcon = { IconButton(onClick = back) { Icon(Icons.AutoMirrored.Filled.ArrowBack, "Zurück") } },
                    actions = {
                        if (site?.areas?.upload == true) {
                            IconButton(onClick = { uploadMenu = true }, enabled = progress == null, modifier = Modifier.testTag("portalUpload")) {
                                Icon(Icons.Outlined.Upload, "Hochladen")
                            }
                            DropdownMenu(expanded = uploadMenu, onDismissRequest = { uploadMenu = false }) {
                                DropdownMenuItem(text = { Text("Foto aufnehmen") }, leadingIcon = { Icon(Icons.Outlined.AddAPhoto, null) }, onClick = {
                                    uploadMenu = false
                                    val target = Links.captureUri(context, "portal-${System.currentTimeMillis()}.jpg")
                                    capture = target
                                    camera.launch(target.second)
                                })
                                DropdownMenuItem(text = { Text("Fotos auswählen") }, leadingIcon = { Icon(Icons.Outlined.PhotoLibrary, null) }, onClick = {
                                    uploadMenu = false
                                    pickPhotos.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly))
                                })
                                DropdownMenuItem(text = { Text("Dokumente auswählen") }, leadingIcon = { Icon(Icons.Outlined.UploadFile, null) }, onClick = {
                                    uploadMenu = false
                                    pickDocuments.launch(arrayOf("application/pdf", "image/*", "*/*"))
                                })
                            }
                        }
                    },
                    modifier = Modifier.background(headerBrush()), colors = headerColors(),
                )
                if (tabs.size > 1) {
                    PrimaryScrollableTabRow(selectedTabIndex = tabs.indexOf(tab).coerceAtLeast(0), containerColor = tones.canvas, edgePadding = Space.l) {
                        tabs.forEach { t ->
                            val count = when (t) {
                                PortalTab.Documents -> detail?.allDocuments?.count { it.isNew } ?: 0
                                PortalTab.Messages -> site?.unreadMessages ?: 0
                                else -> 0
                            }
                            Tab(selected = tab == t, onClick = { tab = t }, text = { Text(if (count > 0) "${t.title} ($count)" else t.title) })
                        }
                    }
                }
            }
        },
        bottomBar = {
            if (tab == PortalTab.Messages && site?.areas?.messages == true) {
                Surface(color = tones.card, tonalElevation = 2.dp) {
                    Row(Modifier.fillMaxWidth().imePadding().padding(horizontal = Space.l, vertical = Space.s), verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                        OutlinedTextField(message, { message = it }, placeholder = { Text("Nachricht an das Büro") }, maxLines = 5,
                            modifier = Modifier.weight(1f).testTag("portalMessage"))
                        IconButton(onClick = {
                            val text = message.trim()
                            scope.launch {
                                try {
                                    session.api.portalMessage(siteId, text)
                                    message = ""
                                    load()
                                    snackbar.showSnackbar("Nachricht gesendet. Das Büro wird benachrichtigt.")
                                } catch (e: Exception) {
                                    error = e.message
                                }
                            }
                        }, enabled = message.isNotBlank(), modifier = Modifier.testTag("portalSend")) { Icon(Icons.AutoMirrored.Outlined.Send, "Senden") }
                    }
                }
            }
        },
    ) { padding ->
        val d = detail
        LazyColumn(Modifier.padding(padding).fillMaxSize(), contentPadding = PaddingValues(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
            progress?.let { (done, total) ->
                item {
                    SectionCard(padding = PaddingValues(Space.l)) {
                        Text("Hochladen $done von $total", style = MaterialTheme.typography.bodyMedium)
                        Spacer(Modifier.height(Space.s))
                        LinearProgressIndicator(progress = { done.toFloat() / total.coerceAtLeast(1) }, modifier = Modifier.fillMaxWidth())
                    }
                }
            }
            if (site != null && tab == PortalTab.Overview) siteHeader(site, d, context)
            if (d != null && site != null) {
                when (tab) {
                    PortalTab.Overview -> overview(site, d, ::open)
                    PortalTab.Documents -> documents(d, query, { query = it }, ::open)
                    PortalTab.Photos -> photos(session, siteId, d, site.areas.upload) { gallery = it }
                    PortalTab.Appointments -> appointments(d, ::calendar)
                    PortalTab.Messages -> messages(d)
                }
            } else if (error == null) {
                item { Box(Modifier.fillMaxWidth().padding(Space.xl), contentAlignment = Alignment.Center) { CircularProgressIndicator() } }
            }
            error?.let { item { SectionCard(padding = PaddingValues(Space.l)) { RowItem(it, icon = Icons.Outlined.Info, titleColor = MaterialTheme.colorScheme.error) } } }
        }
    }

    viewing?.let { v -> PortalFileViewer(v.file, v.bytes) { viewing = null } }
    gallery?.let { start -> detail?.let { d -> PortalGallery(session, siteId, d.allPhotos, start) { gallery = null } } }
}

private fun LazyListScope.siteHeader(site: PortalSite, detail: PortalSiteDetail?, context: android.content.Context) {
    item {
        SectionCard(padding = PaddingValues(Space.l)) {
            site.number?.let { Text(it, style = MaterialTheme.typography.labelMedium, color = tones.textSecondary) }
            Text(site.title, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.SemiBold)
            Text(site.address.ifBlank { "Adresse folgt" }, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
            Spacer(Modifier.height(Space.m))
            val ends = site.endsInDays
            val period = when (ends) {
                null -> site.period
                0 -> "${site.period}, endet heute"
                1 -> "${site.period}, endet morgen"
                else -> "${site.period}, endet in $ends Tagen"
            }
            PortalFact(Icons.Outlined.Schedule, "Freigabe", period, tint = if (ends != null) tones.warning else tones.textSecondary)
            if (site.latitude != null || site.address.isNotBlank()) {
                Spacer(Modifier.height(Space.m))
                OutlinedButton(onClick = { Links.route(context, site.address, site.latitude, site.longitude) }, modifier = Modifier.testTag("portalRoute")) {
                    Icon(Icons.Outlined.Directions, null); Spacer(Modifier.size(Space.s)); Text("Route")
                }
            }
        }
    }
    val contacts = detail?.contacts.orEmpty()
    if (contacts.isNotEmpty()) {
        item { GroupLabel("Ansprechpartner") }
        item {
            SectionCard {
                contacts.forEachIndexed { i, contact ->
                    if (i > 0) RowDivider()
                    RowItem(contact.name, icon = Icons.Outlined.Person, subtitle = contact.role) {
                        contact.phone?.let { phone -> IconButton(onClick = { Links.call(context, phone) }) { Icon(Icons.Outlined.Call, "${contact.name} anrufen") } }
                        contact.email?.let { mail -> IconButton(onClick = { Links.mail(context, mail) }) { Icon(Icons.Outlined.Email, "E-Mail an ${contact.name}") } }
                    }
                }
            }
        }
    }
}

private fun LazyListScope.overview(site: PortalSite, d: PortalSiteDetail, open: (PortalFile) -> Unit) {
    if (site.areas.info && d.info != null) {
        item { GroupLabel("Hinweis vom Büro") }
        item { SectionCard(padding = PaddingValues(Space.l)) { Text(d.info ?: "", style = MaterialTheme.typography.bodyLarge) } }
    }
    if (site.areas.info && d.siteNotes != null) {
        item { GroupLabel("Hinweise und Zugang") }
        item { SectionCard(padding = PaddingValues(Space.l)) { Text(d.siteNotes ?: "", style = MaterialTheme.typography.bodyLarge) } }
    }
    val news = d.allDocuments.filter { it.isNew } + d.allPhotos.filter { it.isNew }
    if (news.isNotEmpty()) {
        item { GroupLabel("Neu seit Ihrem letzten Besuch") }
        item { SectionCard { news.forEachIndexed { i, f -> if (i > 0) RowDivider(); FileRow(f) { open(f) } } } }
    }
    if (site.areas.appointments) {
        val today = Portal.today()
        val upcoming = d.appointments.filter { it.isUpcoming(today) }.take(3)
        item { GroupLabel("Nächste Termine") }
        item {
            SectionCard {
                if (upcoming.isEmpty()) RowItem("Kein Termin geplant.", icon = Icons.Outlined.CalendarMonth)
                upcoming.forEachIndexed { i, a ->
                    if (i > 0) RowDivider()
                    RowItem(a.title, icon = Icons.Outlined.CalendarMonth, subtitle = a.text)
                }
            }
        }
    }
}

private fun LazyListScope.documents(d: PortalSiteDetail, query: String, onQuery: (String) -> Unit, open: (PortalFile) -> Unit) {
    item {
        OutlinedTextField(query, onQuery, placeholder = { Text("Pläne und Dokumente suchen") }, singleLine = true,
            leadingIcon = { Icon(Icons.Outlined.Search, null) }, modifier = Modifier.fillMaxWidth().testTag("portalDocSearch"))
    }
    val groups = Portal.groupFiles(d.allDocuments.filter { Portal.matches(it, query) })
    if (groups.isEmpty()) {
        item {
            if (query.isBlank()) EmptyState(Icons.Outlined.Description, "Keine Pläne und Dokumente", "Das Büro hat für diese Baustelle noch nichts freigegeben.")
            else EmptyState(Icons.Outlined.Search, "Keine passende Datei", "Bitte passen Sie die Suche an.")
        }
    }
    groups.forEach { group ->
        item(key = "group-${group.name}") { GroupLabel(group.name) }
        item(key = "files-${group.name}") {
            SectionCard { group.files.forEachIndexed { i, f -> if (i > 0) RowDivider(); FileRow(f) { open(f) } } }
        }
    }
}

@Composable
private fun FileRow(file: PortalFile, onClick: () -> Unit) {
    val size = if (file.sizeBytes >= 1_048_576) "%.1f MB".format(java.util.Locale.GERMANY, file.sizeBytes / 1_048_576.0) else "${(file.sizeBytes / 1024).coerceAtLeast(1)} KB"
    RowItem(file.name, icon = if (file.isPhoto) Icons.Outlined.Image else if (file.isPdf) Icons.Outlined.PictureAsPdf else Icons.Outlined.Description,
        subtitle = listOfNotNull(if (file.own) "Von Ihnen hochgeladen" else null, size, Portal.day(file.createdAt)).joinToString(", "), onClick = onClick) {
        if (file.isNew) {
            Text("Neu", style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.primary, fontWeight = FontWeight.SemiBold,
                modifier = Modifier.clip(CircleShape).background(tones.infoSoft).padding(horizontal = Space.s, vertical = 2.dp))
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
private fun LazyListScope.photos(session: Session, siteId: String, d: PortalSiteDetail, canUpload: Boolean, openAt: (Int) -> Unit) {
    val list = d.allPhotos
    if (list.isEmpty()) {
        item {
            EmptyState(Icons.Outlined.PhotoLibrary, "Noch keine Fotos",
                if (canUpload) "Über „Hochladen“ oben senden Sie Fotos an das Büro." else "Für diese Baustelle sind keine Fotos freigegeben.")
        }
        return
    }
    item {
        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            list.forEachIndexed { i, photo -> PortalThumbnail(session, siteId, photo) { openAt(i) } }
        }
    }
    item { Text("Tippen öffnet die Galerie im Vollbild. Wischen blättert.", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
}

private fun LazyListScope.appointments(d: PortalSiteDetail, calendar: () -> Unit) {
    if (d.appointments.isEmpty()) {
        item { EmptyState(Icons.Outlined.CalendarMonth, "Keine Termine", "Das Büro hat noch keine Termine eingetragen.") }
        return
    }
    val today = Portal.today()
    d.appointments.groupBy { it.date }.toSortedMap().forEach { (day, list) ->
        item(key = "day-$day") { GroupLabel(Portal.agendaDay(day, today)) }
        item(key = "list-$day") {
            SectionCard {
                list.forEachIndexed { i, a ->
                    if (i > 0) RowDivider()
                    RowItem(a.title, icon = Icons.Outlined.CalendarMonth, subtitle = listOfNotNull(Portal.appointmentTime(a), a.note).joinToString("\n"),
                        iconTint = if (a.isUpcoming(today)) MaterialTheme.colorScheme.primary else tones.textTertiary)
                }
            }
        }
    }
    item {
        OutlinedButton(onClick = calendar, modifier = Modifier.fillMaxWidth().testTag("portalCalendar")) {
            Icon(Icons.Outlined.EventAvailable, null); Spacer(Modifier.size(Space.s)); Text("In den Kalender übernehmen")
        }
    }
}

private fun LazyListScope.messages(d: PortalSiteDetail) {
    if (d.messages.isEmpty()) {
        item {
            Text("Noch keine Nachrichten. Schreiben Sie dem Büro, zum Beispiel: fertig, Behinderung oder Rückfrage.",
                style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
        }
    }
    items(d.messages, key = { it.id }) { m -> PortalBubble(m) }
}

/** Nachricht als Sprechblase: eigene rechts, Büro links; Zeitstempel und bei eigenen der Lesestatus. */
@Composable
private fun PortalBubble(m: PortalMessage) {
    val own = !m.fromOffice
    Row(Modifier.fillMaxWidth(), horizontalArrangement = if (own) Arrangement.End else Arrangement.Start) {
        Column(
            Modifier.widthIn(max = 320.dp).clip(RoundedCornerShape(16.dp)).background(if (own) tones.infoSoft else tones.card)
                .then(if (own) Modifier else Modifier.border(0.5.dp, tones.separator, RoundedCornerShape(16.dp)))
                .padding(horizontal = Space.m, vertical = Space.s),
            horizontalAlignment = if (own) Alignment.End else Alignment.Start,
        ) {
            if (!own) Text("${m.authorName}, Büro", style = MaterialTheme.typography.labelMedium, color = tones.textSecondary, fontWeight = FontWeight.SemiBold)
            Text(m.text, style = MaterialTheme.typography.bodyLarge)
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.xs)) {
                Text(messageTime(m.createdAt), style = MaterialTheme.typography.labelSmall, color = tones.textSecondary)
                if (own) {
                    Icon(if (m.readAt == null) Icons.Outlined.Done else Icons.Outlined.DoneAll, null, tint = tones.textSecondary, modifier = Modifier.size(14.dp))
                    Text(m.status, style = MaterialTheme.typography.labelSmall, color = tones.textSecondary)
                }
            }
        }
    }
}

/** Zeitstempel: heute nur Uhrzeit, sonst Datum und Uhrzeit (deutsche Zeit). */
internal fun messageTime(iso: String, now: java.time.ZonedDateTime = java.time.ZonedDateTime.now(de.estrichone.core.Dates.zone)): String {
    val at = runCatching { java.time.OffsetDateTime.parse(iso).atZoneSameInstant(de.estrichone.core.Dates.zone) }.getOrNull() ?: return Portal.day(iso)
    val time = "%02d:%02d".format(java.util.Locale.ROOT, at.hour, at.minute)
    return if (at.toLocalDate() == now.toLocalDate()) time else "${Portal.day(at.toLocalDate().toString())}, $time"
}

@Composable
private fun PortalThumbnail(session: Session, siteId: String, file: PortalFile, onClick: () -> Unit) {
    var image by remember(file.id) { mutableStateOf<ImageBitmap?>(null) }
    LaunchedEffect(file.id) {
        image = withContext(Dispatchers.IO) {
            runCatching { session.api.portalFile(siteId, file.id, if (file.hasPreview) "thumb" else null) }.getOrNull()
                ?.let { BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() }
        }
    }
    Box(Modifier.size(104.dp).clip(RoundedCornerShape(10.dp)).background(tones.fill).clickable(onClickLabel = "Foto öffnen", onClick = onClick)
        .semantics { contentDescription = file.caption ?: file.name }, contentAlignment = Alignment.Center) {
        val bitmap = image
        if (bitmap != null) Image(bitmap, null, contentScale = ContentScale.Crop, modifier = Modifier.fillMaxSize())
        else Icon(Icons.Outlined.Image, null, tint = tones.textTertiary)
        if (file.isNew) Box(Modifier.align(Alignment.TopEnd).padding(Space.xs).size(10.dp).clip(CircleShape).background(MaterialTheme.colorScheme.primary))
    }
}

/** Vollbild mit Leiste: Titel, Teilen, Schließen. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun FullScreen(title: String, onShare: () -> Unit, onClose: () -> Unit, content: @Composable () -> Unit) {
    Dialog(onDismissRequest = onClose, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Scaffold(
            containerColor = Color.Black,
            topBar = {
                TopAppBar(
                    title = { Text(title, maxLines = 1, color = Color.White) },
                    navigationIcon = { IconButton(onClick = onClose) { Icon(Icons.Outlined.Close, "Schließen", tint = Color.White) } },
                    actions = { IconButton(onClick = onShare) { Icon(Icons.Outlined.Share, "Teilen", tint = Color.White) } },
                    colors = TopAppBarDefaults.topAppBarColors(containerColor = Color.Black),
                )
            },
        ) { padding -> Box(Modifier.padding(padding).fillMaxSize()) { content() } }
    }
}

/** PDF (Seiten untereinander, mit PdfRenderer) bzw. Bild im Vollbild; Teilen über das System. */
@Composable
private fun PortalFileViewer(file: PortalFile, bytes: ByteArray, onClose: () -> Unit) {
    val context = LocalContext.current
    var pages by remember(file.id) { mutableStateOf<List<ImageBitmap>?>(null) }
    LaunchedEffect(file.id) {
        pages = withContext(Dispatchers.IO) {
            if (file.isPdf) renderPdf(context, bytes, file.name) else listOfNotNull(BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap())
        }
    }
    FullScreen(file.name, onShare = { Links.share(context, bytes, file.name, file.contentType) }, onClose = onClose) {
        val list = pages
        when {
            list == null -> Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { CircularProgressIndicator(color = Color.White) }
            list.isEmpty() -> Box(Modifier.fillMaxSize().padding(Space.xl), contentAlignment = Alignment.Center) {
                Text("Keine Vorschau möglich. Über „Teilen“ öffnen Sie die Datei mit einer anderen App.", color = Color.White)
            }
            else -> LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                itemsIndexed(list) { i, page ->
                    Image(page, "Seite ${i + 1}", contentScale = ContentScale.FillWidth, modifier = Modifier.fillMaxWidth().background(Color.White))
                }
            }
        }
    }
}

/** Seiten eines PDF als Bilder (Breite 1600 Pixel, höchstens 50 Seiten). */
private fun renderPdf(context: android.content.Context, bytes: ByteArray, name: String): List<ImageBitmap> = runCatching {
    val file = File(context.cacheDir, "portal-view-${name.hashCode()}.pdf").apply { writeBytes(bytes) }
    ParcelFileDescriptor.open(file, ParcelFileDescriptor.MODE_READ_ONLY).use { descriptor ->
        PdfRenderer(descriptor).use { renderer ->
            (0 until minOf(renderer.pageCount, 50)).map { index ->
                renderer.openPage(index).use { page ->
                    val width = 1600
                    val height = (width.toFloat() * page.height / page.width).toInt().coerceAtLeast(1)
                    val bitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888)
                    bitmap.eraseColor(android.graphics.Color.WHITE)
                    page.render(bitmap, null, null, PdfRenderer.Page.RENDER_MODE_FOR_DISPLAY)
                    bitmap.asImageBitmap()
                }
            }
        }
    }.also { file.delete() }
}.getOrDefault(emptyList())

/** Galerie im Vollbild: Wischen blättert, Teilen über das System. */
@Composable
private fun PortalGallery(session: Session, siteId: String, photos: List<PortalFile>, start: Int, onClose: () -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val pager = rememberPagerState(initialPage = start.coerceIn(0, (photos.size - 1).coerceAtLeast(0))) { photos.size }
    FullScreen(if (photos.isEmpty()) "Fotos" else "${pager.currentPage + 1} von ${photos.size}", onShare = {
        photos.getOrNull(pager.currentPage)?.let { photo ->
            scope.launch { session.api.portalFile(siteId, photo.id)?.let { Links.share(context, it, photo.name, photo.contentType) } }
        }
    }, onClose = onClose) {
        HorizontalPager(state = pager, modifier = Modifier.fillMaxSize()) { page ->
            val photo = photos[page]
            var image by remember(photo.id) { mutableStateOf<ImageBitmap?>(null) }
            LaunchedEffect(photo.id) {
                image = withContext(Dispatchers.IO) {
                    runCatching { session.api.portalFile(siteId, photo.id, if (photo.hasPreview) "display" else null) }.getOrNull()
                        ?.let { BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() }
                }
            }
            Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.Center, horizontalAlignment = Alignment.CenterHorizontally) {
                val bitmap = image
                if (bitmap != null) Image(bitmap, photo.caption ?: photo.name, contentScale = ContentScale.Fit, modifier = Modifier.fillMaxWidth().weight(1f))
                else CircularProgressIndicator(color = Color.White)
                photo.caption?.let { Text(it, color = Color.White, modifier = Modifier.padding(Space.m)) }
            }
        }
    }
}

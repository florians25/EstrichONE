package de.estrichone.android.ui

import android.graphics.BitmapFactory
import android.net.Uri
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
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
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Directions
import androidx.compose.material.icons.outlined.Image
import androidx.compose.material.icons.outlined.Info
import androidx.compose.material.icons.outlined.Person
import androidx.compose.material.icons.outlined.PhotoLibrary
import androidx.compose.material.icons.outlined.Place
import androidx.compose.material.icons.outlined.Refresh
import androidx.compose.material.icons.outlined.UploadFile
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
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
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import de.estrichone.android.AppModel
import de.estrichone.android.Session
import de.estrichone.android.support.Links
import de.estrichone.core.ApiException
import de.estrichone.core.Portal
import de.estrichone.core.PortalFile
import de.estrichone.core.PortalProfile
import de.estrichone.core.PortalSite
import de.estrichone.core.PortalSiteDetail
import de.estrichone.core.portalFile
import de.estrichone.core.portalMessage
import de.estrichone.core.portalProfile
import de.estrichone.core.portalSite
import de.estrichone.core.portalSites
import de.estrichone.core.portalUpload
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/**
 * Subunternehmerportal (docs/subunternehmerportal.md): Für ein Portalkonto ersetzt es Reiter und Abgleich. Nur freigegebene
 * Baustellen mit Ansprechpartnern, Hinweisen, Terminen, Plänen und Dokumenten, dazu Foto-Upload und Rückmeldung. Alles online;
 * Freigabe, Zeitraum und Bereiche prüft der Server bei jeder Anfrage.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun PortalScreen(model: AppModel, session: Session, initialSite: String? = null) {
    var profile by remember { mutableStateOf<PortalProfile?>(null) }
    var sites by remember { mutableStateOf<List<PortalSite>>(emptyList()) }
    var loading by remember { mutableStateOf(true) }
    var error by remember { mutableStateOf<String?>(null) }
    var openSite by remember { mutableStateOf(initialSite) }
    var menu by remember { mutableStateOf(false) }
    var confirmSignOut by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()

    suspend fun load() {
        loading = true
        try {
            profile = session.api.portalProfile()
            sites = session.api.portalSites()
            error = null
        } catch (e: Exception) {
            error = e.message ?: "Die Baustellen konnten nicht geladen werden."
        }
        loading = false
    }
    LaunchedEffect(Unit) { load() }

    val current = openSite
    if (current != null) {
        BackHandler { openSite = null }
        PortalSiteScreen(session, sites.firstOrNull { it.id == current }, current) { openSite = null }
        return
    }

    Scaffold(
        containerColor = tones.canvas,
        topBar = {
            TopAppBar(
                title = {
                    Column {
                        Text("Meine Baustellen", style = MaterialTheme.typography.titleLarge)
                        profile?.let { Text("${it.subcontractorName}, Portal von ${it.companyName}", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(containerColor = tones.canvas),
                actions = {
                    IconButton(onClick = { menu = true }, modifier = Modifier.testTag("portalAccount")) { Icon(Icons.Outlined.AccountCircle, "Konto") }
                    DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                        DropdownMenuItem(text = { Text(session.user.displayName) }, onClick = {}, enabled = false, leadingIcon = { Icon(Icons.Outlined.Person, null) })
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
                if (loading && sites.isEmpty()) {
                    item { Box(Modifier.fillMaxWidth().padding(Space.xl), contentAlignment = Alignment.Center) { CircularProgressIndicator() } }
                } else if (sites.isEmpty()) {
                    item {
                        EmptyState(Icons.Outlined.Apartment, "Keine Baustelle freigegeben",
                            "Zurzeit ist keine Baustelle für Sie freigegeben. Bei Fragen wenden Sie sich an Ihren Ansprechpartner im Büro.")
                    }
                }
                items(sites, key = { it.id }) { site ->
                    SectionCard {
                        RowItem(site.heading, icon = Icons.Outlined.Apartment, subtitle = siteSubtitle(site), showChevron = true,
                            modifier = Modifier.testTag("portalSite"), onClick = { openSite = site.id })
                    }
                }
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

private fun siteSubtitle(site: PortalSite): String = buildList {
    add(site.address.ifBlank { "Adresse folgt" })
    add("Freigabe: ${site.period}")
    site.nextAppointment?.let { add("Nächster Termin: ${it.text}, ${it.title}") }
}.joinToString("\n")

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
private fun PortalSiteScreen(session: Session, summary: PortalSite?, siteId: String, back: () -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val snackbar = remember { SnackbarHostState() }
    var detail by remember { mutableStateOf<PortalSiteDetail?>(null) }
    var error by remember { mutableStateOf<String?>(null) }
    var uploading by remember { mutableStateOf(false) }
    var message by remember { mutableStateOf("") }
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
            uploading = true
            val failed = mutableListOf<String>()
            for ((bytes, name, type) in files) {
                try {
                    session.api.portalUpload(siteId, bytes, name, type, kind)
                } catch (e: Exception) {
                    failed += "$name: ${e.message}"
                }
            }
            uploading = false
            val done = files.size - failed.size
            if (done > 0) snackbar.showSnackbar(if (done == 1) "Hochgeladen. Das Büro wird benachrichtigt." else "$done Dateien hochgeladen.")
            error = failed.takeIf { it.isNotEmpty() }?.joinToString("\n")
            load()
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

    var capture by remember { mutableStateOf<Pair<java.io.File, Uri>?>(null) }
    val camera = rememberLauncherForActivityResult(ActivityResultContracts.TakePicture()) { ok ->
        val file = capture?.first
        if (ok && file != null) runCatching { file.readBytes() }.getOrNull()?.let { upload(listOf(Triple(it, "Foto.jpg", "image/jpeg")), "photo") }
        file?.delete()
    }
    val gallery = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(20)) { uris: List<Uri> ->
        upload(uris.mapIndexedNotNull { i, uri -> read(uri, "Foto ${i + 1}.jpg") }, "photo")
    }
    val documents = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris: List<Uri> ->
        upload(uris.mapIndexedNotNull { i, uri -> read(uri, "Dokument ${i + 1}") }, "document")
    }

    fun open(file: PortalFile) {
        scope.launch {
            try {
                val bytes = session.api.portalFile(siteId, file.id) ?: return@launch
                if (!Links.open(context, bytes, file.name, file.contentType)) Links.share(context, bytes, file.name, file.contentType)
            } catch (e: Exception) {
                error = e.message
            }
        }
    }

    Scaffold(
        containerColor = tones.canvas,
        snackbarHost = { SnackbarHost(snackbar) },
        topBar = {
            TopAppBar(
                title = { Text(site?.heading ?: "Baustelle", style = MaterialTheme.typography.titleLarge) },
                navigationIcon = { IconButton(onClick = back) { Icon(Icons.AutoMirrored.Filled.ArrowBack, "Zurück") } },
                colors = TopAppBarDefaults.topAppBarColors(containerColor = tones.canvas),
            )
        },
    ) { padding ->
        LazyColumn(Modifier.padding(padding).fillMaxSize(), contentPadding = PaddingValues(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
            if (site != null) {
                item {
                    SectionCard {
                        RowItem(site.address.ifBlank { "Adresse folgt" }, icon = Icons.Outlined.Place, subtitle = "Freigabe: ${site.period}") {
                            if (site.latitude != null || site.address.isNotBlank()) {
                                IconButton(onClick = { Links.route(context, site.address, site.latitude, site.longitude) }) { Icon(Icons.Outlined.Directions, "Route") }
                            }
                        }
                        detail?.contacts?.forEach { contact ->
                            RowDivider()
                            RowItem(contact.name, icon = Icons.Outlined.Person, subtitle = contact.role) {
                                contact.phone?.let { phone -> IconButton(onClick = { Links.call(context, phone) }) { Icon(Icons.Outlined.Call, "Anrufen") } }
                            }
                        }
                    }
                }
            }
            if (site?.areas?.upload == true) {
                item {
                    SectionCard(padding = PaddingValues(Space.l)) {
                        Text("Fotos und Dokumente gehen an das Büro und erscheinen in der Bauakte.", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
                        Spacer(Modifier.height(Space.s))
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                            Button(onClick = {
                                val target = Links.captureUri(context, "portal-${System.currentTimeMillis()}.jpg")
                                capture = target
                                camera.launch(target.second)
                            }, enabled = !uploading) { Icon(Icons.Outlined.AddAPhoto, null); Spacer(Modifier.size(Space.s)); Text("Foto aufnehmen") }
                            OutlinedButton(onClick = { gallery.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) }, enabled = !uploading) {
                                Icon(Icons.Outlined.PhotoLibrary, null); Spacer(Modifier.size(Space.s)); Text("Fotos")
                            }
                            OutlinedButton(onClick = { documents.launch(arrayOf("application/pdf", "image/*", "*/*")) }, enabled = !uploading) {
                                Icon(Icons.Outlined.UploadFile, null); Spacer(Modifier.size(Space.s)); Text("Dokument")
                            }
                        }
                        if (uploading) {
                            Spacer(Modifier.height(Space.s))
                            Text("Wird hochgeladen …", style = MaterialTheme.typography.bodyMedium)
                        }
                    }
                }
            }
            val d = detail
            if (d != null && site != null) {
                if (site.areas.info && (d.info != null || d.siteNotes != null)) {
                    item { GroupLabel("Infos und Hinweise") }
                    item {
                        SectionCard(padding = PaddingValues(Space.l)) {
                            d.info?.let { Text(it, style = MaterialTheme.typography.bodyLarge) }
                            d.siteNotes?.let {
                                if (d.info != null) Spacer(Modifier.height(Space.m))
                                Text("Hinweise und Zugang", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                                Text(it, style = MaterialTheme.typography.bodyLarge)
                            }
                        }
                    }
                }
                if (site.areas.appointments) {
                    item { GroupLabel("Termine") }
                    item {
                        SectionCard {
                            if (d.appointments.isEmpty()) RowItem("Noch keine Termine eingetragen.", icon = Icons.Outlined.CalendarMonth)
                            val today = Portal.today()
                            d.appointments.forEachIndexed { i, a ->
                                if (i > 0) RowDivider()
                                RowItem(a.title, icon = Icons.Outlined.CalendarMonth, subtitle = listOfNotNull(a.text, a.note).joinToString("\n"),
                                    iconTint = if (a.isUpcoming(today)) MaterialTheme.colorScheme.primary else tones.textTertiary)
                            }
                        }
                    }
                }
                if (site.areas.plans) fileGroup("Pläne", d.plans, "Keine Pläne vorhanden.", ::open)
                if (site.areas.documents) fileGroup("Dokumente", d.documents, "Keine Dokumente freigegeben.", ::open)
                if (site.areas.photos && d.photos.isNotEmpty()) {
                    item { GroupLabel("Fotos") }
                    item {
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                            d.photos.forEach { photo -> PortalThumbnail(session, siteId, photo) { open(photo) } }
                        }
                    }
                }
                if (site.areas.upload || d.uploads.isNotEmpty()) fileGroup("Meine Uploads", d.uploads, "Noch nichts hochgeladen.", ::open)
                if (site.areas.messages) {
                    item { GroupLabel("Nachrichten") }
                    item {
                        SectionCard(padding = PaddingValues(Space.l)) {
                            d.messages.asReversed().forEach { m ->
                                Text(if (m.fromOffice) "${m.authorName} (Büro)" else m.authorName, style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                                Text(m.text, style = MaterialTheme.typography.bodyLarge)
                                Spacer(Modifier.height(Space.m))
                            }
                            OutlinedTextField(message, { message = it }, label = { Text("Rückmeldung an das Büro") }, modifier = Modifier.fillMaxWidth().testTag("portalMessage"),
                                minLines = 2)
                            Spacer(Modifier.height(Space.s))
                            Button(onClick = {
                                val text = message.trim()
                                scope.launch {
                                    try {
                                        session.api.portalMessage(siteId, text)
                                        message = ""
                                        snackbar.showSnackbar("Nachricht gesendet")
                                        load()
                                    } catch (e: Exception) {
                                        error = e.message
                                    }
                                }
                            }, enabled = message.isNotBlank()) { Icon(Icons.AutoMirrored.Outlined.Send, null); Spacer(Modifier.size(Space.s)); Text("Senden") }
                        }
                    }
                }
            } else if (error == null) {
                item { Box(Modifier.fillMaxWidth().padding(Space.xl), contentAlignment = Alignment.Center) { CircularProgressIndicator() } }
            }
            error?.let { item { SectionCard(padding = PaddingValues(Space.l)) { RowItem(it, icon = Icons.Outlined.Info, titleColor = MaterialTheme.colorScheme.error) } } }
        }
    }
}

private fun androidx.compose.foundation.lazy.LazyListScope.fileGroup(title: String, files: List<PortalFile>, empty: String, open: (PortalFile) -> Unit) {
    item { GroupLabel(title) }
    item {
        SectionCard {
            if (files.isEmpty()) RowItem(empty, icon = Icons.Outlined.Description)
            files.forEachIndexed { i, f ->
                if (i > 0) RowDivider()
                val size = if (f.sizeBytes >= 1_048_576) "%.1f MB".format(java.util.Locale.GERMANY, f.sizeBytes / 1_048_576.0) else "${(f.sizeBytes / 1024).coerceAtLeast(1)} KB"
                RowItem(f.name, icon = if (f.isPhoto) Icons.Outlined.Image else Icons.Outlined.Description,
                    subtitle = listOfNotNull(f.folder, "$size, ${Portal.day(f.createdAt)}").joinToString("\n"), showChevron = true, onClick = { open(f) })
            }
        }
    }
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
    Box(Modifier.size(96.dp).clip(RoundedCornerShape(8.dp)).background(tones.fill).clickable(onClick = onClick), contentAlignment = Alignment.Center) {
        val bitmap = image
        if (bitmap != null) Image(bitmap, file.caption ?: file.name, contentScale = ContentScale.Crop, modifier = Modifier.fillMaxSize())
        else Icon(Icons.Outlined.Image, null, tint = tones.textTertiary)
    }
}

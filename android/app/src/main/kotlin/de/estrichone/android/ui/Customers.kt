package de.estrichone.android.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.Directions
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.Email
import androidx.compose.material.icons.filled.Language
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.Smartphone
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material.icons.outlined.People
import androidx.compose.material.icons.outlined.Place
import androidx.compose.material.icons.automirrored.outlined.StickyNote2
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Inventory2
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Unarchive
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.foundation.layout.Box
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
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.Contact
import de.estrichone.core.ContactPhoneKind
import de.estrichone.core.CustomerReferences
import de.estrichone.core.CustomerRemoval
import de.estrichone.core.Lexware
import de.estrichone.core.archiveCustomer
import de.estrichone.core.customerReferences
import de.estrichone.core.deleteCustomer
import de.estrichone.core.reactivateCustomer
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.widthIn
import kotlinx.coroutines.withContext

@OptIn(androidx.compose.material3.ExperimentalMaterial3Api::class)
@Composable
fun CustomersScreen(selected: String?) {
    val session = LocalSession.current
    val nav = LocalNav.current
    var search by rememberSaveable { mutableStateOf("") }
    var showArchived by rememberSaveable { mutableStateOf(false) }
    val contacts by session.local { session.service.contacts() }
    val bauakten by session.local { session.service.bauakten().groupBy { it.customerId } }
    // Archivierte Kunden nur auf Wunsch (wie „Archivierte“ im Büro).
    val archivedCount = contacts.count { it.isArchived }
    val list = contacts.filter { (showArchived || !it.isArchived) && it.matches(search) }
    val status by session.status.collectAsState()
    val scope = rememberCoroutineScope()
    ScreenScaffold("Kunden", root = true) { padding ->
        // Nach unten ziehen: sofort abgleichen.
        androidx.compose.material3.pulltorefresh.PullToRefreshBox(isRefreshing = status.running, onRefresh = { scope.launch { session.synchronize() } },
            modifier = Modifier.fillMaxSize()) {
        LazyColumn(contentPadding = padding.content()) {
            item { SearchField(search, { search = it }, "Name, Nummer, Ort oder Telefon", Modifier.padding(bottom = 8.dp)) }
            if (archivedCount > 0) {
                item {
                    FilterChip(showArchived, { showArchived = !showArchived }, label = { Text("Archivierte anzeigen ($archivedCount)") },
                        modifier = Modifier.padding(bottom = 8.dp))
                }
            }
            if (list.isEmpty()) {
                item { EmptyState(Icons.Outlined.People, if (contacts.isEmpty()) "Keine Kunden auf dem Gerät" else "Kein Kunde gefunden",
                    if (contacts.isEmpty()) "Kunden erscheinen mit dem Recht „Kontakte lesen“." else null) }
            }
            list.groupBy { it.name.firstOrNull()?.uppercaseChar()?.takeIf { c -> c.isLetter() } ?: '#' }.toSortedMap().forEach { (letter, group) ->
                item { GroupLabel(letter.toString()) }
                item {
                    SectionCard {
                        group.forEachIndexed { index, c ->
                            if (index > 0) RowDivider(72.dp)
                            val count = bauakten[c.id]?.size ?: 0
                            Row(Modifier.fillMaxWidth().background(if (selected == c.id) tones.infoSoft else Color.Transparent)
                                .clickable { nav.set(nav.tab, listOf(Route.Customer(c.id))) }.padding(horizontal = 16.dp, vertical = 12.dp),
                                verticalAlignment = Alignment.CenterVertically) {
                                Avatar(c.initials, 40.dp)
                                Spacer(Modifier.width(16.dp))
                                Column(Modifier.weight(1f)) {
                                    Row(verticalAlignment = Alignment.CenterVertically) {
                                        Text(c.name, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f, false))
                                        Spacer(Modifier.width(6.dp))
                                        SyncMark(c.syncState)
                                    }
                                    Secondary(listOf(if (c.isArchived) "Archiviert" else "", c.subtitle.ifEmpty { "Neu" }, if (count > 0) "$count Bauakte${if (count > 1) "n" else ""}" else "").filter { it.isNotEmpty() }.joinToString(", "), maxLines = 1)
                                }
                                Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = tones.textTertiary)
                            }
                        }
                    }
                }
            }
        }
        }
    }
}

/** Kundenkarte (wie CustomerDirectoryView auf iOS): Nummern, E-Mail, Anschrift, Notiz, Bauakten. */
@Composable
fun CustomerScreen(id: String, showBack: Boolean = true) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val contact by session.local(id) { session.service.contact(id) }
    val bauakten by session.local(id) { session.service.bauaktenOfCustomer(id) }
    val modules by session.modules.collectAsState()
    var editing by remember { mutableStateOf(false) }
    var editingAddress by remember { mutableStateOf(CustomerAddressPreset.open) }
    var menu by remember { mutableStateOf(false) }
    var removing by remember { mutableStateOf(false) }
    val permissions by session.permissions.collectAsState()
    val canEdit = "contacts.edit" in permissions
    val canDelete = "contacts.delete" in permissions
    val scope = rememberCoroutineScope()
    val c = contact ?: run { ScreenScaffold("Kunde", showBack = showBack) { EmptyState(Icons.Outlined.People, "Kunde nicht gefunden", null, Modifier.padding(it)) }; return }
    ScreenScaffold(c.name, showBack = showBack, actions = {
        if (canEdit && c.anonymizedAt == null) IconButton(onClick = { editing = true }) { Icon(Icons.Filled.Edit, "Bearbeiten") }
        if ((canEdit || canDelete) && c.anonymizedAt == null) {
            Box {
                IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, "Weitere Aktionen") }
                DropdownMenu(menu, { menu = false }) {
                    if (canEdit && c.isArchived) {
                        DropdownMenuItem(text = { Text("Reaktivieren") }, leadingIcon = { Icon(Icons.Filled.Unarchive, null) }, onClick = {
                            menu = false
                            scope.launch {
                                runCatching { withContext(Dispatchers.IO) { session.api.reactivateCustomer(c.id) } }
                                session.synchronize()
                            }
                        })
                    }
                    DropdownMenuItem(text = { Text(if (c.isArchived) "Löschen" else "Löschen oder archivieren") }, leadingIcon = { Icon(Icons.Filled.Delete, null) },
                        onClick = { menu = false; removing = true })
                }
            }
        }
    }) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            item {
                Column(Modifier.fillMaxWidth().padding(vertical = 8.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                    Avatar(c.initials, size = 76.dp)
                    Text(c.name, style = MaterialTheme.typography.headlineSmall, modifier = Modifier.padding(top = 10.dp))
                    Secondary(listOfNotNull(c.customerNumber?.let { "Kd.-Nr. $it" } ?: "Kd.-Nr. wird automatisch vergeben", if (c.isCompany) "Firma" else "Privat",
                        if (c.anonymizedAt != null) "Anonymisiert" else if (c.isArchived) "Archiviert" else null).joinToString(", "))
                    QuickActionRow(Modifier.padding(top = 16.dp).widthIn(max = 360.dp)) {
                        QuickAction(Icons.Filled.Phone, "Anrufen", Modifier.weight(1f), enabled = c.phone != null) { c.phone?.let { Links.call(context, it) } }
                        QuickAction(Icons.Filled.Email, "E-Mail", Modifier.weight(1f), enabled = c.email != null) { c.email?.let { Links.mail(context, it) } }
                        QuickAction(Icons.Filled.Directions, "Route", Modifier.weight(1f), enabled = c.addressLine != null) { c.addressLine?.let { Links.route(context, it) } }
                    }
                }
            }
            if (c.phones.isNotEmpty() || c.emails.isNotEmpty() || c.website != null) {
                item { SectionHeader("Kontakt") }
                item {
                    SectionCard {
                        // Art oben, Nummer bzw. Adresse darunter wie alle Angaben in Detailansichten (ValueRow).
                        c.phones.forEachIndexed { index, p ->
                            if (index > 0) RowDivider(56.dp)
                            ValueRow(listOfNotNull(p.kind.label, p.label).joinToString(", "), p.number,
                                icon = if (p.kind == ContactPhoneKind.Mobile) Icons.Filled.Smartphone else Icons.Filled.Phone,
                                valueColor = MaterialTheme.colorScheme.primary, onClick = { Links.call(context, p.number) }, onClickLabel = "Anrufen")
                        }
                        c.emails.forEachIndexed { index, e ->
                            if (index > 0 || c.phones.isNotEmpty()) RowDivider(56.dp)
                            ValueRow(e.label ?: "E-Mail", e.address, icon = Icons.Filled.Email, valueColor = MaterialTheme.colorScheme.primary,
                                onClick = { Links.mail(context, e.address) }, onClickLabel = "E-Mail schreiben")
                        }
                        c.website?.let { w ->
                            if (c.phones.isNotEmpty() || c.emails.isNotEmpty()) RowDivider(56.dp)
                            ValueRow("Webseite", w, icon = Icons.Filled.Language, valueColor = MaterialTheme.colorScheme.primary,
                                onClick = { Links.web(context, w) }, onClickLabel = "Webseite öffnen")
                        }
                    }
                }
            }
            // Anschrift mit „Anschrift bearbeiten“ (Recht „Kunden bearbeiten“ wie im Web); ohne Anschrift nur mit diesem Recht.
            val editAddress = canEdit && c.anonymizedAt == null
            if (c.addressLine != null || editAddress) {
                item { SectionHeader("Anschrift") }
                item {
                    SectionCard {
                        c.addressLine?.let { address ->
                            ValueRow("Anschrift", address, icon = Icons.Outlined.Place, onClick = { Links.route(context, address) }, onClickLabel = "Route")
                        }
                        if (editAddress) {
                            if (c.addressLine != null) RowDivider()
                            RowItem(if (c.addressLine == null) "Anschrift ergänzen" else "Anschrift bearbeiten", icon = Icons.Filled.Edit,
                                titleColor = MaterialTheme.colorScheme.primary,
                                onClick = { editingAddress = true }, modifier = Modifier.testTag("customerAddressEdit"))
                        }
                    }
                }
            }
            // Lexware Office nur mit Recht „Belege und Beträge sehen“ und eingerichteter Anbindung (wie im Web); Mitarbeiter auf
            // der Baustelle sehen den Abschnitt nicht.
            if (Lexware.visible(modules, permissions)) {
                item(key = "lexware") { CustomerLexwareBlock(session, c.id) }
            }
            c.notes?.takeIf { it.isNotBlank() }?.let { notes ->
                item { SectionHeader("Notiz") }
                item { SectionCard { ValueRow("Notiz", notes, icon = Icons.AutoMirrored.Outlined.StickyNote2) } }
            }
            item { SectionHeader("Bauakten (${bauakten.size})") }
            item {
                SectionCard {
                    if (bauakten.isEmpty()) RowItem("Keine Bauakten auf dem Gerät", icon = Icons.Outlined.Apartment)
                    bauakten.forEachIndexed { index, b ->
                        if (index > 0) RowDivider(16.dp)
                        BauakteRow(b, null, null) { nav.push(Route.Bauakte(b.id)) }
                    }
                }
            }
        }
    }
    if (editing) CustomerSheet(c) { editing = false }
    if (editingAddress) CustomerAddressSheet(c) { editingAddress = false }
    if (removing) CustomerRemovalDialog(c, canDelete, canEdit, onDismiss = { removing = false }) { deleted ->
        removing = false
        scope.launch {
            // Der Abgleich holt den Tombstone (gelöscht) bzw. den archivierten Stand.
            session.synchronize()
            if (deleted) nav.back()
        }
    }
}

/**
 * Löschen bzw. Archivieren (nur online): lädt die Bezüge des Kunden. Ohne Bezüge wird nach Eintippen der Kundennummer
 * endgültig gelöscht; mit Bauakten, Anrufen o. ä. nennt der Dialog die Bezüge und bietet Archivieren an.
 */
@Composable
private fun CustomerRemovalDialog(contact: Contact, canDelete: Boolean, canArchive: Boolean, onDismiss: () -> Unit, onDone: (deleted: Boolean) -> Unit) {
    val session = LocalSession.current
    val scope = rememberCoroutineScope()
    var refs by remember { mutableStateOf<CustomerReferences?>(null) }
    var error by remember { mutableStateOf<String?>(null) }
    var confirm by remember { mutableStateOf("") }
    var busy by remember { mutableStateOf(false) }
    androidx.compose.runtime.LaunchedEffect(contact.id) {
        runCatching { withContext(Dispatchers.IO) { session.api.customerReferences(contact.id) } }
            .onSuccess { refs = it }
            .onFailure { error = "Löschen und Archivieren gehen nur mit Verbindung zum Server. ${it.message ?: ""}".trim() }
    }
    fun act(deleted: Boolean, call: suspend () -> Unit) {
        busy = true
        scope.launch {
            runCatching { withContext(Dispatchers.IO) { call() } }
                .onSuccess { onDone(deleted) }
                .onFailure { error = it.message; busy = false }
        }
    }
    val r = refs
    val deletable = r?.deletable == true && canDelete
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(if (r == null) "Kunde löschen" else if (r.deletable) "Kunde löschen?" else "Kunde kann nicht gelöscht werden") },
        text = {
            Column {
                when {
                    r == null && error == null -> Text("Bezüge werden geprüft …")
                    r != null && r.deletable -> {
                        Text("${contact.name} hat keine Bauakten, Anrufe oder andere verknüpfte Daten. Stammdaten, Telefonnummern, E-Mail-Adressen, " +
                            "Notiz und Ansprechpartner werden endgültig entfernt." + (r.customerNumber?.let { " Die Kundennummer $it wird nicht erneut vergeben." } ?: ""))
                        if (canDelete) {
                            OutlinedTextField(confirm, { confirm = it }, singleLine = true,
                                label = { Text(if (r.customerNumber != null) "Kundennummer ${r.confirmText} eintippen" else "Namen „${r.confirmText}“ eintippen") },
                                modifier = Modifier.fillMaxWidth().padding(top = 12.dp))
                        } else {
                            Secondary("Zum Löschen fehlt die Berechtigung „Kunden löschen“.", Modifier.padding(top = 8.dp))
                        }
                    }
                    r != null -> Text("Noch verknüpft: ${r.summary}. Stattdessen archivieren: Der Kunde bleibt mit allen Unterlagen erhalten, " +
                        "erscheint aber nicht mehr in Auswahllisten und standardmäßig nicht in der Kundenliste.")
                }
                error?.let { Text(it, color = tones.danger, modifier = Modifier.padding(top = 8.dp)) }
            }
        },
        confirmButton = {
            if (r != null && deletable) {
                TextButton(enabled = !busy && CustomerRemoval.confirms(confirm, r.confirmText), onClick = {
                    act(true) { session.api.deleteCustomer(contact.id, confirm.trim()) }
                }) { Text("Endgültig löschen", color = tones.danger) }
            } else if (r != null && canArchive && !r.archived) {
                TextButton(enabled = !busy, onClick = { act(false) { session.api.archiveCustomer(contact.id) } }) {
                    Icon(Icons.Filled.Inventory2, null, Modifier.padding(end = 6.dp)); Text("Archivieren")
                }
            }
        },
        dismissButton = {
            Row {
                if (r != null && deletable && canArchive && !r.archived) {
                    TextButton(enabled = !busy, onClick = { act(false) { session.api.archiveCustomer(contact.id) } }) { Text("Archivieren") }
                }
                TextButton(onClick = onDismiss) { Text("Abbrechen") }
            }
        },
    )
}

@Composable
private fun CustomerSheet(contact: Contact, onDismiss: () -> Unit) {
    val session = LocalSession.current
    var name by remember { mutableStateOf(contact.name) }
    var street by remember { mutableStateOf(contact.street ?: "") }
    var postalCode by remember { mutableStateOf(contact.postalCode ?: "") }
    var city by remember { mutableStateOf(contact.city ?: "") }
    var notes by remember { mutableStateOf(contact.notes ?: "") }
    var website by remember { mutableStateOf(contact.website ?: "") }
    // „Mit Lexware Office abgleichen“ nur mit eingeschaltetem Modul; sonst bleibt der Wert unverändert.
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val lexwareShown = Lexware.visible(modules, permissions)
    var lexwareSync by remember { mutableStateOf(contact.lexwareSync) }
    FormSheet("Kunde bearbeiten", null, onDismiss, canSave = name.isNotBlank(), onSave = {
        session.service.updateContact(contact, mapOf("name" to name, "street" to street, "postalCode" to postalCode, "city" to city, "notes" to notes, "website" to website) +
            (if (lexwareShown) mapOf("lexwareSync" to lexwareSync) else emptyMap()))
    }) {
        OutlinedTextField(name, { name = it }, label = { Text("Name") }, singleLine = true, modifier = Modifier.fillMaxWidth())
        OutlinedTextField(contact.customerNumber ?: "wird automatisch vergeben", {}, label = { Text("Kundennummer") }, readOnly = true, enabled = false,
            singleLine = true, modifier = Modifier.fillMaxWidth())
        OutlinedTextField(street, { street = it }, label = { Text("Straße") }, singleLine = true, modifier = Modifier.fillMaxWidth())
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            OutlinedTextField(postalCode, { postalCode = it }, label = { Text("PLZ") }, singleLine = true, modifier = Modifier.weight(0.35f))
            OutlinedTextField(city, { city = it }, label = { Text("Ort") }, singleLine = true, modifier = Modifier.weight(0.65f))
        }
        OutlinedTextField(website, { website = it }, label = { Text("Webseite") }, singleLine = true, modifier = Modifier.fillMaxWidth())
        DictationField(notes, { notes = it }, "Notiz", minLines = 2)
        if (lexwareShown) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("Mit Lexware Office abgleichen")
                    Secondary("Aus: Der Kunde bleibt nur in EstrichONE.")
                }
                Switch(lexwareSync, { lexwareSync = it })
            }
        }
        Secondary("Steuerdaten und Ansprechpartner pflegt das Büro.", Modifier.padding(PaddingValues(top = 4.dp)))
    }
}

/** Für Bildschirmfotos: Kundenkarte mit geöffnetem Blatt „Anschrift bearbeiten“. */
object CustomerAddressPreset {
    var open: Boolean = false
}

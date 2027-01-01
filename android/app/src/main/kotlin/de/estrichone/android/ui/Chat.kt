package de.estrichone.android.ui

import androidx.compose.foundation.ExperimentalFoundationApi
import de.estrichone.core.ChatLastMessage
import de.estrichone.core.ChatReceipt
import de.estrichone.core.ChatPreviewKind
import de.estrichone.core.ChatPresentation
import androidx.compose.material.icons.filled.AttachFile
import androidx.compose.material.icons.filled.Done
import androidx.compose.material.icons.filled.ErrorOutline
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.outlined.Block
import androidx.compose.material.icons.automirrored.filled.VolumeOff
import androidx.compose.material.icons.automirrored.outlined.Chat
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.offset
import androidx.compose.ui.draw.shadow
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.Reply
import androidx.compose.material.icons.automirrored.filled.Send
import androidx.compose.material.icons.filled.Apartment
import androidx.compose.material.icons.filled.Campaign
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Description
import androidx.compose.material.icons.filled.DoneAll
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.Groups
import androidx.compose.material.icons.filled.LocalShipping
import androidx.compose.material.icons.filled.Place
import androidx.compose.material.icons.filled.Schedule
import androidx.compose.material.icons.outlined.Forum
import androidx.compose.material.icons.outlined.Info
import androidx.compose.material.icons.outlined.PersonAdd
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TextField
import androidx.compose.material3.TextFieldDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Images
import de.estrichone.android.support.Links
import de.estrichone.core.FeedbackKind
import de.estrichone.core.ApiException
import de.estrichone.core.ChatAttachment
import de.estrichone.core.ChatComposerPolicy
import de.estrichone.core.TeamsLink
import de.estrichone.core.TeamsTargets
import de.estrichone.core.bauakteTeams
import de.estrichone.core.ChatConversation
import de.estrichone.core.ChatLimits
import de.estrichone.core.ChatMessage
import de.estrichone.core.ChatType
import de.estrichone.core.Dates
import de.estrichone.core.Ids
import de.estrichone.core.chatAttachment
import de.estrichone.core.chatContacts
import de.estrichone.core.chatConversations
import de.estrichone.core.chatMessages
import de.estrichone.core.deleteChatMessage
import de.estrichone.core.editChatMessage
import de.estrichone.core.initials
import de.estrichone.core.markChatRead
import de.estrichone.core.muteChat
import de.estrichone.core.chatConversation
import de.estrichone.core.reactToChatMessage
import de.estrichone.core.sendChatMessage
import de.estrichone.core.startDirectChat
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.Instant

private fun chatIcon(type: ChatType) = when (type) {
    ChatType.Direct -> null
    ChatType.Group -> Icons.Filled.Groups
    ChatType.Crew -> Icons.Filled.LocalShipping
    ChatType.Site -> Icons.Filled.Apartment
    ChatType.Announcement -> Icons.Filled.Campaign
}

/**
 * Unterhaltungen im vertrauten Messenger-Muster: flache Liste mit rundem Bild, Name fett, letzte Nachricht einzeilig grau
 * (mit „Sie:“ bzw. Absender, Häkchen und Symbol für Foto, Dokument oder Standort), rechts Zeit und runder Zähler in
 * Akzentfarbe; Suche oben, „Neuer Chat“ unten rechts. Abfrage alle 15 Sekunden (ohne Push).
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ChatListScreen(root: Boolean = false, selected: String? = null) {
    val session = LocalSession.current
    val nav = LocalNav.current
    var search by remember { mutableStateOf("") }
    var conversations by remember { mutableStateOf<Load<List<ChatConversation>>>(Load.Loading) }
    var starting by remember { mutableStateOf(false) }
    LaunchedEffect(Unit) {
        do {
            val next = attempt { session.api.chatConversations() }
            if (next is Load.Done || conversations !is Load.Done) conversations = next
            session.refreshCounters()
            if (!Live.polling) break
            delay(15_000)
        } while (true)
    }
    var startingTeams by remember { mutableStateOf(false) }
    // Neben der Liste (Tablet) ersetzt die Auswahl die gezeigte Unterhaltung.
    fun openChat(id: String) = if (root) nav.openChat(id) else nav.push(Route.Chat(id))
    // Modus „Microsoft Teams“: Chat-Archiv (lesen, kein neuer Chat).
    val status by session.chat.collectAsState()
    val archive = status?.readOnly == true
    ScreenScaffold(if (archive) "Chat-Archiv" else "Chat", root = root, actions = { TeamsAction() }, floating = {
        if (!archive) ExtendedFloatingActionButton(onClick = { starting = true }, icon = { Icon(Icons.AutoMirrored.Outlined.Chat, null) }, text = { Text("Neuer Chat") },
            modifier = Modifier.testTag("newChat"))
        // Modus „Microsoft Teams“: neuer Chat direkt in der Teams-App.
        else if (session.teams.collectAsState().value?.canStartChats == true) {
            ExtendedFloatingActionButton(onClick = { startingTeams = true }, icon = { Icon(Icons.Outlined.PersonAdd, null) }, text = { Text("Neuer Chat in Teams") })
        }
    }) { padding ->
        val scope = rememberCoroutineScope()
        var refreshing by remember { mutableStateOf(false) }
        LoadView(conversations, onRetry = { scope.launch { conversations = attempt { session.api.chatConversations() } } }, screen = "Chat") {
            val all = (conversations as Load.Done).value
            val list = all.filter { search.isBlank() || it.title.contains(search, true) || it.lastMessage?.summary?.contains(search, true) == true }
            // Nach unten ziehen: Unterhaltungen und Zähler sofort neu laden.
            androidx.compose.material3.pulltorefresh.PullToRefreshBox(isRefreshing = refreshing, onRefresh = {
                scope.launch {
                    refreshing = true
                    val next = attempt { session.api.chatConversations() }
                    if (next is Load.Done) conversations = next
                    session.refreshCounters()
                    refreshing = false
                }
            }, modifier = Modifier.fillMaxSize()) {
            // Flache Liste ohne Karten: Zeilen über die ganze Breite, Trennlinie ab dem Text.
            LazyColumn(contentPadding = PaddingValues(top = padding.calculateTopPadding() + 4.dp, bottom = padding.calculateBottomPadding() + 96.dp),
                modifier = Modifier.readable()) {
                if (archive) item { Box(Modifier.padding(horizontal = 16.dp)) { ChatArchiveCard() } }
                item { SearchField(search, { search = it }, "Unterhaltungen durchsuchen", Modifier.padding(start = 16.dp, end = 16.dp, bottom = 6.dp)) }
                when {
                    all.isEmpty() -> item { EmptyState(Icons.Outlined.Forum, "Keine Unterhaltungen", "Mit „Neuer Chat“ schreiben Sie eine Kollegin oder einen Kollegen an.") }
                    list.isEmpty() -> item { EmptyState(Icons.Outlined.Forum, "Keine Treffer", "Keine Unterhaltung enthält „$search“.") }
                    else -> itemsIndexed(list, key = { _, c -> c.id }) { index, c ->
                        Box(Modifier.background(if (selected == c.id) tones.infoSoft else Color.Transparent)) { ConversationRow(c) { openChat(c.id) } }
                        if (index < list.lastIndex) RowDivider(84.dp)
                    }
                }
            }
            }
        }
    }
    if (starting) StartChatSheet(onDismiss = { starting = false }) { id -> starting = false; openChat(id) }
    if (startingTeams) TeamsPeopleDialog(onDismiss = { startingTeams = false })
}

@Composable
private fun ChatAvatar(c: ChatConversation, size: androidx.compose.ui.unit.Dp) {
    val icon = chatIcon(c.type)
    if (icon == null) Avatar(initials(c.title), size)
    else Box(Modifier.size(size).clip(CircleShape).background(tones.infoSoft), contentAlignment = Alignment.Center) {
        Icon(icon, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(size * 0.46f))
    }
}

@Composable
private fun ConversationRow(c: ChatConversation, onClick: () -> Unit) {
    val unread = c.unreadCount > 0
    val accent = unread && !c.muted
    Row(Modifier.fillMaxWidth().heightIn(min = 76.dp).clickable(onClick = onClick).padding(horizontal = 16.dp, vertical = 10.dp).testTag("chatConversation"),
        verticalAlignment = Alignment.CenterVertically) {
        ChatAvatar(c, 52.dp)
        Spacer(Modifier.width(16.dp))
        Column(Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(c.title, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold,
                    maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                c.lastActivity?.let {
                    Spacer(Modifier.width(8.dp))
                    Text(ChatPresentation.listTime(it), style = MaterialTheme.typography.labelMedium,
                        fontWeight = if (accent) FontWeight.SemiBold else FontWeight.Normal,
                        color = if (accent) MaterialTheme.colorScheme.primary else tones.textSecondary)
                }
            }
            Spacer(Modifier.height(3.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                val last = c.lastMessage
                last?.receipt?.let { ReceiptIcon(it, tones.textTertiary, Modifier.padding(end = 3.dp)) }
                last?.let { previewIcon(it) }?.let { icon ->
                    Icon(icon, null, tint = tones.textTertiary, modifier = Modifier.size(16.dp).padding(end = 2.dp))
                }
                val preview = when (last) {
                    null -> c.type.title
                    else -> ChatPresentation.previewPrefix(last, c.isDirect) + last.summary
                }
                Text(preview, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, maxLines = 1, overflow = TextOverflow.Ellipsis,
                    fontStyle = if (last?.deleted == true) FontStyle.Italic else FontStyle.Normal, modifier = Modifier.weight(1f))
                if (c.muted) Icon(Icons.AutoMirrored.Filled.VolumeOff, "Stummgeschaltet", tint = tones.textTertiary,
                    modifier = Modifier.padding(start = 6.dp).size(16.dp))
                if (c.unreadMentions > 0) Box(Modifier.padding(start = 6.dp).size(22.dp).clip(CircleShape).background(MaterialTheme.colorScheme.primary),
                    contentAlignment = Alignment.Center) {
                    Text("@", color = MaterialTheme.colorScheme.onPrimary, fontWeight = FontWeight.Bold, style = MaterialTheme.typography.labelMedium)
                }
                ChatPresentation.badge(c.unreadCount)?.let { badge ->
                    Box(Modifier.padding(start = 6.dp).heightIn(min = 22.dp).widthIn(min = 22.dp).clip(CircleShape)
                        .background(if (c.muted) tones.textTertiary else MaterialTheme.colorScheme.primary).padding(horizontal = 6.dp),
                        contentAlignment = Alignment.Center) {
                        Text(badge, color = MaterialTheme.colorScheme.onPrimary, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.Bold)
                    }
                }
            }
        }
    }
}

private fun previewIcon(last: ChatLastMessage) = when {
    last.deleted -> Icons.Outlined.Block
    last.kind == ChatPreviewKind.Photo -> Icons.Filled.PhotoCamera
    last.kind == ChatPreviewKind.Document -> Icons.Filled.Description
    last.kind == ChatPreviewKind.Location -> Icons.Filled.Place
    else -> null
}

/** Häkchen: gesendet ✓, zugestellt ✓✓, gelesen ✓✓ in Akzentfarbe; wartet bzw. fehlgeschlagen. */
@Composable
private fun ReceiptIcon(receipt: ChatReceipt, tint: Color, modifier: Modifier = Modifier) {
    val size = Modifier.size(16.dp)
    when (receipt) {
        ChatReceipt.Pending -> Icon(Icons.Filled.Schedule, "Wird gesendet", tint = tint, modifier = modifier.then(size))
        ChatReceipt.Failed -> Icon(Icons.Filled.ErrorOutline, "Nicht gesendet", tint = tones.danger, modifier = modifier.then(size))
        ChatReceipt.Sent -> Icon(Icons.Filled.Done, "Gesendet", tint = tint, modifier = modifier.then(size))
        ChatReceipt.Delivered -> Icon(Icons.Filled.DoneAll, "Zugestellt", tint = tint, modifier = modifier.then(size))
        ChatReceipt.Read -> Icon(Icons.Filled.DoneAll, "Gelesen", tint = MaterialTheme.colorScheme.primary, modifier = modifier.then(size))
    }
}

/**
 * Farben des Verlaufs nach Material 3 aus dem Farbschema der App: Hintergrund `surface`, eigene Blasen `primaryContainer`
 * (helle Akzentfarbe), fremde `surfaceContainerHigh`; Dunkelmodus über das Schema.
 */
private data class ChatPalette(val background: Color, val mine: Color, val other: Color)

@Composable
private fun chatPalette() = ChatPalette(MaterialTheme.colorScheme.surface, MaterialTheme.colorScheme.primaryContainer,
    if (tones.dark) MaterialTheme.colorScheme.surfaceContainerHigh else MaterialTheme.colorScheme.surfaceContainerLowest)

/**
 * Umriss einer Sprechblase; die erste Blase einer Folge hat oben ein kleines Schwänzchen zur Seite des Absenders. Das
 * Schwänzchen liegt innerhalb der Fläche (Streifen von [BUBBLE_TAIL] an der Seite des Absenders), damit nichts abgeschnitten wird.
 */
private val BUBBLE_TAIL = 7.dp

private class BubbleShape(private val mine: Boolean, private val tail: Boolean) : androidx.compose.ui.graphics.Shape {
    override fun createOutline(size: androidx.compose.ui.geometry.Size, layoutDirection: androidx.compose.ui.unit.LayoutDirection,
        density: androidx.compose.ui.unit.Density): androidx.compose.ui.graphics.Outline {
        val w = size.width - with(density) { BUBBLE_TAIL.toPx() }
        val h = size.height
        val r = minOf(with(density) { 16.dp.toPx() }, h / 2, w / 2)
        val tailWidth = with(density) { BUBBLE_TAIL.toPx() }
        val tailHeight = minOf(with(density) { 10.dp.toPx() }, h - r)
        val full = size.width
        // Für eigene Nachrichten gezeichnet (Körper links, Streifen für das Schwänzchen rechts), für fremde gespiegelt.
        fun x(value: Float) = if (mine) value else full - value
        val path = androidx.compose.ui.graphics.Path().apply {
            moveTo(x(r), 0f)
            if (tail) {
                lineTo(x(w + tailWidth), 0f)
                quadraticTo(x(w + 1f), 2f, x(w), tailHeight)
            } else {
                lineTo(x(w - r), 0f)
                quadraticTo(x(w), 0f, x(w), r)
            }
            lineTo(x(w), h - r)
            quadraticTo(x(w), h, x(w - r), h)
            lineTo(x(r), h)
            quadraticTo(x(0f), h, x(0f), h - r)
            lineTo(x(0f), r)
            quadraticTo(x(0f), 0f, x(r), 0f)
            close()
        }
        return androidx.compose.ui.graphics.Outline.Generic(path)
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun StartChatSheet(onDismiss: () -> Unit, onStarted: (String) -> Unit) {
    val session = LocalSession.current
    val scope = rememberCoroutineScope()
    var search by remember { mutableStateOf("") }
    val peopleState = rememberLoad(Unit) { session.api.chatContacts() }
    val people by peopleState
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.padding(horizontal = 16.dp).padding(bottom = 24.dp)) {
            Text("Neuer Chat", style = MaterialTheme.typography.headlineSmall, modifier = Modifier.padding(bottom = 12.dp))
            SearchField(search, { search = it }, "Name suchen")
            Spacer(Modifier.height(12.dp))
            LoadView(people, onRetry = { peopleState.value = Load.Loading }, screen = "Chat") {
                SectionCard {
                    (people as Load.Done).value.filter { it.name.contains(search, true) }.forEachIndexed { index, person ->
                        if (index > 0) RowDivider(72.dp)
                        Row(Modifier.fillMaxWidth().clickable {
                            scope.launch { runCatching { withContext(Dispatchers.IO) { session.api.startDirectChat(person.id) } }.onSuccess { onStarted(it.id) } }
                        }.padding(horizontal = 16.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                            Avatar(initials(person.name))
                            Spacer(Modifier.width(12.dp))
                            Text(person.name, style = MaterialTheme.typography.bodyLarge)
                        }
                    }
                }
            }
        }
    }
}

/**
 * Verlauf einer Unterhaltung mit Eingabe, Diktat und Standort. Keine Dateien und Fotos: Hinweis auf Microsoft Teams mit
 * „In Teams öffnen“ (`ChatComposerPolicy`); vorhandene Anhänge bleiben sichtbar.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun ConversationScreen(id: String, showBack: Boolean = true) {
    val session = LocalSession.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val messages = remember { mutableStateListOf<ChatMessage>() }
    var conversation by remember { mutableStateOf<ChatConversation?>(null) }
    var text by remember { mutableStateOf("") }
    var replyTo by remember { mutableStateOf<ChatMessage?>(null) }
    var editing by remember { mutableStateOf<ChatMessage?>(null) }
    var loaded by remember { mutableStateOf(false) }
    val listState = rememberLazyListState()
    val chatStatus by session.chat.collectAsState()
    val windowMinutes = chatStatus?.editWindowMinutes ?: 15

    suspend fun reload() {
        val page = runCatching { withContext(Dispatchers.IO) { session.api.chatMessages(id) } }.getOrNull() ?: return
        val pending = messages.filter { it.localState != null && page.items.none { m -> m.clientMessageId == it.clientMessageId } }
        messages.clear()
        messages.addAll(page.items + pending)
        loaded = true
        runCatching { withContext(Dispatchers.IO) { session.api.markChatRead(id) } }
    }

    val teams by session.teams.collectAsState()
    var teamsLink by remember(id) { mutableStateOf<TeamsLink?>(null) }
    var detail by remember(id) { mutableStateOf<de.estrichone.core.ChatConversationDetail?>(null) }
    LaunchedEffect(id) {
        conversation = runCatching { withContext(Dispatchers.IO) { session.api.chatConversations().firstOrNull { it.id == id } } }.getOrNull()
        // Ziel für „In Teams öffnen“ vom Server (Bauakte, Kolonne, sonst allgemein); ältere Server liefern es nicht.
        detail = runCatching { withContext(Dispatchers.IO) { session.api.chatConversation(id) } }.getOrNull()
        // Teams-Unterhaltung der Bauakte für den Hinweis „Für Datei- und Fotoaustausch …“ (nur mit Teams-Anbindung).
        val bauakteId = conversation?.bauakteId
        if (bauakteId != null && session.teams.value?.available == true) {
            teamsLink = runCatching { withContext(Dispatchers.IO) { session.api.bauakteTeams(bauakteId) } }.getOrNull()?.link
        }
        do {
            reload()
            session.refreshCounters()
            if (!Live.polling) break
            delay(5_000)
        } while (true)
    }
    LaunchedEffect(messages.size) { if (messages.isNotEmpty()) listState.animateScrollToItem(messages.size) }

    fun send() {
        val body = text.trim()
        val edit = editing
        if (edit != null) {
            scope.launch {
                runCatching { withContext(Dispatchers.IO) { session.api.editChatMessage(edit.id, body) } }.onFailure { model.error((it as? ApiException)?.message ?: "Nicht gespeichert.") }
                editing = null
                text = ""
                reload()
            }
            return
        }
        if (!ChatLimits.canSend(body)) return
        val clientId = Ids.v7()
        val local = ChatMessage(Ids.v7(), id, session.user.id, session.user.displayName, body, de.estrichone.core.ApiDate.format(Instant.now()), mine = true,
            clientMessageId = clientId, localState = "sending",
            replyTo = replyTo?.let { de.estrichone.core.ChatReply(it.id, it.senderName, it.text) })
        val reply = replyTo?.id
        messages.add(local)
        text = ""
        replyTo = null
        scope.launch {
            val result = runCatching { withContext(Dispatchers.IO) { session.api.sendChatMessage(id, body, clientId, reply, emptyList()) } }
            val index = messages.indexOfFirst { it.clientMessageId == clientId }
            if (index >= 0) messages[index] = result.getOrNull() ?: local.copy(localState = "failed")
            if (result.isFailure) model.error("Nachricht nicht gesendet. Bitte erneut versuchen.")
        }
    }

    /** Standort senden (eigener Standort oder Baustellenadresse); bleibt im EstrichONE-Chat. */
    fun sendLocation(location: de.estrichone.core.ChatLocation) {
        val clientId = Ids.v7()
        val local = ChatMessage(Ids.v7(), id, session.user.id, session.user.displayName, null, de.estrichone.core.ApiDate.format(Instant.now()), mine = true,
            clientMessageId = clientId, localState = "sending", location = location)
        messages.add(local)
        scope.launch {
            val result = runCatching { withContext(Dispatchers.IO) { session.api.sendChatMessage(id, null, clientId, location = location) } }
            val index = messages.indexOfFirst { it.clientMessageId == clientId }
            if (index >= 0) messages[index] = result.getOrNull() ?: local.copy(localState = "failed")
            if (result.isFailure) model.error("Standort nicht gesendet. Bitte erneut versuchen.")
        }
    }

    val c = conversation
    val site = remember(c?.bauakteId) { c?.bauakteId?.let { session.service.bauakte(it) }?.takeIf { it.hasLocation } }
    var info by remember { mutableStateOf(false) }
    val palette = chatPalette()
    // Kopfzeile wie im Messenger: Bild, Name, darunter die Mitglieder der Gruppe bzw. „Details anzeigen“.
    val subtitle = when {
        c == null -> null
        !c.isDirect -> {
            val people = detail?.members?.map { it.userId to it.name } ?: c.members.map { it.id to it.name }
            (people.filter { it.first != session.user.id }.map { it.second.substringBefore(' ') } + listOfNotNull("Sie".takeIf { people.any { p -> p.first == session.user.id } }))
                .joinToString(", ").ifBlank { c.type.title }
        }
        else -> "Details anzeigen"
    }
    val leading: (@Composable () -> Unit)? = c?.let { conv -> @Composable { ChatAvatar(conv, 38.dp) } }
    ScreenScaffold(c?.title ?: "Chat", showBack = showBack, subtitle = subtitle, titleLeading = leading, onTitleClick = { info = true }, actions = {
        IconButton(onClick = { info = true }) { Icon(Icons.Outlined.Info, "Info zur Unterhaltung") }
    }, bottomBar = {
        if (chatStatus?.readOnly == true) {
            Text("Chat-Archiv: nur lesen. Neue Nachrichten bitte in Microsoft Teams schreiben.", color = tones.textSecondary,
                style = MaterialTheme.typography.bodyMedium,
                modifier = Modifier.fillMaxWidth().background(tones.card).navigationBarsPadding().padding(16.dp))
        } else if (c?.canPost == false) {
            Text("Nur Administratoren schreiben in dieser Gruppe.", color = tones.textSecondary, style = MaterialTheme.typography.bodyMedium,
                modifier = Modifier.fillMaxWidth().background(tones.card).navigationBarsPadding().padding(16.dp))
        } else {
            Composer(text, { text = it }, replyTo ?: editing, editing != null, onCancel = { replyTo = null; editing = null; text = "" },
                teamsTargets = ChatComposerPolicy.teamsTargets(teamsLink, teams, detail, chatStatus), onSend = { send() },
                site = site?.let { b -> de.estrichone.core.ChatLocation(b.latitude!!, b.longitude!!, b.addressLine ?: b.title) },
                onLocation = { sendLocation(it) })
        }
    }) { padding ->
        if (info) ConversationInfo(id) { info = false }
        if (!loaded) LoadView(Load.Loading) {} else
        LazyColumn(Modifier.fillMaxSize().background(palette.background), state = listState,
            // Seitlich knapp: der Streifen für das Schwänzchen gehört zur Blase.
            contentPadding = PaddingValues(start = 6.dp, end = 6.dp, top = padding.calculateTopPadding() + 8.dp,
            bottom = padding.calculateBottomPadding() + 12.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            // Datums-Trenner als Kapsel, Folgen desselben Absenders gruppiert (ChatPresentation).
            val rows = ChatPresentation.layout(messages)
            messages.forEachIndexed { index, m ->
                val row = rows[index]
                if (row.showsDay) {
                    val day = m.created.atZone(Dates.zone).toLocalDate()
                    item(key = "day-$day") {
                        Box(Modifier.fillMaxWidth().padding(vertical = 8.dp), contentAlignment = Alignment.Center) {
                            Text(ChatPresentation.dayLabel(day), style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold,
                                color = tones.textSecondary,
                                modifier = Modifier.shadow(1.dp, RoundedCornerShape(50)).clip(RoundedCornerShape(50)).background(palette.other)
                                    .padding(horizontal = 12.dp, vertical = 4.dp))
                        }
                    }
                }
                val showName = !m.mine && c?.isDirect != true && row.startsRun
                item(key = m.clientMessageId ?: m.id) {
                    Bubble(m, showName, row.startsRun && !row.showsDay, row.startsRun, palette, session, windowMinutes, onReply = { replyTo = m }, onEdit = { editing = m; text = m.text ?: "" },
                        onDelete = { scope.launch { runCatching { withContext(Dispatchers.IO) { session.api.deleteChatMessage(m.id) } }; reload() } },
                        onReact = { emoji -> scope.launch { runCatching { withContext(Dispatchers.IO) { session.api.reactToChatMessage(m.id, emoji) } }; reload() } })
                }
            }
        }
    }
}

/** Info zur Unterhaltung: Art, Beschreibung, Mitglieder, Stummschalten (wie ChatInfoView auf iOS). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun ConversationInfo(id: String, onDismiss: () -> Unit) {
    val session = LocalSession.current
    val scope = rememberCoroutineScope()
    var detail by remember { mutableStateOf<Load<de.estrichone.core.ChatConversationDetail>>(Load.Loading) }
    LaunchedEffect(id) { detail = attempt { session.api.chatConversation(id) } }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.padding(horizontal = 16.dp).padding(bottom = 28.dp)) {
            LoadView(detail, onRetry = { scope.launch { detail = attempt { session.api.chatConversation(id) } } }, screen = "Chat") {
                val d = (detail as Load.Done).value
                Text(d.conversation.title, style = MaterialTheme.typography.headlineSmall)
                Secondary(listOfNotNull(d.conversation.type.title, d.bauakteTitle?.let { "Bauakte $it" }).joinToString(", "))
                d.conversation.description?.let { Text(it, modifier = Modifier.padding(top = 8.dp)) }
                Spacer(Modifier.height(12.dp))
                SectionCard {
                    RowItem("Stummschalten", subtitle = "Keine Mitteilungen für diese Unterhaltung", trailing = {
                        androidx.compose.material3.Switch(d.conversation.muted, { muted ->
                            scope.launch {
                                runCatching { withContext(Dispatchers.IO) { session.api.muteChat(id, muted) } }
                                detail = attempt { session.api.chatConversation(id) }
                            }
                        })
                    })
                }
                GroupLabel("${d.members.size} Mitglieder", Modifier.padding(start = 4.dp))
                SectionCard {
                    d.members.forEachIndexed { index, m ->
                        if (index > 0) RowDivider(72.dp)
                        Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                            Avatar(initials(m.name))
                            Spacer(Modifier.width(12.dp))
                            Text(m.name, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                            if (m.isAdmin) Pill("Admin", MaterialTheme.colorScheme.primary, tones.infoSoft)
                            if (m.fromCrew) Pill("Kolonne", tones.textSecondary, tones.fill)
                        }
                    }
                }
            }
        }
    }
}

/**
 * Sprechblase im Messenger-Muster: eigene rechts in heller Akzentfarbe, fremde links neutral; die erste Blase einer Folge
 * trägt das Schwänzchen und in Gruppen den farbigen Namen. Zitat mit farbigem Balken, Uhrzeit und Häkchen unten rechts,
 * Reaktionen als kleine Kapsel unter der Blase. Langes Drücken: Reaktionen und Aktionen.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun Bubble(
    m: ChatMessage, showName: Boolean, gapAbove: Boolean, tail: Boolean, palette: ChatPalette, session: Session, windowMinutes: Int,
    onReply: () -> Unit, onEdit: () -> Unit, onDelete: () -> Unit, onReact: (String?) -> Unit,
) {
    val clipboard = LocalClipboardManager.current
    val context = LocalContext.current
    var menu by remember { mutableStateOf(false) }
    val mine = m.mine
    val shape = remember(mine, tail) { BubbleShape(mine, tail) }
    val bubbleColor = if (mine) palette.mine else palette.other
    val textColor = MaterialTheme.colorScheme.onSurface
    val metaColor = tones.textSecondary
    val inset = textColor.copy(alpha = 0.06f)
    Row(Modifier.fillMaxWidth().padding(top = if (gapAbove) 6.dp else 0.dp), horizontalArrangement = if (mine) Arrangement.End else Arrangement.Start) {
        Column(horizontalAlignment = if (mine) Alignment.End else Alignment.Start, modifier = Modifier.widthIn(max = 320.dp)) {
            Box {
                Column(
                    Modifier.background(bubbleColor, shape)
                        .combinedClickable(interactionSource = remember { androidx.compose.foundation.interaction.MutableInteractionSource() }, indication = null,
                            onClick = {}, onLongClick = { menu = true })
                        .padding(start = if (mine) 10.dp else 10.dp + BUBBLE_TAIL, end = if (mine) 10.dp + BUBBLE_TAIL else 10.dp, top = 6.dp, bottom = 6.dp),
                ) {
                    if (showName) Text(m.senderName ?: "", style = MaterialTheme.typography.labelLarge, fontWeight = FontWeight.SemiBold,
                        color = nameColor(m.senderName), maxLines = 1, overflow = TextOverflow.Ellipsis)
                    m.replyTo?.let { r ->
                        val tint = nameColor(r.senderName)
                        Row(Modifier.padding(vertical = 4.dp).clip(RoundedCornerShape(8.dp)).background(inset).height(androidx.compose.foundation.layout.IntrinsicSize.Min)) {
                            Box(Modifier.width(4.dp).fillMaxHeight().background(tint))
                            Column(Modifier.padding(horizontal = 8.dp, vertical = 4.dp)) {
                                Text(r.senderName ?: "", style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, color = tint, maxLines = 1)
                                Text(if (r.deleted) "Nachricht gelöscht" else r.text ?: (if (r.attachment == "photo") "Foto" else ""), style = MaterialTheme.typography.bodySmall,
                                    color = metaColor, maxLines = 2, overflow = TextOverflow.Ellipsis)
                            }
                        }
                    }
                    m.attachments.forEach { a -> AttachmentView(a, session, inset) }
                    m.location?.let { loc ->
                        Row(Modifier.padding(vertical = 4.dp).clip(RoundedCornerShape(10.dp)).background(inset)
                            .clickable { Links.route(context, loc.label, loc.latitude, loc.longitude) }.padding(10.dp), verticalAlignment = Alignment.CenterVertically) {
                            Icon(Icons.Filled.Place, null, tint = tones.danger)
                            Spacer(Modifier.width(6.dp))
                            Text(loc.label ?: "Standort", color = textColor, style = MaterialTheme.typography.bodyMedium)
                        }
                    }
                    if (m.deleted) Text("Nachricht gelöscht", color = metaColor, fontStyle = FontStyle.Italic)
                    else m.text?.takeIf { it.isNotBlank() }?.let { Text(it, color = textColor, style = MaterialTheme.typography.bodyLarge) }
                    Row(Modifier.align(Alignment.End).padding(top = 1.dp), verticalAlignment = Alignment.CenterVertically) {
                        if (m.editedAt != null) Text("bearbeitet, ", style = MaterialTheme.typography.labelSmall, color = metaColor)
                        Text(Dates.time(m.created), style = MaterialTheme.typography.labelSmall, color = metaColor)
                        if (mine) {
                            Spacer(Modifier.width(3.dp))
                            ReceiptIcon(m.receipt, metaColor)
                        }
                    }
                }
                DropdownMenu(menu, { menu = false }) {
                    Row(Modifier.padding(horizontal = 8.dp)) {
                        ChatLimits.quickReactions.forEach { emoji ->
                            Text(emoji, style = MaterialTheme.typography.titleLarge, modifier = Modifier.clip(CircleShape).clickable { menu = false; onReact(emoji) }.padding(6.dp))
                        }
                    }
                    HorizontalDivider()
                    DropdownMenuItem(text = { Text("Antworten") }, leadingIcon = { Icon(Icons.AutoMirrored.Filled.Reply, null) }, onClick = { menu = false; onReply() })
                    m.text?.let { t -> DropdownMenuItem(text = { Text("Kopieren") }, onClick = { menu = false; clipboard.setText(AnnotatedString(t)) }) }
                    if (m.isEditable(windowMinutes)) DropdownMenuItem(text = { Text("Bearbeiten") }, leadingIcon = { Icon(Icons.Filled.Edit, null) }, onClick = { menu = false; onEdit() })
                    if (mine && !m.deleted) DropdownMenuItem(text = { Text("Löschen", color = tones.danger) }, onClick = { menu = false; onDelete() })
                }
            }
            if (m.reactions.isNotEmpty()) {
                // Kleine Kapsel, leicht unter die Blase geschoben.
                Row(Modifier.padding(horizontal = 8.dp).offset(y = (-4).dp).shadow(1.dp, RoundedCornerShape(50)).clip(RoundedCornerShape(50))
                    .background(palette.other).padding(horizontal = 6.dp, vertical = 2.dp), horizontalArrangement = Arrangement.spacedBy(4.dp),
                    verticalAlignment = Alignment.CenterVertically) {
                    m.reactions.forEach { r ->
                        Text(if (r.count > 1) "${r.emoji} ${r.count}" else r.emoji, style = MaterialTheme.typography.labelMedium,
                            fontWeight = if (r.mine) FontWeight.Bold else FontWeight.Normal,
                            modifier = Modifier.clip(RoundedCornerShape(50)).background(if (r.mine) palette.mine else Color.Transparent)
                                .clickable { onReact(if (r.mine) null else r.emoji) }.padding(horizontal = 4.dp, vertical = 1.dp))
                    }
                }
            }
        }
    }
}

@Composable
private fun AttachmentView(a: ChatAttachment, session: Session, inset: Color) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    if (a.isPhoto) {
        val bitmap by produceState<android.graphics.Bitmap?>(null, a.id) {
            value = withContext(Dispatchers.IO) { runCatching { session.api.chatAttachment(a.id, thumbnail = true) ?: session.api.chatAttachment(a.id) }.getOrNull()?.let { Images.decode(it, 600) } }
        }
        Box(Modifier.padding(vertical = 4.dp).size(220.dp, 165.dp).clip(RoundedCornerShape(12.dp)).background(tones.fill).clickable {
            scope.launch { session.api.chatAttachment(a.id)?.let { Links.open(context, it, a.fileName.ifBlank { "Foto.jpg" }, a.contentType.ifBlank { "image/jpeg" }) } }
        }) { bitmap?.let { Image(it.asImageBitmap(), a.fileName, contentScale = ContentScale.Crop, modifier = Modifier.fillMaxSize()) } }
    } else {
        // Videos in der App mit Ton abspielen, andere Dateien mit der passenden App öffnen.
        var playing by remember { mutableStateOf<java.io.File?>(null) }
        playing?.let { VideoPlayerDialog(it) { playing = null } }
        Row(Modifier.padding(vertical = 4.dp).clip(RoundedCornerShape(10.dp)).background(inset).clickable {
            scope.launch {
                val bytes = session.api.chatAttachment(a.id) ?: return@launch
                if (a.contentType.startsWith("video/")) playing = withContext(Dispatchers.IO) { cacheVideo(context, bytes, a.fileName.ifBlank { "Video.mp4" }) }
                else Links.open(context, bytes, a.fileName, a.contentType)
            }
        }.padding(10.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.Description, null, tint = tones.danger)
            Spacer(Modifier.width(8.dp))
            Column {
                Text(a.fileName, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurface)
                Text("${(a.sizeBytes / 1024).coerceAtLeast(1)} KB", style = MaterialTheme.typography.labelSmall, color = tones.textSecondary)
            }
        }
    }
}

@Composable
private fun nameColor(name: String?): Color {
    val palette = listOf(Color(0xFF0B2A8F), Color(0xFF1C7A45), Color(0xFFB4530A), Color(0xFF7B4FD0), Color(0xFFC0262D), Color(0xFF00838F))
    val dark = listOf(Color(0xFF9DB8FF), Color(0xFF5FCF8C), Color(0xFFF3B54A), Color(0xFFB79BFF), Color(0xFFFF7B7B), Color(0xFF4DD0E1))
    val index = ChatPresentation.colorIndex(name, palette.size)
    return if (tones.dark) dark[index] else palette[index]
}

/**
 * Eingabeleiste wie im Messenger: abgerundetes Feld mit Anhang-Knopf (Standort und Baustellenadresse; Dateien und Fotos
 * laufen über Microsoft Teams), rechts ein runder Knopf in Akzentfarbe: Senden, sobald Text da ist, sonst Diktat.
 */
@Composable
private fun Composer(
    text: String, onText: (String) -> Unit, context: ChatMessage?, editing: Boolean, onCancel: () -> Unit, teamsTargets: TeamsTargets?, onSend: () -> Unit,
    site: de.estrichone.core.ChatLocation? = null, onLocation: (de.estrichone.core.ChatLocation) -> Unit = {},
) {
    val palette = chatPalette()
    Surface(color = palette.background) {
        Column(Modifier.navigationBarsPadding().imePadding()) {
            context?.let { m ->
                Row(Modifier.fillMaxWidth().padding(start = 12.dp, end = 4.dp, top = 6.dp).clip(RoundedCornerShape(10.dp)).background(palette.other)
                    .height(androidx.compose.foundation.layout.IntrinsicSize.Min), verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.width(4.dp).fillMaxHeight().background(if (editing) MaterialTheme.colorScheme.primary else nameColor(m.senderName)))
                    Spacer(Modifier.width(8.dp))
                    Icon(if (editing) Icons.Filled.Edit else Icons.AutoMirrored.Filled.Reply, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(18.dp))
                    Spacer(Modifier.width(8.dp))
                    Column(Modifier.weight(1f).padding(vertical = 6.dp)) {
                        Text(if (editing) "Nachricht bearbeiten" else "Antwort an ${m.senderName ?: ""}", style = MaterialTheme.typography.labelLarge,
                            color = if (editing) MaterialTheme.colorScheme.primary else nameColor(m.senderName))
                        Secondary(m.summary, maxLines = 1)
                    }
                    IconButton(onClick = onCancel) { Icon(Icons.Filled.Close, "Abbrechen") }
                }
            }
            // Hinweis über dem Eingabefeld: Dateien und Fotos laufen über Microsoft Teams.
            if (!editing) FileExchangeHint(teamsTargets)
            Row(Modifier.fillMaxWidth().padding(start = 8.dp, end = 8.dp, top = 4.dp, bottom = 8.dp), verticalAlignment = Alignment.Bottom) {
                Row(Modifier.weight(1f).shadow(0.5.dp, RoundedCornerShape(24.dp)).clip(RoundedCornerShape(24.dp)).background(palette.other),
                    verticalAlignment = Alignment.Bottom) {
                    TextField(text, onText, placeholder = { Text("Nachricht") }, maxLines = 5, modifier = Modifier.weight(1f).testTag("chatInput"),
                        colors = TextFieldDefaults.colors(focusedContainerColor = Color.Transparent, unfocusedContainerColor = Color.Transparent,
                            focusedIndicatorColor = Color.Transparent, unfocusedIndicatorColor = Color.Transparent))
                    if (!editing) LocationButton(site, onLocation)
                }
                Spacer(Modifier.width(6.dp))
                val canSend = text.isNotBlank()
                Box(Modifier.size(48.dp).clip(CircleShape).background(if (canSend || !editing) MaterialTheme.colorScheme.primary else tones.fillStrong),
                    contentAlignment = Alignment.Center) {
                    androidx.compose.runtime.CompositionLocalProvider(androidx.compose.material3.LocalContentColor provides MaterialTheme.colorScheme.onPrimary) {
                        if (canSend || editing) {
                            IconButton(onClick = onSend, enabled = canSend, modifier = Modifier.testTag("chatSend")) {
                                Icon(if (editing) Icons.Filled.Done else Icons.AutoMirrored.Filled.Send, if (editing) "Änderung sichern" else "Senden",
                                    tint = MaterialTheme.colorScheme.onPrimary)
                            }
                        } else {
                            // Ohne Text: Diktat (keine Sprachnachrichten, die Erkennung schreibt Text ins Feld).
                            DictationButton { onText(appendDictation(text, it)) }
                        }
                    }
                }
            }
        }
    }
}

/** Standort teilen: eigener Standort (nach Freigabe) oder Adresse der Baustelle. Statt des früheren Anhang-Knopfs. */
@Composable
private fun LocationButton(site: de.estrichone.core.ChatLocation?, onLocation: (de.estrichone.core.ChatLocation) -> Unit) {
    val context = LocalContext.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    var menu by remember { mutableStateOf(false) }
    fun shareOwn() {
        scope.launch {
            val position = de.estrichone.android.support.DeviceLocation.current(context)
            if (position == null) model.error("Standort nicht verfügbar. Bitte Ortung einschalten und erneut versuchen.")
            else onLocation(de.estrichone.core.ChatLocation(position.latitude, position.longitude, "Mein Standort"))
        }
    }
    val permission = androidx.activity.compose.rememberLauncherForActivityResult(
        androidx.activity.result.contract.ActivityResultContracts.RequestMultiplePermissions(),
    ) { result -> if (result.values.any { it }) shareOwn() else model.message("Ohne Freigabe der Ortung lässt sich der Standort nicht teilen.", FeedbackKind.Warning) }
    Box {
        // Anhang-Knopf im Feld: nur Standort und Baustellenadresse (keine Dateien und Fotos, ChatComposerPolicy).
        IconButton(onClick = { menu = true }, modifier = Modifier.testTag("chatLocation")) {
            Icon(Icons.Filled.AttachFile, "Anhang: Standort teilen", tint = tones.textSecondary)
        }
        DropdownMenu(menu, { menu = false }) {
            DropdownMenuItem(text = { Text("Meinen Standort teilen") }, onClick = {
                menu = false
                if (de.estrichone.android.support.DeviceLocation.granted(context)) shareOwn()
                else permission.launch(de.estrichone.android.support.DeviceLocation.permissions)
            })
            site?.let { address ->
                DropdownMenuItem(text = { Text("Baustellenadresse teilen") }, onClick = { menu = false; onLocation(address) })
            }
        }
    }
}

/** Hinweis statt Anhang-Knopf: Dateien und Fotos über Microsoft Teams austauschen; mit Teams-Ziel tippbar. */
@Composable
private fun FileExchangeHint(targets: TeamsTargets?) {
    val context = LocalContext.current
    val model = LocalModel.current
    Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 8.dp, top = 4.dp).testTag("chatFileExchangeHint"), verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Outlined.Info, null, tint = tones.textSecondary, modifier = Modifier.size(16.dp))
        Spacer(Modifier.width(6.dp))
        Text(ChatComposerPolicy.FILE_EXCHANGE_HINT, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, modifier = Modifier.weight(1f))
        if (targets != null) {
            TextButton(onClick = { if (!Links.teams(context, targets)) model.error("Microsoft Teams lässt sich auf diesem Gerät nicht öffnen.") }) {
                Text("In Teams öffnen", style = MaterialTheme.typography.labelLarge)
            }
        }
    }
}

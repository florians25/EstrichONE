package de.estrichone.android.ui

import android.graphics.BitmapFactory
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
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.ExpandLess
import androidx.compose.material.icons.filled.ExpandMore
import androidx.compose.material.icons.filled.MyLocation
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.ContentCopy
import androidx.compose.material.icons.outlined.Email
import androidx.compose.material.icons.outlined.Folder
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.Layers
import androidx.compose.material.icons.outlined.LocalShipping
import androidx.compose.material.icons.outlined.PersonOutline
import androidx.compose.material.icons.outlined.Place
import androidx.compose.material.icons.outlined.TaskAlt
import androidx.compose.material.icons.outlined.Tune
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.adaptive.currentWindowAdaptiveInfo
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.window.core.layout.WindowWidthSizeClass
import de.estrichone.android.support.DeviceLocation
import de.estrichone.android.support.Images
import de.estrichone.core.AppModules
import de.estrichone.core.BasicsGuide
import de.estrichone.core.BasicsStep
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteTemplate
import de.estrichone.core.Contact
import de.estrichone.core.CustomerMailDraft
import de.estrichone.core.Dates
import de.estrichone.core.DayPlanCrew
import de.estrichone.core.DispatchDesk
import de.estrichone.core.Floors
import de.estrichone.core.FormField
import de.estrichone.core.FormSchema
import de.estrichone.core.FreeText
import de.estrichone.core.Ids
import de.estrichone.core.Inquiry
import de.estrichone.core.InquiryConversion
import de.estrichone.core.InquiryDetail
import de.estrichone.core.MaterialAccess
import de.estrichone.core.NewCustomer
import de.estrichone.core.PlanChange
import de.estrichone.core.PlanOutcome
import de.estrichone.core.PlanTime
import de.estrichone.core.PlanningWorkday
import de.estrichone.core.QuickPlan
import de.estrichone.core.ShoppingBasket
import de.estrichone.core.ShoppingListRecorder
import de.estrichone.core.SiteDelivery
import de.estrichone.core.SiteSetup
import de.estrichone.core.SiteTitle
import de.estrichone.core.convertInquiry
import de.estrichone.core.inquiries
import de.estrichone.core.inquiry
import de.estrichone.core.openChatBauakteGroup
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import java.time.LocalDate

// Neue Baustelle, offline möglich und gleich aufgebaut wie auf iOS: Startseite „Womit beginnen?“ (Standort, Anfrage, Kunde, ähnliche
// Baustelle), vier Schritte (Baustelle, Aufbau, Vor Ort, Abschluss) und eine Ergebnisseite. Adresse, Kunde und Name des Bauvorhabens
// schlägt die App vor, den Aufbau gibt der Nutzer selbst ein. Nach dem Anlegen bereitet sie Einsatz, Materialliste und Chat vor;
// gesendet wird nichts ohne Bestätigung.

/** Schritte der Anlage. */
enum class NewBauakteStep(val title: String, val icon: ImageVector, val question: String, val hint: String) {
    Site("Baustelle", Icons.Outlined.Place, "Kunde und Baustelle", "Kunde wählen, die Adresse kommt automatisch."),
    BuildUp("Aufbau", Icons.Outlined.Layers, "Was wird eingebaut?", "Bitte eintragen, was schon bekannt ist."),
    OnSite("Vor Ort", Icons.Outlined.LocalShipping, "Wie sieht es vor Ort aus?", "Sprechen oder antippen genügt."),
    Finish("Abschluss", Icons.Outlined.TaskAlt, "Passt alles?", "Nach dem Anlegen erledigt die App den Rest."),
}

/** Für Bildschirmfotos: Assistent in diesem Schritt mit Beispielangaben öffnen; [created] zeigt die Ergebnisseite. */
object NewBauaktePreset {
    var step: NewBauakteStep? = null
    var created: Boolean = false
}

/** Stand einer Aufgabe nach dem Anlegen. */
private sealed interface Progress {
    data object Running : Progress
    data class Done(val text: String) : Progress
    data class Failed(val text: String) : Progress
}

/** Vorgeschlagener Einsatz; gesendet wird er erst nach „Bestätigen“. */
private data class PlanSuggestion(val day: LocalDate, val crew: DayPlanCrew, val progress: Progress? = null)

/** Ergebnis der Anlage: was die App erledigt hat, was der Nutzer noch kurz prüft und was fehlt. */
private data class SiteCreation(
    val id: String, val title: String, val number: String? = null, val photos: Int = 0, val chat: Progress? = null, val plan: PlanSuggestion? = null,
    val materials: Int = 0, val mail: Boolean = false, val missing: List<String> = emptyList(),
) {
    val photoText: String get() = when (photos) {
        0 -> "Angaben gespeichert"
        1 -> "1 Foto abgelegt"
        else -> "$photos Fotos abgelegt"
    }
}

/** Felder, die in den Schritten direkt stehen; alle übrigen folgen unter „Weitere Angaben“. */
private val BuildUpKeys = setOf("totalArea", "screedType", "strengthClass", "nominalThicknessMm", "insulation", "floors", "underfloorHeating", "heatingType", "baseLeveling")
private val OnSiteKeys = setOf("mixingSite", "semiTrailerAccess", "waterOnSite", "waterOnSiteLocation", "powerOnSite", "powerOnSiteLocation", "desiredDate")

private enum class Source { Customer, Inquiry, Site }

/**
 * Assistent „Neue Baustelle“ im Vollbild. Nicht wegwischbar: Die Zurück-Geste führt einen Schritt zurück, „Abbrechen“ fragt nach, wenn schon
 * etwas erfasst ist. Ab 840 dp stehen die Schritte links und die Eingaben in zwei Spalten.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun NewBauakteSheet(onDismiss: () -> Unit, inDialog: Boolean = true, onCreated: (String) -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val preset = remember { NewBauaktePreset.step }
    // `null`: Startseite „Womit beginnen?“.
    var step by remember { mutableStateOf(preset) }
    var visited by remember { mutableStateOf(preset?.let { p -> NewBauakteStep.entries.filter { it <= p }.toSet() }.orEmpty()) }
    var source by remember { mutableStateOf<Source?>(null) }
    var template by remember { mutableStateOf(BauakteTemplate.Standard) }
    var title by remember { mutableStateOf("") }
    // Zuletzt automatisch eingetragener Name; solange er unverändert ist, folgt er Kunde und Adresse.
    var automaticTitle by remember { mutableStateOf("") }
    var street by remember { mutableStateOf(if (preset != null) "Ahornweg 3" else "") }
    var postalCode by remember { mutableStateOf(if (preset != null) "84028" else "") }
    var city by remember { mutableStateOf(if (preset != null) "Landshut" else "") }
    val addressLine = listOf(street.trim(), "$postalCode $city".trim()).filter { it.isNotEmpty() }.joinToString(", ")
    // Woher die Adresse stammt; nach einer Änderung von Hand entfällt der Hinweis.
    var addressOrigin by remember { mutableStateOf(if (preset != null) addressLine to "aus dem Standort" else null) }
    var locating by remember { mutableStateOf(false) }
    var locationHint by remember { mutableStateOf<String?>(null) }
    val contacts by session.local { session.service.activeContacts() }
    val sites by session.local { session.service.bauakten() }
    var customerSearch by remember { mutableStateOf("") }
    var customerId by remember { mutableStateOf(if (preset != null) session.service.activeContacts().firstOrNull { !it.isCompany }?.id else null) }
    // Der Kunde wurde über die Adresse gefunden; nach „Ändern“ nicht wieder vorschlagen.
    var matchedCustomer by remember { mutableStateOf(customerId) }
    var matchesCustomer by remember { mutableStateOf(true) }
    var newCustomer by remember { mutableStateOf(false) }
    var customerName by remember { mutableStateOf("") }
    var company by remember { mutableStateOf(false) }
    var phone by remember { mutableStateOf("") }
    var email by remember { mutableStateOf("") }
    // Aus Lexware Office übernommen, auf dem Gerät noch nicht abgeglichen.
    var imported by remember { mutableStateOf<Pair<String, String>?>(null) }
    var siteNotes by remember { mutableStateOf(if (preset != null) "Über die Garage, Schlüssel beim Nachbarn (Hausnr. 5)" else "") }
    var description by remember { mutableStateOf("") }
    var error by remember { mutableStateOf<String?>(null) }
    var saving by remember { mutableStateOf(false) }
    var confirmCancel by remember { mutableStateOf(false) }
    val schema = remember { session.service.schema("bauakte") }
    val guide = remember(schema) { schema?.let(::BasicsGuide) }
    val lists = remember { session.service.valueLists() }
    var values by remember { mutableStateOf(if (preset != null) NewBauakteDemo.values() else emptyMap()) }
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val chat by session.chat.collectAsState()
    var lexwareSync by remember(modules) { mutableStateOf(modules.lexwareSyncDefault) }
    val lexwareState = remember { LexwareCheckState() }
    var inquiry by remember { mutableStateOf<InquiryDetail?>(null) }
    var suggestsPlan by remember { mutableStateOf(true) }
    var preparesMaterials by remember { mutableStateOf(true) }
    var opensChat by remember { mutableStateOf(true) }
    var notifiesCustomer by remember { mutableStateOf(false) }
    var creation by remember { mutableStateOf<SiteCreation?>(null) }
    var showsMail by remember { mutableStateOf(false) }

    // Fotos zu Feldern (Mischplatz), nach dem Anlegen gespeichert.
    val photoDrafts = remember {
        mutableStateMapOf<String, List<ByteArray>>().apply {
            if (preset != null) Images.demoContent(de.estrichone.core.DemoData.photos.first { it.caption == "Pumpe am Straßenrand" }.id)?.let { put("mixingSite", listOf(it)) }
        }
    }
    fun addPhotos(key: String, photos: List<ByteArray>) { photoDrafts[key] = (photoDrafts[key].orEmpty() + photos).take(FormSchema.MAX_FIELD_PHOTOS) }
    var pickingFor by remember { mutableStateOf<String?>(null) }
    // Feld, zu dem die Kamera gerade ein Foto aufnimmt (übersteht das Neuerstellen, solange die Kamera-App offen ist).
    var capturingFor by rememberSaveable { mutableStateOf<String?>(null) }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(FormSchema.MAX_FIELD_PHOTOS)) { uris ->
        val key = pickingFor ?: return@rememberLauncherForActivityResult
        pickingFor = null
        scope.launch {
            addPhotos(key, withContext(Dispatchers.IO) {
                uris.mapNotNull { uri -> runCatching { context.contentResolver.openInputStream(uri)?.use { it.readBytes() } }.getOrNull()?.let(Images::preparePhoto) }
            })
        }
    }
    val camera = rememberPhotoCapture("mischplatz") { photo ->
        val key = capturingFor ?: return@rememberPhotoCapture
        capturingFor = null
        addPhotos(key, listOf(photo))
    }

    val customer: Contact? = contacts.firstOrNull { it.id == customerId }
    val customerLabel = customer?.name ?: imported?.takeIf { it.first == customerId }?.second ?: customerName.trim().takeIf { newCustomer && it.isNotEmpty() }
    val hasCustomer = customerId != null || (newCustomer && customerName.isNotBlank())
    val hasMailAddress = !(customer?.email ?: email.takeIf { newCustomer }).isNullOrBlank()
    val canPlan = modules.isOn(AppModules.PLANNING) && "planning.manage" in permissions
    val canRequestMaterial = MaterialAccess.of(modules, permissions, cancelled = false).offersRequest
    val canMail = CustomerMailDraft.PERMISSION in permissions
    val chatOn = chat?.isAvailable == true && chat?.readOnly != true
    val offersInquiries = Inquiry.visible(modules, permissions) && Inquiry.PERMISSION_CONVERT in permissions
    val openInquiries by produceState<List<Inquiry>>(emptyList(), offersInquiries) {
        if (offersInquiries) value = withContext(Dispatchers.IO) { runCatching { session.api.inquiries(openOnly = true) }.getOrDefault(emptyList()) }
            .filter { it.isOpen && it.convertedBauakteId == null }.let { Inquiry.sorted(it) }
    }
    val day = (values["desiredDate"] as? JsonPrimitive)?.contentOrNull?.let { runCatching { LocalDate.parse(it.take(10)) }.getOrNull() }
    val desk = remember(session) { DispatchDesk(session.api, session.store.backend) }
    val freeCrew by produceState<DayPlanCrew?>(null, day, canPlan) {
        value = null
        if (canPlan && day != null) value = withContext(Dispatchers.IO) { runCatching { desk.load(day.toString()) }.getOrNull() }?.plan?.let(SiteSetup::freeCrew)
    }

    val suggestion = SiteTitle.suggest(customerLabel, customer?.isCompany ?: (newCustomer && company), street, city)
    LaunchedEffect(suggestion) {
        // Von Hand geändert oder geleert: bleibt, wie es ist.
        if (title == automaticTitle) { automaticTitle = suggestion; title = suggestion }
    }
    val sameAddress = remember(street, city, sites) { SiteSetup.sameAddress(street, city, sites) }
    LaunchedEffect(street, city, contacts) {
        delay(400)
        if (!matchesCustomer || hasCustomer || newCustomer || customerSearch.isNotBlank()) return@LaunchedEffect
        SiteSetup.customer(street, city, contacts, sites)?.let { customerId = it.id; matchedCustomer = it.id }
    }
    LaunchedEffect(step) { step?.let { visited = visited + it } }

    fun field(key: String): FormField? = schema?.fields?.firstOrNull { it.key == key }?.takeIf { schema.isShown(it, values) }
    fun value(field: FormField): JsonPrimitive? = (schema?.valueOf(field, values) as? JsonPrimitive)?.takeIf { it !is JsonNull }
    fun set(field: FormField, value: JsonElement?) { values = (schema ?: return).clearingHidden(BasicsGuide.setting(field, value, values)) }
    fun setText(field: FormField, text: String) = set(field, text.takeIf { it.isNotEmpty() }?.let(::JsonPrimitive))
    fun isFlag(field: FormField): Boolean? = value(field)?.takeIf { !it.isString }?.booleanOrNull
    fun label(field: FormField): String = if (field.required) "${field.label} *" else field.label

    fun parts(item: NewBauakteStep): List<BasicsStep> = when (item) {
        NewBauakteStep.Site -> emptyList()
        NewBauakteStep.BuildUp -> listOf(BasicsStep.Object)
        NewBauakteStep.OnSite -> listOf(BasicsStep.Conditions, BasicsStep.Schedule)
        NewBauakteStep.Finish -> listOf(BasicsStep.Texts)
    }

    /** Fehlende Pflichtangaben eines Schritts. */
    fun problem(item: NewBauakteStep): String? {
        if (item == NewBauakteStep.Site) return when {
            !hasCustomer -> "Bitte einen Kunden wählen oder neu anlegen."
            title.isBlank() -> "Bitte das Bauvorhaben angeben."
            else -> null
        }
        val missing = parts(item).flatMap { guide?.fields(it).orEmpty() }.filter { it.required && schema!!.isShown(it, values) && BasicsGuide.isEmpty(schema.valueOf(it, values)) }
        return if (missing.isEmpty()) null else "Bitte noch angeben: ${missing.joinToString(", ") { it.label }}."
    }

    fun hasInput(): Boolean = title != automaticTitle || customerId != null || newCustomer || street.isNotBlank() || city.isNotBlank() ||
        creationProject(schema, values).isNotEmpty() || siteNotes.isNotBlank() || description.isNotBlank() || photoDrafts.values.any { it.isNotEmpty() }

    fun takeAddress(newStreet: String?, newPostalCode: String?, newCity: String?, origin: String) {
        newStreet?.let { street = it }
        newPostalCode?.let { postalCode = it }
        newCity?.let { city = it }
        addressOrigin = listOf(street.trim(), "$postalCode $city".trim()).filter { it.isNotEmpty() }.joinToString(", ") to origin
    }

    /** Ersetzt alle Teile der Adresse, damit nichts vom vorigen Kunden stehen bleibt. */
    fun takeCustomerAddress(contact: Contact) = takeAddress(contact.street.orEmpty(), contact.postalCode.orEmpty(), contact.city.orEmpty(), "vom Kunden")

    /**
     * Kunde aus der Kartei gewählt: Seine Anschrift gilt als Baustelle. Eine schon eingetragene Adresse (von Hand, Standort, Anfrage)
     * bleibt stehen; die des vorher gewählten Kunden wird ersetzt.
     */
    fun takeCustomer(contact: Contact) {
        newCustomer = false
        customerId = contact.id
        matchedCustomer = null
        customerSearch = ""
        val current = listOf(street.trim(), "$postalCode $city".trim()).filter { it.isNotEmpty() }.joinToString(", ")
        val replaceable = current.isEmpty() || addressOrigin == (current to "vom Kunden")
        if (replaceable && !locating && contact.addressLine != null) takeCustomerAddress(contact)
    }

    fun locate() {
        scope.launch {
            locating = true
            locationHint = null
            val position = DeviceLocation.current(context)
            val found = position?.let { place ->
                withContext(Dispatchers.IO) {
                    @Suppress("DEPRECATION")
                    runCatching { android.location.Geocoder(context, java.util.Locale.GERMANY).getFromLocation(place.latitude, place.longitude, 1)?.firstOrNull() }.getOrNull()
                }
            }
            if (found != null && (found.thoroughfare != null || found.locality != null)) {
                takeAddress(listOfNotNull(found.thoroughfare, found.subThoroughfare).joinToString(" ").ifEmpty { null }, found.postalCode, found.locality, "aus dem Standort")
            } else {
                locationHint = if (position == null) "Der Standort konnte nicht bestimmt werden." else "Zum Standort wurde keine Adresse gefunden. Bitte von Hand eingeben."
            }
            locating = false
        }
    }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { result ->
        if (result.values.any { it }) locate() else locationHint = "Kein Zugriff auf den Standort. Die Adresse kann von Hand eingegeben werden."
    }
    fun useLocation() { if (DeviceLocation.granted(context)) locate() else permission.launch(DeviceLocation.permissions) }

    /** Anfrage übernehmen: Kunde, Adresse und die Angaben, die der Kunde selbst gemacht hat. */
    fun take(item: Inquiry) {
        source = null
        scope.launch {
            saving = true
            val result = withContext(Dispatchers.IO) { runCatching { session.api.inquiry(item.id) } }
            saving = false
            val detail = result.getOrElse { model.error(it.message ?: "Anfragen lassen sich nur online übernehmen."); return@launch }
            val proposal = InquiryConversion.of(detail)
            inquiry = detail
            notifiesCustomer = proposal.notifyCustomer
            takeAddress(proposal.siteStreet.ifEmpty { null }, proposal.sitePostalCode.ifEmpty { null }, proposal.siteCity.ifEmpty { null }, "aus der Anfrage")
            val known = contacts.firstOrNull { it.id == proposal.customerId } ?: contacts.firstOrNull { it.email != null && it.email.equals(proposal.email, ignoreCase = true) }
            customerId = known?.id
            matchedCustomer = null
            newCustomer = known == null
            if (known == null) {
                customerName = detail.inquiry.title
                company = !detail.inquiry.company.isNullOrBlank()
                phone = proposal.phone
                email = proposal.email
            }
            schema?.let { values = values + SiteSetup.project(detail.inquiry, it, lists) }
            step = NewBauakteStep.Site
        }
    }

    // Anlegen

    /** Wichtige Angaben, die noch fehlen, für „Noch offen“. */
    fun missingFields(): List<String> = (listOfNotNull(if (addressLine.isEmpty()) "Adresse der Baustelle" else null,
        if ((customer?.phone ?: phone.takeIf { newCustomer }).isNullOrBlank()) "Telefon des Kunden" else null) +
        schema?.fields.orEmpty().filter { it.key in guide!!.importantKeys && schema!!.isShown(it, values) && BasicsGuide.isEmpty(schema.valueOf(it, values)) }.map { it.label }).take(4)

    fun storePhotos(id: String) {
        for ((key, photos) in photoDrafts) {
            val field = schema?.fields?.firstOrNull { it.key == key } ?: continue
            if (photos.isNotEmpty()) session.service.addFieldPhotos(id, field, photos)
        }
    }

    /** Anfrage auf dem Server zur Bauakte machen und die eigenen Angaben ergänzen; `null`: nicht angelegt, die Meldung steht oben. */
    suspend fun convert(detail: InquiryDetail, project: Map<String, JsonElement>): Pair<String, Boolean>? {
        val input = InquiryConversion.of(detail).let {
            it.copy(title = title.trim(), siteStreet = street.trim(), sitePostalCode = postalCode.trim(), siteCity = city.trim(), customerId = customerId, createCustomer = customerId == null,
                callerName = if (newCustomer) customerName.trim() else it.callerName, phone = if (newCustomer) phone.trim() else it.phone,
                email = if (newCustomer) email.trim() else it.email, notifyCustomer = notifiesCustomer && hasMailAddress)
        }
        // Ein eben erst übernommener Kunde muss auf dem Server sein, bevor die Anfrage auf ihn zeigt.
        session.synchronize()
        val id = withContext(Dispatchers.IO) { runCatching { session.api.convertInquiry(detail.inquiry.id, input).bauakteId.lowercase() } }.getOrElse {
            error = it.message ?: "Keine Verbindung. Eine Anfrage lässt sich nur online übernehmen."
            return null
        }
        // Die Bauakte kommt mit dem nächsten Abgleich auf das Gerät, dann folgen die eigenen Angaben.
        session.synchronize()
        val created = session.service.bauakte(id) ?: return id to false
        fun joined(old: String?, new: String): String? = new.trim().takeIf { it.isNotEmpty() && old?.contains(it) != true }?.let { listOfNotNull(old?.ifBlank { null }, it).joinToString("\n") }
        val changes = mutableMapOf<String, Any?>("project" to JsonObject(created.project + project))
        joined(created.siteNotesAndAccess, siteNotes)?.let { changes["siteNotes"] = it }
        joined(created.description, description)?.let { changes["description"] = it }
        session.service.updateBauakte(id, changes)
        storePhotos(id)
        return id to true
    }

    /** Nach dem Übertragen: Nummer vom Server und Chat der Baustelle. */
    suspend fun finish(id: String) {
        session.synchronize()
        creation = creation?.copy(number = session.service.bauakte(id)?.number)
        if (creation?.chat == null) return
        val members = withContext(Dispatchers.IO) { runCatching { session.api.openChatBauakteGroup(id).members.size } }.getOrNull()
        creation = creation?.copy(chat = when (members) {
            null -> Progress.Failed("Später in der Bauakte eröffnen")
            1 -> Progress.Done("1 Person eingeladen")
            else -> Progress.Done("$members Personen eingeladen")
        })
    }

    fun submit(uncheckedConfirmed: Boolean = false) {
        if (saving || creation != null) return
        NewBauakteStep.entries.firstOrNull { problem(it) != null }?.let { item -> step = item; error = problem(item); return }
        scope.launch {
            saving = true
            try {
                // Neuer Kunde: erst in Lexware Office prüfen, dann anlegen.
                if (customerId == null && !lexwareState.confirm(session, customerName, company, street, postalCode, city, phone, uncheckedConfirmed)) {
                    if (lexwareState.hits.isNotEmpty()) {
                        step = NewBauakteStep.Site
                        error = "Dieser Kunde ist bereits in Lexware Office vorhanden. Bitte übernehmen Sie ihn oder wählen Sie „Trotzdem neu anlegen“."
                    }
                    return@launch
                }
                val project = creationProject(schema, values)
                val materials = if (canRequestMaterial && preparesMaterials) SiteSetup.materials(project, lists, day?.toString()) else emptyList()
                val crew = freeCrew
                val detail = inquiry
                var missing = emptyList<String>()
                val id = if (detail != null) {
                    val result = convert(detail, project) ?: return@launch
                    if (!result.second) missing = listOf("Aufbau und Hinweise")
                    result.first
                } else try {
                    session.service.createBauakte(title, street, postalCode, city, template, customerId,
                        if (customerId == null) NewCustomer(customerName, company, street, postalCode, city, phone, email.ifBlank { null },
                            lexwareSync = if (modules.lexwareOn) lexwareSync else null) else null,
                        description = description, project = project, siteNotes = siteNotes).also(::storePhotos)
                } catch (e: IllegalArgumentException) {
                    error = e.message
                    return@launch
                }
                if (materials.isNotEmpty()) ShoppingListRecorder(session.store).setBasket(ShoppingBasket(materials), id)
                creation = SiteCreation(id, title.trim(), photos = photoDrafts.values.sumOf { it.size }, chat = if (chatOn && opensChat) Progress.Running else null,
                    plan = if (canPlan && suggestsPlan && crew != null && day != null) PlanSuggestion(day, crew) else null, materials = materials.size,
                    // Eine übernommene Anfrage beantwortet der Server selbst, sonst öffnet die Ergebnisseite die vorbereitete E-Mail.
                    mail = canMail && notifiesCustomer && hasMailAddress && detail == null, missing = missing + missingFields())
                finish(id)
            } finally {
                saving = false
            }
        }
    }

    /** Vorgeschlagenen Einsatz nach Bestätigung in die Planung übernehmen. */
    fun confirmPlan() {
        val current = creation ?: return
        val plan = current.plan ?: return
        creation = current.copy(plan = plan.copy(progress = Progress.Running))
        scope.launch {
            session.synchronize()
            val start = PlanTime.suggestedStart(plan.crew)
            val change = PlanChange.Assign(Ids.v7(), current.id, current.title, plan.crew.id, plan.day.toString(), QuickPlan.defaultActivity(null), PlanTime.text(start),
                PlanningWorkday.end.takeIf { it.isAfter(start) }?.let(PlanTime::text))
            val progress = when (val outcome = withContext(Dispatchers.IO) { desk.perform(change) }) {
                is PlanOutcome.Applied -> Progress.Done("${plan.crew.name}, ${PlanTime.clock(start)} eingeplant")
                PlanOutcome.Queued -> Progress.Done(DispatchDesk.QUEUED)
                is PlanOutcome.Failed -> Progress.Failed(outcome.message)
            }
            creation = creation?.copy(plan = plan.copy(progress = progress))
        }
    }

    LaunchedEffect(Unit) { if (preset != null && NewBauaktePreset.created) { delay(1500); submit() } }

    fun goNext(item: NewBauakteStep) {
        error = problem(item)
        if (error == null) step = NewBauakteStep.entries.getOrNull(item.ordinal + 1) ?: item
    }
    fun cancel() { if (hasInput()) confirmCancel = true else onDismiss() }
    fun back() {
        error = null
        val current = step
        val done = creation
        when {
            done != null -> onCreated(done.id)
            current == null -> cancel()
            current == NewBauakteStep.Site -> step = null
            else -> step = NewBauakteStep.entries[current.ordinal - 1]
        }
    }

    // Eingaben

    @Composable
    fun NumberInput(key: String) {
        val item = field(key) ?: return
        WizardField(label(item)) {
            val number = value(item)?.takeIf { !it.isString }?.contentOrNull?.toDoubleOrNull()
            var text by remember { mutableStateOf(BasicsGuide.numberText(number)) }
            LaunchedEffect(number) { if (text.replace(',', '.').toDoubleOrNull() != number) text = BasicsGuide.numberText(number) }
            OutlinedTextField(text, { input ->
                text = input.filter { it.isDigit() || (item.type == "number" && (it == ',' || it == '.')) }
                val parsed = text.replace(',', '.').toDoubleOrNull()
                set(item, parsed?.let { if (item.type == "integer") JsonPrimitive(it.toLong()) else JsonPrimitive(it) })
            }, singleLine = true, placeholder = { Text("Keine Angabe") }, suffix = item.unit?.let { { Text(it) } }, modifier = Modifier.fillMaxWidth().testTag("basicsNumber-$key"),
                keyboardOptions = KeyboardOptions(keyboardType = if (item.type == "integer") KeyboardType.Number else KeyboardType.Decimal, imeAction = ImeAction.Done))
        }
    }

    @Composable
    fun MenuInput(key: String) {
        val item = field(key) ?: return
        val current = value(item)?.contentOrNull
        val isText = item.list == null
        // Die Dämmung ist ein Textfeld mit Vorschlägen aus der Werteliste.
        val options = lists.items(item.list ?: key).map { (if (isText) it.label else it.key) to it.label }
        WizardField(label(item)) {
            if (options.isEmpty()) TextInput(current.orEmpty(), { setText(item, it) }, item.help ?: "Keine Angabe", "field-$key")
            else WizardMenu(current, options, allowsOther = isText, tag = "basicsList-$key") { setText(item, it.orEmpty()) }
        }
    }

    @Composable
    fun YesNo(item: FormField) {
        val flag = isFlag(item)
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            ChoiceButton("Ja", flag == true, Modifier.weight(1f).testTag("basicsYes-${item.key}")) { set(item, if (flag == true) null else JsonPrimitive(true)) }
            ChoiceButton("Nein", flag == false, Modifier.weight(1f).testTag("basicsNo-${item.key}")) { set(item, if (flag == false) null else JsonPrimitive(false)) }
        }
    }

    @Composable
    fun PhotoStrip(item: FormField) {
        WizardPhotoStrip(photoDrafts[item.key].orEmpty(), onCamera = if (camera.available) ({ capturingFor = item.key; camera.launch() }) else null,
            onPick = { pickingFor = item.key; picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
            onRemove = { index -> photoDrafts[item.key] = photoDrafts[item.key].orEmpty().filterIndexed { i, _ -> i != index } })
    }

    @Composable
    fun LongInput(key: String, prompt: String) {
        val item = field(key) ?: return
        WizardField(label(item)) {
            if (item.photoKey != null) PhotoStrip(item)
            TextInput(value(item)?.contentOrNull.orEmpty(), { setText(item, it.take(2000)) }, prompt, "field-$key", dictation = true)
        }
    }

    @Composable
    fun Heating() {
        val item = field("underfloorHeating") ?: return
        WizardField(label(item)) { YesNo(item) }
        MenuInput("heatingType")
    }

    @Composable
    fun FloorInput() {
        val item = field("floors") ?: return
        val text = value(item)?.contentOrNull
        val common = listOf("KG", "EG", "OG", "DG")
        val chosen = Floors.parse(text)
        // Weitere Geschosse erscheinen als Kachel, sobald sie gewählt sind.
        val shown = common + chosen.filter { floor -> common.none { Floors.same(it, floor) } }
        fun toggle(floor: String) = setText(item, Floors.toggle(floor, text).orEmpty())
        WizardField(label(item)) {
            shown.chunked(4).forEach { row ->
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    row.forEach { floor -> ChoiceButton(floor, chosen.any { Floors.same(it, floor) }, Modifier.weight(1f).testTag("floorsChip-$floor")) { toggle(floor) } }
                    repeat(4 - row.size) { Spacer(Modifier.weight(1f)) }
                }
            }
            var open by remember { mutableStateOf(false) }
            Box {
                TextButton(onClick = { open = true }, contentPadding = PaddingValues(horizontal = 4.dp), modifier = Modifier.testTag("floorsMore")) { Text("Weiteres Geschoss") }
                DropdownMenu(open, { open = false }) {
                    Floors.standard.filter { floor -> shown.none { Floors.same(it, floor) } }.forEach { floor ->
                        DropdownMenuItem(text = { Text(floor) }, onClick = { open = false; toggle(floor) })
                    }
                }
            }
        }
    }

    @Composable
    fun VolumeNote() {
        SiteSetup.volumeText(values)?.let { WizardNote("Berechnet aus Fläche und Nenndicke", tones.infoSoft, title = it) }
    }

    /** Übrige Felder des Formulars, zugeklappt; fehlt dort eine Pflichtangabe, sind sie von selbst offen. */
    @Composable
    fun More(item: NewBauakteStep, direct: Set<String>) {
        val g = guide
        val groups = parts(item).flatMap { g?.groups(it).orEmpty() }.map { group -> group.copy(fields = group.fields.filter { it.key !in direct && schema!!.isShown(it, values) }) }
            .filter { it.fields.isNotEmpty() }
        val fields = groups.flatMap { it.fields }
        if (fields.isEmpty() && item != NewBauakteStep.BuildUp) return
        MoreFields(if (fields.isEmpty()) "Art der Bauakte" else fields.take(4).joinToString(", ") { it.label },
            isFilled = fields.any { it.required || !BasicsGuide.isEmpty(schema!!.valueOf(it, values)) }) {
            if (item == NewBauakteStep.BuildUp) WizardField("Art der Bauakte") {
                ChoiceTiles(BauakteTemplate.entries.map { it.key to it.title }, template.key) { key -> BauakteTemplate.entries.firstOrNull { it.key == key }?.let { template = it } }
            }
            groups.forEach { group ->
                Text(group.label, style = SectionTitle, modifier = Modifier.padding(top = 4.dp, start = 2.dp))
                group.fields.forEach { entry ->
                    BasicsFieldInput(entry, g!!, lists, values, null, onChange = { values = it }, onCamera = null)
                    if (entry.photoKey != null) PhotoStrip(entry)
                }
            }
        }
    }

    // Schritt 1, Baustelle

    @Composable
    fun AddressInput() {
        WizardField("Adresse", origin = addressOrigin?.takeIf { it.first == addressLine && addressLine.isNotEmpty() }?.second) {
            OutlinedTextField(street, { street = it }, singleLine = true, placeholder = { Text("Straße und Hausnummer") }, modifier = Modifier.fillMaxWidth().testTag("newStreet"),
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Next), trailingIcon = {
                    if (locating) CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                    else IconButton(onClick = { useLocation() }, modifier = Modifier.testTag("newUseLocation")) { Icon(Icons.Filled.MyLocation, "Aktuellen Standort übernehmen") }
                })
            Row(horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                OutlinedTextField(postalCode, { postalCode = it.filter(Char::isDigit).take(5) }, singleLine = true, placeholder = { Text("PLZ") }, modifier = Modifier.width(104.dp),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number, imeAction = ImeAction.Next))
                OutlinedTextField(city, { city = it }, singleLine = true, placeholder = { Text("Ort") }, modifier = Modifier.weight(1f).testTag("newCity"),
                    keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Done))
            }
            if (customer?.addressLine != null && !locating &&
                (street.trim() != customer.street.orEmpty() || postalCode.trim() != customer.postalCode.orEmpty() || city.trim() != customer.city.orEmpty())) {
                OutlinedButton(onClick = { takeCustomerAddress(customer) },
                    modifier = Modifier.fillMaxWidth().heightIn(min = 50.dp).testTag("newUseCustomerAddress")) { Text("Adresse des Kunden übernehmen") }
            }
            locationHint?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
        }
    }

    @Composable
    fun CustomerInput() {
        val chosen = customerLabel?.takeIf { customerId != null }
        if (chosen != null) {
            WizardField("Kunde", origin = if (matchedCustomer == customerId) "passt zur Adresse" else null) {
                SectionCard {
                    Row(Modifier.fillMaxWidth().padding(start = 15.dp, end = 8.dp, top = 8.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                        Avatar(de.estrichone.core.initials(chosen), 40.dp)
                        Column(Modifier.weight(1f).padding(horizontal = 12.dp)) {
                            Text(chosen, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                            (if (customer == null) "Aus Lexware Office übernommen" else customer.phone ?: customer.addressLine ?: customer.customerNumber)?.let { Secondary(it, maxLines = 1) }
                        }
                        TextButton(onClick = { customerId = null; imported = null; matchedCustomer = null; matchesCustomer = false }, modifier = Modifier.testTag("removeCustomer")) { Text("Ändern") }
                    }
                }
            }
            return
        }
        WizardField("Kunde") {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                ChoiceButton("Kunde suchen", !newCustomer, Modifier.weight(1f).testTag("customerModeSearch")) { newCustomer = false }
                ChoiceButton("Neuer Kunde", newCustomer, Modifier.weight(1f).testTag("customerModeNew")) {
                    if (!newCustomer) { newCustomer = true; customerName = customerSearch.trim() }
                }
            }
            if (!newCustomer) {
                // Feld und Treffer zusammen heranrollen, damit die Treffer nicht hinter der Tastatur stehen.
                Column(Modifier.fillMaxWidth().staysAboveKeyboard(customerSearch), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    SearchField(customerSearch, { customerSearch = it }, "Name, Nummer oder Ort", Modifier.testTag("newCustomerSearch"))
                    if (customerSearch.isNotBlank()) {
                        val found = contacts.filter { it.matches(customerSearch) }.take(5)
                        if (found.isEmpty()) Secondary("Kein Kunde gefunden. Mit „Neuer Kunde“ erfassen.")
                        else SectionCard {
                            found.forEachIndexed { i, c ->
                                if (i > 0) RowDivider()
                                RowItem(c.name, subtitle = c.subtitle, onClick = { takeCustomer(c) })
                            }
                        }
                    }
                }
            } else {
                val similar = remember(customerName, city) { duplicates(contacts, customerName, city) }
                if (similar.isNotEmpty()) SectionCard {
                    Text("Ähnliche Kunden vorhanden. Bitte prüfen.", style = MaterialTheme.typography.titleSmall, modifier = Modifier.padding(horizontal = 15.dp, vertical = 10.dp))
                    similar.forEach { c ->
                        RowDivider()
                        RowItem(c.name, subtitle = c.subtitle, onClick = { takeCustomer(c) }, trailing = { TextChip("Übernehmen", Tone.Blue) })
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    ChoiceButton("Privatperson", !company, Modifier.weight(1f)) { company = false }
                    ChoiceButton("Firma", company, Modifier.weight(1f)) { company = true }
                }
                // Ähnliche Kunden erscheinen darüber und schieben das Feld nach unten.
                OutlinedTextField(customerName, { customerName = it }, singleLine = true, placeholder = { Text(if (company) "Firmenname" else "Vor- und Nachname") },
                    modifier = Modifier.fillMaxWidth().testTag("newCustomerName").staysAboveKeyboard(similar.size),
                    keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Next))
                OutlinedTextField(phone, { phone = it }, singleLine = true, placeholder = { Text("Telefon") }, modifier = Modifier.fillMaxWidth(),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Phone, imeAction = ImeAction.Next))
                OutlinedTextField(email, { email = it }, singleLine = true, placeholder = { Text("E-Mail") }, modifier = Modifier.fillMaxWidth(),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Email, imeAction = ImeAction.Done))
                if (modules.lexwareOn) SwitchRow("Mit Lexware Office abgleichen", "Aus: Der Kunde bleibt nur in EstrichONE.", lexwareSync) { lexwareSync = it }
                LexwareCustomerCheck(session, lexwareState, customerName, company, street, postalCode, city, phone,
                    onImported = { id, name -> imported = id to name; customerId = id; newCustomer = false; error = null },
                    onUnchecked = { submit(uncheckedConfirmed = true) })
            }
        }
    }

    @Composable
    fun TitleInput() {
        WizardField("Bauvorhaben", origin = if (title.isNotEmpty() && title == automaticTitle) "aus Name und Ort" else null) {
            OutlinedTextField(title, { title = it }, placeholder = { Text("z. B. Müller, Landshut") }, singleLine = true, modifier = Modifier.fillMaxWidth().testTag("newTitle"),
                trailingIcon = if (title.isEmpty()) null else ({ IconButton(onClick = { title = "" }) { Icon(Icons.Filled.Close, "Bauvorhaben leeren") } }),
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences, imeAction = ImeAction.Done))
            if (title.isBlank() && suggestion.isNotBlank()) TextButton(onClick = { automaticTitle = suggestion; title = suggestion }) { Text("Vorschlag übernehmen: $suggestion") }
        }
        if (sameAddress.isEmpty() && street.isNotBlank() && city.isNotBlank()) WizardNote("An dieser Adresse gibt es noch keine Bauakte.", tones.successSoft)
        if (sameAddress.isNotEmpty()) {
            Text("Vielleicht schon angelegt", style = SectionTitle, modifier = Modifier.padding(top = 4.dp, start = 2.dp))
            SectionCard {
                sameAddress.take(4).forEachIndexed { index, site ->
                    if (index > 0) RowDivider()
                    RowItem(listOfNotNull(site.number, site.title).joinToString(", "), icon = Icons.Outlined.Folder, iconTint = Tone.Amber.ink, iconBackground = Tone.Amber.soft,
                        subtitle = site.addressLine, modifier = Modifier.testTag("similarBauakte"), onClick = { onCreated(site.id) }, trailing = { TextChip("Öffnen", Tone.Amber, Modifier.padding(start = 8.dp)) })
                }
            }
        }
    }

    // Schritt 3, Vor Ort

    @Composable
    fun Delivery() {
        val item = field("semiTrailerAccess") ?: return
        val current = SiteDelivery.of(values)
        WizardField(if (item.required) "Anlieferung *" else "Anlieferung") {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                SiteDelivery.entries.forEach { kind ->
                    ChoiceButton(kind.title, current == kind, Modifier.weight(1f).testTag("delivery-${kind.name}")) { values = kind.set(values) }
                }
            }
        }
    }

    @Composable
    fun Supplies() {
        val water = field("waterOnSite")
        val power = field("powerOnSite")
        if (water != null || power != null) Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            if (water != null) WizardField("Wasser", Modifier.weight(1f)) { YesNo(water) }
            if (power != null) WizardField("Strom", Modifier.weight(1f)) { YesNo(power) }
        }
        LongInput("waterOnSiteLocation", "Wo ist der Anschluss?")
        LongInput("powerOnSiteLocation", "Wo ist der Anschluss?")
    }

    @Composable
    fun Wish() {
        val item = field("desiredDate") ?: return
        WizardField(label(item)) {
            DateField("", value(item)?.contentOrNull) { setText(item, it.orEmpty()) }
            freeCrew?.takeIf { day != null }?.let {
                Text("${it.name} ist an diesem Tag noch frei.", style = MaterialTheme.typography.bodySmall, fontWeight = FontWeight.SemiBold, color = tones.success,
                    modifier = Modifier.testTag("freeCrewHint"))
            }
        }
    }

    // Schritt 4, Abschluss

    @Composable
    fun Summary() {
        val rows = listOfNotNull(
            "Kunde" to (customerLabel?.let { if (customerId == null) "$it (neu)" else it } ?: "nicht gewählt"), "Baustelle" to addressLine.ifEmpty { "noch ohne Adresse" },
            "Bauvorhaben" to title.ifBlank { "nicht angegeben" }, SiteSetup.buildUpText(values, lists)?.let { "Aufbau" to it }, SiteSetup.areaText(values)?.let { "Fläche" to it },
            day?.let { "Termin" to "${Dates.weekdayShort(it)}, ${Dates.date(it)}" },
        )
        SectionCard(Modifier.testTag("newSummary")) {
            rows.forEachIndexed { index, (name, text) ->
                if (index > 0) RowDivider()
                Row(Modifier.fillMaxWidth().padding(horizontal = 15.dp, vertical = 11.dp)) {
                    Text(name, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
                    Text(text, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.End, modifier = Modifier.weight(1f).padding(start = 12.dp))
                }
            }
        }
    }

    @Composable
    fun Automations() {
        if (!canPlan && !canRequestMaterial && !chatOn && !canMail) return
        val hasMaterials = SiteSetup.materials(values, lists).isNotEmpty()
        val dayText = day?.let { "${it.dayOfMonth}. ${it.month.getDisplayName(java.time.format.TextStyle.FULL, java.util.Locale.GERMANY)}" }
        val rows = buildList<@Composable () -> Unit> {
            if (canPlan) add {
                Automation(Icons.Filled.CalendarMonth, Tone.Turquoise, "Einsatz vorschlagen", when {
                    dayText == null -> "Dafür einen Wunschtermin angeben"
                    else -> freeCrew?.let { "${it.name}, $dayText" } ?: "Am $dayText ist keine Kolonne frei"
                }, suggestsPlan, freeCrew != null) { suggestsPlan = it }
            }
            if (canRequestMaterial) add {
                Automation(Icons.Outlined.Inventory2, Tone.Amber, "Materialliste vorbereiten", if (hasMaterials) "Aus Fläche und Aufbau berechnet" else "Dafür Fläche und Aufbau angeben",
                    preparesMaterials, hasMaterials) { preparesMaterials = it }
            }
            if (chatOn) add { Automation(Icons.Outlined.ChatBubbleOutline, Tone.Blue, "Chat eröffnen", "Mit Kolonne und Bauleitung", opensChat, true) { opensChat = it } }
            if (canMail) add {
                Automation(Icons.Outlined.Email, Tone.Blue, "Kunden benachrichtigen", if (!hasMailAddress) "Für den Kunden ist keine E-Mail hinterlegt"
                    else if (inquiry == null) "E-Mail, Versand nach Ihrer Prüfung" else "E-Mail zur übernommenen Anfrage", notifiesCustomer, hasMailAddress) { notifiesCustomer = it }
            }
        }
        Text("Das erledigt die App", style = SectionTitle, modifier = Modifier.padding(top = 4.dp, start = 2.dp))
        SectionCard { rows.forEachIndexed { index, row -> if (index > 0) RowDivider(); row() } }
    }

    @Composable
    fun FinishMore() {
        val fields = guide?.fields(BasicsStep.Texts).orEmpty().filter { schema!!.isShown(it, values) }
        MoreFields("Bemerkungen und Freitexte", isFilled = description.isNotBlank() || fields.any { it.required || !BasicsGuide.isEmpty(schema!!.valueOf(it, values)) }) {
            WizardField("Bemerkungen") { TextInput(description, { description = it.take(FreeText.REMARKS_MAX) }, "Bauvorhaben, Besonderheiten, Absprachen", "newDescription", dictation = true, lines = 3) }
            fields.forEach { BasicsFieldInput(it, guide!!, lists, values, null, onChange = { new -> values = new }, onCamera = null) }
        }
    }

    @Composable
    fun Leading(item: NewBauakteStep) {
        when (item) {
            // Erst der Kunde: Seine Anschrift steht danach schon bei der Adresse.
            NewBauakteStep.Site -> { CustomerInput(); AddressInput() }
            NewBauakteStep.BuildUp -> { NumberInput("totalArea"); FloorInput(); Heating(); VolumeNote(); More(item, BuildUpKeys) }
            NewBauakteStep.OnSite -> {
                WizardField("Zugang und Hinweise") {
                    TextInput(siteNotes, { siteNotes = it.take(FreeText.SITE_NOTES_MAX) }, "Zufahrt, Schlüssel, Pumpenstandort", "siteNotesField", dictation = true)
                }
                LongInput("mixingSite", "Wo kann gemischt werden?")
            }
            NewBauakteStep.Finish -> Summary()
        }
    }

    @Composable
    fun Trailing(item: NewBauakteStep) {
        when (item) {
            NewBauakteStep.Site -> TitleInput()
            NewBauakteStep.BuildUp -> { MenuInput("screedType"); MenuInput("strengthClass"); NumberInput("nominalThicknessMm"); MenuInput("insulation"); MenuInput("baseLeveling") }
            NewBauakteStep.OnSite -> { Delivery(); Supplies(); Wish(); More(item, OnSiteKeys) }
            NewBauakteStep.Finish -> { Automations(); FinishMore() }
        }
    }

    @Composable
    fun StepContent(item: NewBauakteStep) {
        if (item == NewBauakteStep.BuildUp) {
            // Auf dem Telefon in der Reihenfolge, in der man es abfragt: Fläche, Estrich, Dicke, Geschosse.
            NumberInput("totalArea")
            Row(horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                Box(Modifier.weight(1f)) { MenuInput("screedType") }
                Box(Modifier.weight(1f)) { MenuInput("strengthClass") }
            }
            Row(horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                Box(Modifier.weight(1f)) { NumberInput("nominalThicknessMm") }
                Box(Modifier.weight(1f)) { MenuInput("insulation") }
            }
            Column(verticalArrangement = Arrangement.spacedBy(14.dp)) { Heating() }
            MenuInput("baseLeveling")
            FloorInput()
            VolumeNote()
            More(item, BuildUpKeys)
        } else {
            Leading(item)
            Trailing(item)
        }
    }

    @Composable
    fun Start() {
        WizardQuestion("Womit beginnen?", "Die App füllt danach so viel wie möglich selbst aus.")
        SectionCard(Modifier.testTag("newStart")) {
            RowItem("Ich bin vor Ort", icon = Icons.Filled.MyLocation, iconTint = Tone.Green.ink, iconBackground = Tone.Green.soft, subtitle = "Adresse aus dem Standort übernehmen",
                showChevron = true, modifier = Modifier.testTag("startLocation"), onClick = { step = NewBauakteStep.Site; useLocation() })
            if (offersInquiries) {
                RowDivider()
                RowItem("Aus einer Anfrage", icon = Icons.Outlined.Email, iconTint = Tone.Amber.ink, iconBackground = Tone.Amber.soft, subtitle = "Kunde, Adresse und Angaben sind schon da",
                    showChevron = openInquiries.isEmpty(), modifier = Modifier.testTag("startInquiry"), onClick = { source = Source.Inquiry },
                    trailing = if (openInquiries.isEmpty()) null else ({ TextChip("${openInquiries.size} offen", Tone.Amber) }))
            }
            RowDivider()
            RowItem("Bestehender Kunde", icon = Icons.Outlined.PersonOutline, iconTint = Tone.Blue.ink, iconBackground = Tone.Blue.soft, subtitle = "Aus der Kundenliste",
                showChevron = true, modifier = Modifier.testTag("startCustomer"), onClick = { source = Source.Customer })
            RowDivider()
            RowItem("Ähnliche Baustelle", icon = Icons.Outlined.ContentCopy, iconTint = Tone.Turquoise.ink, iconBackground = Tone.Turquoise.soft, subtitle = "Aufbau und Angaben übernehmen",
                showChevron = true, modifier = Modifier.testTag("startSimilar"), onClick = { source = Source.Site })
        }
        OutlinedButton(onClick = { step = NewBauakteStep.Site }, modifier = Modifier.fillMaxWidth().heightIn(min = 50.dp).testTag("startManual")) { Text("Adresse selbst eingeben") }
        if (offersInquiries && openInquiries.isNotEmpty()) {
            Text("Offene Anfragen", style = SectionTitle, modifier = Modifier.padding(top = 4.dp, start = 2.dp))
            SectionCard { openInquiries.take(3).forEachIndexed { index, item -> if (index > 0) RowDivider(); InquiryRow(item) { take(item) } } }
        }
    }

    @Suppress("DEPRECATION")
    val wide = currentWindowAdaptiveInfo().windowSizeClass.windowWidthSizeClass == WindowWidthSizeClass.EXPANDED

    val body: @Composable () -> Unit = {
        BackHandler(enabled = true) { if (!saving || creation != null) back() }
        Surface(Modifier.fillMaxSize(), color = tones.canvas) {
            Scaffold(
                containerColor = tones.canvas,
                topBar = {
                    HeaderStatusBar()
                    TopAppBar(
                        title = { Text(if (creation == null) "Neue Baustelle" else "Bauakte", style = MaterialTheme.typography.titleLarge) },
                        navigationIcon = {
                            IconButton(onClick = { creation?.let { onCreated(it.id) } ?: cancel() }, enabled = !saving || creation != null, modifier = Modifier.testTag("newBauakteCancel")) {
                                Icon(Icons.Filled.Close, if (creation == null) "Abbrechen" else "Bauakte öffnen")
                            }
                        },
                        actions = { if (wide && step != null && creation == null) HeaderTextButton("Anlegen", Modifier.heightIn(min = 40.dp).testTag("createBauakte")) { submit() } },
                        modifier = Modifier.background(headerBrush()), colors = headerColors(),
                    )
                },
                bottomBar = {
                    // Solange geschrieben wird, gehört der Platz über der Tastatur den Feldern.
                    val current = step
                    if (!wide && current != null && creation == null && !keyboardOpen()) Column(Modifier.background(tones.card)) {
                        RowDivider()
                        Row(Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 16.dp, vertical = 12.dp), horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                            if (current != NewBauakteStep.Site) OutlinedButton(onClick = { back() }, enabled = !saving, modifier = Modifier.width(116.dp).heightIn(min = 50.dp)) { Text("Zurück") }
                            if (current != NewBauakteStep.Finish) Button(onClick = { goNext(current) }, modifier = Modifier.weight(1f).heightIn(min = 50.dp).testTag("wizardNext")) { Text("Weiter") }
                            else Button(onClick = { submit() }, enabled = !saving, modifier = Modifier.weight(1f).heightIn(min = 50.dp).testTag("createBauakte")) {
                                Text(if (saving) "Wird angelegt" else "Baustelle anlegen")
                            }
                        }
                    }
                },
            ) { padding ->
                // Jede Seite beginnt oben und mit geschlossener Tastatur; eine Fehlermeldung steht oben und wird gezeigt.
                val scroll = key(step, creation == null) { rememberScrollState() }
                val focus = LocalFocusManager.current
                LaunchedEffect(step) { focus.clearFocus() }
                LaunchedEffect(error) { if (error != null) scroll.animateScrollTo(0) }
                val page: @Composable (Modifier, @Composable ColumnScope.() -> Unit) -> Unit = { modifier, content ->
                    Column(modifier.verticalScroll(scroll).padding(horizontal = if (wide) 28.dp else 16.dp).padding(top = 14.dp, bottom = 24.dp),
                        verticalArrangement = Arrangement.spacedBy(14.dp)) {
                        error?.let { MessageBanner(de.estrichone.core.Feedback.error(it), onClose = { error = null }) }
                        content()
                    }
                }
                val current = step
                val done = creation
                if (done != null) {
                    Box(Modifier.padding(padding).fillMaxSize(), contentAlignment = Alignment.TopCenter) {
                        page(Modifier.widthIn(max = 760.dp)) {
                            CreationResult(done, onPlan = ::confirmPlan, onMaterials = { onCreated(done.id); nav.push(Route.Material(done.id)) }, onMail = { showsMail = true }, onOpen = { onCreated(done.id) })
                        }
                    }
                } else if (current == null) {
                    Box(Modifier.formKeyboard(padding).fillMaxSize(), contentAlignment = Alignment.TopCenter) { page(Modifier.widthIn(max = 760.dp)) { Start() } }
                } else if (wide) {
                    Row(Modifier.formKeyboard(padding).fillMaxSize()) {
                        WizardSteps(current, { it in visited && it != NewBauakteStep.Finish && problem(it) == null }, Modifier.width(290.dp).fillMaxHeight()) { error = null; step = it }
                        Box(Modifier.fillMaxHeight().width(1.dp).background(tones.separator))
                        page(Modifier.weight(1f)) {
                            WizardQuestion(current.question, current.hint)
                            Row(horizontalArrangement = Arrangement.spacedBy(26.dp)) {
                                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(14.dp)) { Leading(current) }
                                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(14.dp)) { Trailing(current) }
                            }
                        }
                    }
                } else {
                    Box(Modifier.formKeyboard(padding).fillMaxSize(), contentAlignment = Alignment.TopCenter) {
                        page(Modifier.widthIn(max = 760.dp)) {
                            StepProgress(current)
                            WizardQuestion(current.question, current.hint)
                            StepContent(current)
                        }
                    }
                }
            }
        }
        if (confirmCancel) AlertDialog(onDismissRequest = { confirmCancel = false },
            title = { Text("Anlage abbrechen?") }, text = { Text("Die bisherigen Angaben gehen verloren.") },
            confirmButton = { TextButton(onClick = { confirmCancel = false; onDismiss() }) { Text("Eingaben verwerfen", color = tones.danger) } },
            dismissButton = { TextButton(onClick = { confirmCancel = false }) { Text("Weiter bearbeiten") } })
        when (source) {
            Source.Customer -> WizardPicker("Kunde wählen", "Name, Nummer oder Ort", "Keine Kunden gefunden.", { source = null }, { text -> contacts.filter { it.matches(text) }.take(100) }) { c ->
                RowItem(c.name, subtitle = c.subtitle, showChevron = true, onClick = { source = null; takeCustomer(c); step = NewBauakteStep.Site })
            }
            Source.Inquiry -> WizardPicker("Anfrage wählen", "Name, Ort oder Nummer", "Keine offenen Anfragen.", { source = null }, { Inquiry.sorted(openInquiries, it) }) { item ->
                InquiryRow(item) { take(item) }
            }
            Source.Site -> WizardPicker("Ähnliche Baustelle", "Nummer, Name oder Ort", "Es gibt keine passende Baustelle mit Angaben zum Aufbau.", { source = null },
                { text -> sites.filter { it.matches(text, null) && SiteSetup.copied(it.project).isNotEmpty() }.take(100) }) { site: Bauakte ->
                RowItem(listOfNotNull(site.number, site.title).joinToString(", "), subtitle = SiteSetup.buildUpText(site.project, lists) ?: site.addressLine ?: "Aufbau übernehmen", showChevron = true,
                    onClick = { source = null; values = SiteSetup.copied(site.project); step = NewBauakteStep.Site })
            }
            null -> Unit
        }
        val done = creation
        if (showsMail && done != null) CustomerMailSheet(done.id, null) { showsMail = false; creation = done.copy(mail = false) }
    }
    // Vollbild-Dialog: nicht durch Tippen daneben oder Wischen zu schließen.
    if (inDialog) Dialog(onDismissRequest = { cancel() },
        properties = DialogProperties(usePlatformDefaultWidth = false, dismissOnBackPress = false, dismissOnClickOutside = false, decorFitsSystemWindows = false)) { body() }
    else body()
}

// Bausteine

/** Beschriftung über einer Eingabe; rechts in Grün, woher der Wert stammt („aus dem Standort“). */
@Composable
internal fun WizardField(title: String, modifier: Modifier = Modifier, origin: String? = null, content: @Composable ColumnScope.() -> Unit) {
    Column(modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 2.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.weight(1f)) { FieldLabel { Text(title, maxLines = 1, overflow = androidx.compose.ui.text.style.TextOverflow.Ellipsis) } }
            if (origin != null) {
                Icon(Icons.Filled.Check, null, tint = tones.success, modifier = Modifier.size(14.dp))
                Text(origin, style = MaterialTheme.typography.labelMedium, color = tones.success, modifier = Modifier.padding(start = 3.dp))
            }
        }
        content()
    }
}

/** Einfaches Textfeld, wächst mit dem Text; mit [dictation] rechts das Mikrofon. */
@Composable
private fun TextInput(value: String, onChange: (String) -> Unit, prompt: String, tag: String, dictation: Boolean = false, lines: Int = 1) {
    OutlinedTextField(value, onChange, placeholder = { Text(prompt) }, minLines = lines, modifier = Modifier.fillMaxWidth().testTag(tag),
        keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences),
        trailingIcon = if (dictation) ({ DictationButton { spoken -> onChange(appendDictation(value, spoken)) } }) else null)
}

/** Auswahl aus einer Werteliste; mit [allowsOther] auch eine eigene Angabe. */
@Composable
internal fun WizardMenu(value: String?, options: List<Pair<String, String>>, allowsOther: Boolean, tag: String, onSelect: (String?) -> Unit) {
    var open by remember { mutableStateOf(false) }
    var other by remember { mutableStateOf<String?>(null) }
    Box {
        OutlinedTextField(options.firstOrNull { it.first == value }?.second ?: value.orEmpty(), {}, readOnly = true, singleLine = true, placeholder = { Text("Bitte wählen", maxLines = 1) },
            trailingIcon = { Icon(Icons.Filled.ExpandMore, null) }, modifier = Modifier.fillMaxWidth())
        Box(Modifier.matchParentSize().clickable(onClickLabel = "Auswählen") { open = true }.testTag(tag))
        DropdownMenu(open, { open = false }) {
            DropdownMenuItem(text = { Text("Keine Angabe") }, onClick = { open = false; onSelect(null) })
            options.forEach { (key, label) ->
                DropdownMenuItem(text = { Text(label, fontWeight = if (key == value) FontWeight.SemiBold else null) }, onClick = { open = false; onSelect(key) },
                    trailingIcon = if (key == value) ({ Icon(Icons.Filled.Check, "Gewählt") }) else null)
            }
            if (allowsOther) {
                RowDivider()
                DropdownMenuItem(text = { Text("Andere Angabe") }, onClick = { open = false; other = value.orEmpty() })
            }
        }
    }
    other?.let { text ->
        AlertDialog(onDismissRequest = { other = null }, title = { Text("Andere Angabe") },
            text = { OutlinedTextField(text, { other = it }, singleLine = true, modifier = Modifier.fillMaxWidth()) },
            confirmButton = { TextButton(onClick = { other = null; onSelect(text.trim().ifEmpty { null }) }) { Text("Übernehmen") } },
            dismissButton = { TextButton(onClick = { other = null }) { Text("Abbrechen") } })
    }
}

@Composable
private fun WizardQuestion(title: String, hint: String) {
    Column(Modifier.padding(horizontal = 2.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
        Text(title, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold)
        Secondary(hint)
    }
}

/** Hinweis auf farbiger Fläche. */
@Composable
internal fun WizardNote(text: String, background: Color, title: String? = null) {
    Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(CardRadius)).background(background).padding(horizontal = 15.dp, vertical = 11.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
        title?.let { Text(it, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold) }
        Text(text, style = MaterialTheme.typography.bodyMedium)
    }
}

/** „Weitere Angaben“: zugeklappt mit den Namen der Felder, offen, sobald dort etwas steht oder Pflicht ist. */
@Composable
private fun MoreFields(detail: String, isFilled: Boolean, content: @Composable ColumnScope.() -> Unit) {
    var open by remember { mutableStateOf(isFilled) }
    SectionCard {
        RowItem("Weitere Angaben", icon = Icons.Outlined.Tune, subtitle = detail, modifier = Modifier.testTag("moreFields"), onClick = { open = !open },
            trailing = { Icon(if (open) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, if (open) "Zuklappen" else "Aufklappen", tint = tones.textTertiary) })
    }
    if (open) Column(verticalArrangement = Arrangement.spacedBy(14.dp), content = content)
}

/** Fotos zu einem Feld: Vorschau (Antippen entfernt), am Ende die Kamera mit Auswahl Kamera oder Galerie. */
@Composable
private fun WizardPhotoStrip(photos: List<ByteArray>, onCamera: (() -> Unit)?, onPick: () -> Unit, onRemove: (Int) -> Unit) {
    val shape = RoundedCornerShape(12.dp)
    Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(9.dp)) {
        photos.forEachIndexed { index, bytes ->
            val bitmap = remember(bytes) { BitmapFactory.decodeByteArray(bytes, 0, bytes.size, BitmapFactory.Options().apply { inSampleSize = 4 })?.asImageBitmap() }
            var menu by remember(bytes) { mutableStateOf(false) }
            Box {
                if (bitmap != null) Image(bitmap, "Foto ${index + 1}", contentScale = ContentScale.Crop, modifier = Modifier.size(74.dp).clip(shape).clickable { menu = true })
                DropdownMenu(menu, { menu = false }) { DropdownMenuItem(text = { Text("Foto entfernen", color = tones.danger) }, onClick = { menu = false; onRemove(index) }) }
            }
        }
        if (photos.size < FormSchema.MAX_FIELD_PHOTOS) {
            var menu by remember { mutableStateOf(false) }
            Box(Modifier.size(74.dp).clip(shape).background(tones.infoSoft).clickable { if (onCamera == null) onPick() else menu = true }.testTag("fieldPhotosCamera"), contentAlignment = Alignment.Center) {
                Icon(Icons.Filled.PhotoCamera, "Foto hinzufügen", tint = MaterialTheme.colorScheme.primary)
                DropdownMenu(menu, { menu = false }) {
                    DropdownMenuItem(text = { Text("Foto aufnehmen") }, onClick = { menu = false; onCamera?.invoke() })
                    DropdownMenuItem(text = { Text("Aus der Galerie") }, onClick = { menu = false; onPick() })
                }
            }
        }
    }
}

/** Telefon: vier Balken mit der Bezeichnung des Schritts darunter. */
@Composable
private fun StepProgress(current: NewBauakteStep) {
    Row(Modifier.fillMaxWidth().testTag("newProgress"), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        NewBauakteStep.entries.forEach { item ->
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(5.dp)) {
                Box(Modifier.fillMaxWidth().height(5.dp).clip(RoundedCornerShape(3.dp)).background(if (item <= current) tones.brand else tones.fillStrong))
                BarFontScale { Text(item.title, style = MaterialTheme.typography.labelMedium, fontWeight = if (item == current) FontWeight.SemiBold else FontWeight.Normal,
                    color = if (item == current) MaterialTheme.colorScheme.primary else tones.textSecondary, maxLines = 1) }
            }
        }
    }
}

/** Tablet: Schritte links mit Stand; antippen springt dorthin. */
@Composable
private fun WizardSteps(current: NewBauakteStep, isDone: (NewBauakteStep) -> Boolean, modifier: Modifier, onSelect: (NewBauakteStep) -> Unit) {
    Column(modifier.background(tones.card).padding(horizontal = 14.dp, vertical = 18.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        NewBauakteStep.entries.forEach { item ->
            val selected = item == current
            val color = if (selected) Color.White else MaterialTheme.colorScheme.onSurface
            Row(Modifier.fillMaxWidth().heightIn(min = 60.dp).clip(RoundedCornerShape(12.dp)).background(if (selected) tones.brand else Color.Transparent)
                .clickable { onSelect(item) }.padding(horizontal = 16.dp).testTag("newStep-${item.name}"), verticalAlignment = Alignment.CenterVertically) {
                Icon(item.icon, null, tint = if (selected) Color.White else MaterialTheme.colorScheme.primary, modifier = Modifier.size(24.dp))
                Text(item.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, color = color, modifier = Modifier.weight(1f).padding(start = 12.dp))
                if (!selected) Text(if (isDone(item)) "fertig" else "offen", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
            }
        }
    }
}

/** Schalter mit Erklärung auf einer Karte. */
@Composable
private fun SwitchRow(title: String, detail: String, checked: Boolean, onChange: (Boolean) -> Unit) {
    SectionCard { RowItem(title, subtitle = detail, onClick = { onChange(!checked) }, trailing = { Switch(checked, onChange) }) }
}

@Composable
private fun Automation(icon: ImageVector, tone: Tone, title: String, detail: String, isOn: Boolean, isPossible: Boolean, onChange: (Boolean) -> Unit) {
    RowItem(title, icon = icon, iconTint = tone.ink, iconBackground = tone.soft, subtitle = detail, modifier = Modifier.testTag("automation-$title"),
        trailing = { Switch(isOn && isPossible, onChange, enabled = isPossible) })
}

@Composable
private fun InquiryRow(item: Inquiry, onClick: () -> Unit) {
    RowItem(item.title, subtitle = item.wish.ifEmpty { Inquiry.sourceLabel(item.source, item.formName) }, modifier = Modifier.testTag("newFromInquiry"), onClick = onClick,
        trailing = { TextChip("Übernehmen", Tone.Blue) })
}

/** Auswahlblatt mit Suche (Kunde, Anfrage, ähnliche Baustelle). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun <T> WizardPicker(title: String, prompt: String, empty: String, onDismiss: () -> Unit, find: (String) -> List<T>, row: @Composable (T) -> Unit) {
    var search by remember { mutableStateOf("") }
    val shown = find(search.trim())
    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxHeight().padding(horizontal = 16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(title, style = MaterialTheme.typography.headlineSmall, modifier = Modifier.weight(1f))
                TextButton(onClick = onDismiss) { Text("Abbrechen") }
            }
            SearchField(search, { search = it }, prompt)
            if (shown.isEmpty()) Secondary(empty)
            else androidx.compose.foundation.lazy.LazyColumn(contentPadding = PaddingValues(bottom = 32.dp)) {
                items(shown.size) { index -> CardSlot(index, shown.size) { row(shown[index]) } }
            }
        }
    }
}

/** Ergebnisseite nach dem Anlegen. */
@Composable
private fun CreationResult(creation: SiteCreation, onPlan: () -> Unit, onMaterials: () -> Unit, onMail: () -> Unit, onOpen: () -> Unit) {
    @Composable
    fun Section(title: String) = Text(title, style = SectionTitle, modifier = Modifier.padding(top = 4.dp, start = 2.dp))
    val done: @Composable () -> Unit = { TextChip("Erledigt", Tone.Green) }
    SectionCard(Modifier.testTag("siteCreated")) {
        RowItem("Baustelle ist angelegt", icon = Icons.Filled.Check, iconTint = Tone.Green.ink, iconBackground = Tone.Green.soft,
            subtitle = listOfNotNull(creation.number, creation.title).joinToString(", "))
    }
    Section("Automatisch erledigt")
    SectionCard {
        RowItem("Bauakte", icon = Icons.Outlined.Folder, iconTint = Tone.Blue.ink, iconBackground = Tone.Blue.soft, subtitle = creation.photoText, trailing = { done() })
        creation.chat?.let { chat ->
            RowDivider()
            RowItem("Chat der Baustelle", icon = Icons.Outlined.ChatBubbleOutline, iconTint = Tone.Blue.ink, iconBackground = Tone.Blue.soft, subtitle = when (chat) {
                Progress.Running -> "Wird eröffnet"
                is Progress.Done -> chat.text
                is Progress.Failed -> chat.text
            }, trailing = {
                when (chat) {
                    Progress.Running -> CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                    is Progress.Done -> done()
                    is Progress.Failed -> TextChip("Offen", Tone.Amber)
                }
            })
        }
    }
    if (creation.plan != null || creation.materials > 0 || creation.mail) {
        Section("Bitte kurz prüfen")
        val rows = buildList<@Composable () -> Unit> {
            creation.plan?.let { plan ->
                add {
                    val progress = plan.progress
                    RowItem("Einsatz am ${plan.day.dayOfMonth}. ${plan.day.month.getDisplayName(java.time.format.TextStyle.FULL, java.util.Locale.GERMANY)}", icon = Icons.Filled.CalendarMonth,
                        iconTint = Tone.Turquoise.ink, iconBackground = Tone.Turquoise.soft, modifier = Modifier.testTag("confirmSuggestedPlan"), subtitle = when (progress) {
                            is Progress.Done -> progress.text
                            is Progress.Failed -> progress.text
                            else -> "${plan.crew.name}, ${PlanTime.clock(PlanTime.suggestedStart(plan.crew))}"
                        }, onClick = if (progress == null || progress is Progress.Failed) onPlan else null, trailing = {
                            when (progress) {
                                null -> TextChip("Bestätigen", Tone.Blue)
                                Progress.Running -> CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                                is Progress.Done -> done()
                                is Progress.Failed -> TextChip("Erneut versuchen", Tone.Amber)
                            }
                        })
                }
            }
            if (creation.materials > 0) add {
                RowItem("Materialliste", icon = Icons.Outlined.Inventory2, iconTint = Tone.Amber.ink, iconBackground = Tone.Amber.soft, modifier = Modifier.testTag("reviewMaterials"),
                    subtitle = if (creation.materials == 1) "1 Position vorgeschlagen" else "${creation.materials} Positionen vorgeschlagen", onClick = onMaterials,
                    trailing = { TextChip("Ansehen", Tone.Blue) })
            }
            if (creation.mail) add {
                RowItem("E-Mail an den Kunden", icon = Icons.Outlined.Email, iconTint = Tone.Blue.ink, iconBackground = Tone.Blue.soft, subtitle = "Versand erst nach Ihrer Prüfung",
                    modifier = Modifier.testTag("reviewMail"), onClick = onMail, trailing = { TextChip("Ansehen", Tone.Blue) })
            }
        }
        SectionCard { rows.forEachIndexed { index, row -> if (index > 0) RowDivider(); row() } }
    }
    if (creation.missing.isNotEmpty()) {
        Section("Noch offen")
        val shape = RoundedCornerShape(CardRadius)
        Box(Modifier.border(1.dp, tones.hintBorder, shape)) { WizardNote("Kann später in der Bauakte ergänzt werden.", tones.hint, title = creation.missing.joinToString(", ")) }
    }
    Button(onClick = onOpen, modifier = Modifier.fillMaxWidth().heightIn(min = 50.dp).testTag("openCreatedBauakte")) { Text("Bauakte öffnen") }
}

/** Beispielangaben für Bildschirmfotos (erfundene Daten). */
private object NewBauakteDemo {
    fun values(): Map<String, JsonElement> {
        var wish = LocalDate.now().plusDays(10)
        while (wish.dayOfWeek.value >= 6) wish = wish.plusDays(1)
        return SiteDelivery.Rigid.set(mapOf(
            "totalArea" to JsonPrimitive(142.5), "screedType" to JsonPrimitive("ct"), "strengthClass" to JsonPrimitive("C25-F4"), "nominalThicknessMm" to JsonPrimitive(65),
            "insulation" to JsonPrimitive("EPS 035 DEO"), "insulationThicknessMm" to JsonPrimitive(40), "underfloorHeating" to JsonPrimitive(true), "heatingType" to JsonPrimitive("water"),
            "construction" to JsonPrimitive("heated"), "floors" to JsonPrimitive("EG, OG"), "waterOnSite" to JsonPrimitive(true), "powerOnSite" to JsonPrimitive(true),
            "mixingSite" to JsonPrimitive("Hofeinfahrt links, befestigt"), "desiredDate" to JsonPrimitive(wish.toString())))
    }
}

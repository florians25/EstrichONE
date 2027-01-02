package de.estrichone.android

import android.app.Application
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onLast
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.compose.ui.test.performScrollToKey
import androidx.compose.ui.test.onNodeWithTag
import androidx.test.core.app.ApplicationProvider
import com.github.takahirom.roborazzi.captureRoboImage
import de.estrichone.android.ui.Appearance
import de.estrichone.android.ui.AreaKind
import de.estrichone.android.ui.EstrichTheme
import de.estrichone.android.ui.InboxPreset
import de.estrichone.android.ui.MainScreen
import de.estrichone.android.ui.PortalScreen
import de.estrichone.android.ui.Nav
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import de.estrichone.android.ui.Root
import de.estrichone.android.ui.Route
import de.estrichone.android.ui.Tab
import de.estrichone.android.ui.WhatsNewContent
import de.estrichone.android.ui.planRequest
import de.estrichone.android.ui.weekPlan
import de.estrichone.core.AppDownload
import de.estrichone.core.AppReleaseNote
import de.estrichone.core.AppReleaseSection
import de.estrichone.core.AppUpdateCheck
import de.estrichone.core.UpdateState
import de.estrichone.core.UpdateStatus
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.ui.unit.dp
import de.estrichone.core.DemoChat
import de.estrichone.core.ApiDate
import de.estrichone.core.DemoData
import de.estrichone.core.Dates
import de.estrichone.core.timesheets
import de.estrichone.core.timesheet
import de.estrichone.core.bauakteLexware
import de.estrichone.core.DemoPortal
import de.estrichone.core.InboxNotification
import de.estrichone.core.NotificationFilter
import de.estrichone.core.NotificationGrouping
import de.estrichone.core.myVacation
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import org.robolectric.shadows.ShadowLooper

/** Anwendung ohne Hintergrundarbeit für Robolectric. */
class TestApp : Application()

/**
 * Screenshots im Demomodus (wie ios/scripts/screenshots.sh): JVM ohne Emulator (Robolectric, native Grafik), Telefon und
 * Tablet, hell und dunkel. Ablage: app/build/outputs/roborazzi/<gerät>-<bildschirm>-<hell|dunkel>.png
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
abstract class ScreenshotBase(private val device: String, private val appearance: Appearance) {
    @get:Rule
    val compose = createComposeRule()

    /** Modell der laufenden Szene (für [scene] mit `act`, das danach eine Meldung zeigt). */
    private var lastModel: AppModel? = null

    private val suffix get() = if (appearance == Appearance.Dark) "dunkel" else "hell"

    init {
        de.estrichone.android.ui.Live.polling = false
        // Heute: „Jetzt“ beim ersten Einsatz wie auf iOS (9:41).
        de.estrichone.android.ui.Live.fixedTime = java.time.LocalTime.of(9, 41)
    }

    private fun demo(): AppModel {
        val model = AppModel(ApplicationProvider.getApplicationContext())
        model.startDemo()
        // Robolectric pausiert den Main-Looper: beim Warten selbst abarbeiten (Abgleich mit dem Demoserver, Systemhinweise).
        val deadline = System.currentTimeMillis() + 60_000
        while (!(model.session.value?.service?.bauakten()?.isNotEmpty() == true && model.session.value?.notices?.value != null)) {
            ShadowLooper.idleMainLooper()
            Thread.sleep(50)
            check(System.currentTimeMillis() < deadline) { "Demomodus nicht bereit: ${model.session.value?.status?.value}" }
        }
        return model
    }

    private fun shot(name: String, act: (() -> Unit)? = null, content: @Composable () -> Unit) {
        // Wie auf einem Gerät mit Kamera: „Foto aufnehmen“ erscheint (Robolectric meldet sonst keine Kamera).
        org.robolectric.Shadows.shadowOf(ApplicationProvider.getApplicationContext<Application>().packageManager)
            .setSystemFeature(android.content.pm.PackageManager.FEATURE_CAMERA_ANY, true)
        compose.setContent { EstrichTheme(appearance) { content() } }
        compose.waitForIdle()
        if (act != null) {
            // Erst laden lassen, dann bedienen (z. B. ein Dokument öffnen).
            repeat(4) {
                Thread.sleep(200)
                ShadowLooper.idleMainLooper()
                compose.mainClock.advanceTimeBy(500)
                compose.waitForIdle()
            }
            act()
            compose.waitForIdle()
        }
        // Vorschaubilder und Abrufe laufen im Hintergrund.
        repeat(8) {
            Thread.sleep(200)
            ShadowLooper.idleMainLooper()
            compose.mainClock.advanceTimeBy(500)
            compose.waitForIdle()
        }
        // Der Sperrbildschirm liegt in einem eigenen Fenster über der App: das oberste Fenster aufnehmen.
        compose.onAllNodes(androidx.compose.ui.test.isRoot()).onLast().captureRoboImage("build/outputs/roborazzi/$device-$name-$suffix.png")
    }

    /** Abschnitt der Bauakte zeigen; in zwei Spalten (Tablet) stehen alle Abschnitte gemeinsam unter „board“. */
    private fun showSection(key: String) {
        val list = compose.onNodeWithTag("bauakteDetailList")
        try { list.performScrollToKey(key) } catch (_: IllegalArgumentException) { list.performScrollToKey("board") }
    }

    private fun main(name: String, tab: Tab, routes: List<Route> = emptyList()) = scene(name, tab, {}) { routes }

    private fun main(name: String, tab: Tab, routes: (Session) -> List<Route>) = scene(name, tab, {}, routes = routes)

    /** Hauptansicht mit vorbereitetem Modell (z. B. Zustand des App-Updates), [act] bedient sie vor der Aufnahme. */
    private fun scene(name: String, tab: Tab, prepare: (AppModel) -> Unit, act: (() -> Unit)? = null, routes: (Session) -> List<Route>) {
        val model = demo()
        lastModel = model
        prepare(model)
        val session = model.session.value!!
        val stack = routes(session)
        shot(name, act) {
            val nav = remember { Nav(tab).also { it.set(tab, stack) } }
            MainScreen(model, session, nav)
        }
    }

    @Test
    fun anmeldung() {
        val model = AppModel(ApplicationProvider.getApplicationContext())
        model.showStage(Stage.SignIn("EstrichONE Musterbetrieb", null, firstDevice = true, isPool = false))
        shot("anmeldung") { Root(model) }
    }

    @Test
    fun anmeldungCode() {
        val model = AppModel(ApplicationProvider.getApplicationContext())
        model.showStage(Stage.TwoFactor("EstrichONE Musterbetrieb", "m.huber", "", null, de.estrichone.core.DeviceKind.Personal))
        shot("anmeldung-code") { Root(model) }
    }

    /** Anmeldefehler oben als Banner: falsches Passwort, gesperrt, Server nicht erreichbar, Zertifikat. */
    private fun signInError(name: String, error: de.estrichone.core.ApiException) {
        val model = AppModel(ApplicationProvider.getApplicationContext())
        model.showStage(Stage.SignIn("EstrichONE Musterbetrieb", "m.huber", firstDevice = false, isPool = false))
        model.showError(error)
        shot(name) { Root(model) }
    }

    @Test
    fun anmeldungFehler() = signInError("anmeldung-fehler",
        de.estrichone.core.ApiException(401, "INVALID_CREDENTIALS", "Anmeldename oder Passwort ist nicht korrekt."))

    @Test
    fun anmeldungGesperrt() = signInError("anmeldung-gesperrt",
        de.estrichone.core.ApiException(429, "LOGIN_LOCKED", "Die Anmeldung ist vorübergehend gesperrt. Bitte später erneut versuchen."))

    @Test
    fun anmeldungOffline() = signInError("anmeldung-offline",
        de.estrichone.core.ApiException(0, "NETWORK", "Der Server ist nicht erreichbar. Bitte Netzwerk und Serveradresse prüfen."))

    @Test
    fun anmeldungZertifikat() = signInError("anmeldung-zertifikat",
        de.estrichone.core.ApiException(0, de.estrichone.core.Feedback.CERTIFICATE_CODE,
            "Das Sicherheitszertifikat des Servers ist ungültig. Die Verbindung wurde aus Sicherheitsgründen abgebrochen."))

    /** Meldung der Hauptansicht oben unter der Navigationsleiste (statt Snackbar unten). */
    @Test
    fun meldungOben() = scene("meldung-oben", Tab.Bauakten, { it.error("Nicht gespeichert: keine Verbindung zum Server.") {} }) {
        listOf(Route.Bauakte(DemoData.EFH))
    }

    /** Kurzmeldung nach dem Freigeben als Kapsel über der Disposition (blendet sonst nach wenigen Sekunden aus). */
    @Test
    fun meldungErfolg() {
        de.estrichone.android.ui.Live.holdsMessages = true
        try {
            scene("meldung-erfolg", Tab.More, {}, act = { lastModel?.message("Plan freigegeben") }) { listOf(Route.Dispatch()) }
        } finally {
            de.estrichone.android.ui.Live.holdsMessages = false
        }
    }

    @Test
    fun willkommen() {
        val model = AppModel(ApplicationProvider.getApplicationContext())
        model.showStage(Stage.Welcome)
        shot("willkommen") { Root(model) }
    }

    /** Subunternehmerportal (Portalkonto): freigegebene Baustellen und eine Baustelle (Demodaten des Portals). */
    @Test
    fun portal() {
        val model = demo()
        val session = model.session.value!!
        shot("portal") { PortalScreen(model, session) }
    }

    @Test
    fun portalBaustelle() {
        val model = demo()
        val session = model.session.value!!
        shot("portal-baustelle") { PortalScreen(model, session, initialSite = DemoPortal.SITE) }
    }

    @Test
    fun portalDokumente() {
        val model = demo()
        val session = model.session.value!!
        shot("portal-dokumente") { PortalScreen(model, session, initialSite = DemoPortal.SITE, initialTab = de.estrichone.android.ui.PortalTab.Documents) }
    }

    @Test
    fun portalTermine() {
        val model = demo()
        val session = model.session.value!!
        shot("portal-termine") { PortalScreen(model, session, initialSite = DemoPortal.SITE, initialTab = de.estrichone.android.ui.PortalTab.Appointments) }
    }

    @Test
    fun portalNachrichten() {
        val model = demo()
        val session = model.session.value!!
        shot("portal-nachrichten") { PortalScreen(model, session, initialSite = DemoPortal.SITE, initialTab = de.estrichone.android.ui.PortalTab.Messages) }
    }

    @Test
    fun heute() = main("heute", Tab.Today)

    /** Heute: nur die Einsätze (laufender aufgeklappt, nächster kompakt), ohne die Hinweise darüber. */
    @Test
    fun heuteEinsatz() {
        val model = demo()
        val session = model.session.value!!
        val today = java.time.LocalDate.now(de.estrichone.core.Dates.zone).toString()
        val jobs = kotlinx.coroutines.runBlocking { session.weekPlan() }?.assignments.orEmpty().filter { it.day == today }
            .sortedBy { it.startTime ?: "99" }
        shot("heute-einsatz") {
            val nav = remember { Nav(Tab.Today) }
            androidx.compose.runtime.CompositionLocalProvider(
                de.estrichone.android.ui.LocalNav provides nav, de.estrichone.android.ui.LocalSession provides session,
                de.estrichone.android.ui.LocalModel provides model,
            ) {
                androidx.compose.foundation.layout.Column(
                    androidx.compose.ui.Modifier.fillMaxSize().background(de.estrichone.android.ui.tones.canvas)
                        .padding(16.dp),
                    verticalArrangement = androidx.compose.foundation.layout.Arrangement.spacedBy(12.dp),
                ) {
                    jobs.forEachIndexed { index, job ->
                        val phase = de.estrichone.core.TodayGlance.phase(job.startTime, job.endTime, de.estrichone.android.ui.Live.clock())
                        de.estrichone.android.ui.TodayJobCard(job, session, phase, expanded = index == 0)
                    }
                }
            }
        }
    }

    /** Update-Ablauf: Ankündigung mit Countdown, Wartungsbildschirm im Update und im Abschluss (wie Web und iOS). */
    private fun updateScene(name: String, phase: String, seconds: Long, offline: Boolean = false) =
        scene(name, Tab.Today, { model ->
            val now = java.time.Instant.now()
            model.session.value!!.previewUpdate(de.estrichone.core.UpdateMaintenance(
                "demo-update", phase, "1.0.15", "1.0.16", now.minusSeconds(90).toString(), now.minusSeconds(60 - seconds).toString(),
                now.plusSeconds(seconds).toString(),
            ), offline)
        }) { emptyList() }

    /** Wartung: gesperrt bzw. mit ausgeschaltetem „Apps sperren“ weiter nutzbar (Hinweis auf „Heute“). */
    private fun maintenanceScene(name: String, locks: Boolean, tab: Tab = Tab.Today) =
        scene(name, tab, { model ->
            val session = model.session.value!!
            session.demo!!.maintenanceLocksApps = locks
            session.demo.maintenance = true
            session.synchronizeNow()
        }) { emptyList() }

    @Test
    fun wartungGesperrt() = maintenanceScene("wartung-gesperrt", true)

    @Test
    fun wartungOffen() = maintenanceScene("wartung-offen", false)

    @Test
    fun wartungOffenBaustellen() = maintenanceScene("wartung-offen-baustellen", false, Tab.Bauakten)

    @Test
    fun updateAnkuendigung() = updateScene("update-1-ankuendigung", "announce", 47)

    @Test
    fun updateLaeuft() = updateScene("update-2-update", "update", 38, offline = true)

    @Test
    fun updateAbschluss() = updateScene("update-3-abschluss", "finish", 52)

    @Test
    fun baustellen() = main("baustellen", Tab.Bauakten)

    @Test
    fun bauakte() = main("bauakte", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH)))

    /** „Bearbeiten“: alle Angaben der Bauakte auf einer Seite, auf dem Tablet mit Registern links. */
    @Test
    fun bauakteBearbeiten() = main("bauakte-bearbeiten", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Basics(DemoData.EFH, "object", all = true)))

    /** Startseite mit Kacheln, auf Telefon und Tablet. */
    @Test
    fun startKacheln() {
        main("start-kacheln", Tab.Start)
    }

    /** Tablet: Tagesberichte der Bauakte als Liste mit Spalten, der neueste Bericht aufgeklappt. */
    @Test
    fun tagesberichteListe() {
        org.junit.Assume.assumeTrue(device == "tablet")
        de.estrichone.android.ui.TabletStart.expandNewestReport = true
        try {
            main("tagesberichte-liste", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Area(DemoData.EFH, AreaKind.Diary)))
        } finally {
            de.estrichone.android.ui.TabletStart.expandNewestReport = false
        }
    }

    /** Baustellenbedingungen der Bauakte: Bezeichnung über Wert, lange Hinweise linksbündig umbrochen. */
    @Test
    fun bauakteBedingungen() = scene("bauakte-bedingungen", Tab.Bauakten, {}, act = {
        showSection("conditions")
    }) { listOf(Route.Bauakte(DemoData.EFH)) }

    /** Nächster Termin für Planer: Einplanen, Mitarbeiter und Verschieben gleich breit, Beschriftung einzeilig. */
    @Test
    fun bauakteTermin() = scene("bauakte-termin", Tab.Bauakten, {}, act = {
        showSection("next")
    }) { listOf(Route.Bauakte(DemoData.EFH)) }

    /** Wie [bauakteTermin] mit sehr großer Schrift: Aktionen untereinander über die ganze Breite. */
    @Test
    fun bauakteTerminGross() {
        val model = demo()
        val session = model.session.value!!
        shot("bauakte-termin-gross", act = { showSection("next") }) {
            val nav = remember { Nav(Tab.Bauakten).also { it.set(Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH))) } }
            val density = androidx.compose.ui.platform.LocalDensity.current
            androidx.compose.runtime.CompositionLocalProvider(
                androidx.compose.ui.platform.LocalDensity provides androidx.compose.ui.unit.Density(density.density, 2f),
            ) { MainScreen(model, session, nav) }
        }
    }

    /** „Heute“ mit sehr großer Schrift: Begrüßung ungekürzt, Wetter darunter, Kacheln untereinander. */
    @Test
    fun heuteGross() {
        val model = demo()
        val session = model.session.value!!
        shot("heute-gross") {
            val nav = remember { Nav(Tab.Today) }
            val density = androidx.compose.ui.platform.LocalDensity.current
            androidx.compose.runtime.CompositionLocalProvider(
                androidx.compose.ui.platform.LocalDensity provides androidx.compose.ui.unit.Density(density.density, 2f),
            ) { MainScreen(model, session, nav) }
        }
    }

    @Test
    fun fotos() = main("fotos", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Area(DemoData.EFH, AreaKind.Photos)))

    /** Ausgelagerte Akte (Kindergarten, abgeschlossen): Vorschaubilder wie gewohnt, mit Archiv-Symbol. */
    @Test
    fun archivFotos() = main("archiv-fotos", Tab.Bauakten, listOf(Route.Bauakte(DemoData.KITA), Route.Area(DemoData.KITA, AreaKind.Photos)))

    private fun archiveDocument(name: String, down: Boolean) = scene(name, Tab.Bauakten, { model ->
        val demo = model.session.value!!.demo!!
        demo.archiveDown = down
        // Beim Öffnen: Ladeanzeige bleibt für die Aufnahme stehen; bei ausgefallenem Archivserver kommt die Meldung gleich.
        demo.archiveDelayMillis = if (down) 50 else 20_000
    }, act = {
        compose.onNodeWithTag("document-Abnahme: abgenommen").performClick()
    }) { listOf(Route.Bauakte(DemoData.KITA), Route.Area(DemoData.KITA, AreaKind.Documents)) }

    /** Archiviertes Dokument öffnen: „Wird aus dem Archiv geladen …“. */
    @Test
    fun archivOeffnen() = archiveDocument("archiv-oeffnen", down = false)

    /** Archivserver nicht erreichbar: verständliche Meldung oben mit „Erneut versuchen“. */
    @Test
    fun archivFehler() = archiveDocument("archiv-fehler", down = true)

    @Test
    fun kamera() = main("kamera", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Camera(DemoData.EFH)))

    @Test
    fun foto() = main("foto", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Photo(DemoData.photos.first().id)))

    @Test
    fun erstbegehungOffen() = main("erstbegehung-offen", Tab.Bauakten, listOf(Route.Bauakte(DemoData.ISARPARK)))

    @Test
    fun erstbegehungEntfaellt() = main("erstbegehung-entfaellt", Tab.Bauakten,
        listOf(Route.Bauakte(DemoData.PRAXIS), Route.Area(DemoData.PRAXIS, AreaKind.InitialInspection)))

    @Test
    fun raeume() = main("raeume", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Area(DemoData.EFH, AreaKind.Rooms)))

    @Test
    fun chat() = main("chat", Tab.Chat, listOf(Route.Chat(DemoChat.SITE)))

    @Test
    fun chatliste() = main("chatliste", Tab.Chat)

    /** Bauakte: Knopf „Erfassen“ öffnet das Erfassen-Blatt dieser Baustelle (unten gibt es kein „Erfassen“ mehr). */
    @Test
    fun bauakteErfassen() {
        val model = demo()
        val session = model.session.value!!
        shot("bauakte-erfassen") {
            val nav = remember { Nav(Tab.Bauakten).also { it.set(Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH))); it.captureOpenFor = DemoData.EFH } }
            MainScreen(model, session, nav)
        }
    }

    /** Demomodus mit geladenen Modulen (Lexware Office ist dort eingeschaltet). */
    private fun lexwareDemo(): Pair<AppModel, de.estrichone.android.Session> {
        val model = demo()
        val session = model.session.value!!
        session.refreshSettings()
        val deadline = System.currentTimeMillis() + 20_000
        while (!(session.modules.value.lexwareOn && "invoices.read" in session.permissions.value) && System.currentTimeMillis() < deadline) {
            ShadowLooper.idleMainLooper()
            Thread.sleep(50)
        }
        return model to session
    }

    private fun lexwareShot(name: String, content: @Composable (AppModel, de.estrichone.android.Session) -> Unit) {
        val (model, session) = lexwareDemo()
        shot(name) {
            androidx.compose.runtime.CompositionLocalProvider(de.estrichone.android.ui.LocalModel provides model,
                de.estrichone.android.ui.LocalSession provides session) {
                androidx.compose.foundation.layout.Column(androidx.compose.ui.Modifier.fillMaxSize().background(de.estrichone.android.ui.tones.canvas)
                    .padding(horizontal = 16.dp, vertical = 24.dp), verticalArrangement = androidx.compose.foundation.layout.Arrangement.spacedBy(12.dp)) {
                    content(model, session)
                }
            }
        }
    }

    /** Lexware Office in der Bauakte: Kontakt, Abgleichstand und zugeordnete Belege (nur lesend). */
    @Test
    fun bauakteLexware() = lexwareShot("bauakte-lexware") { _, session ->
        de.estrichone.android.ui.LexwareSection(session, session.service.bauakte(DemoData.EFH)!!)
    }

    /** Lexware Office mit dem Recht „Belege zuordnen“: „Beleg zuordnen“ und „Lösen“ je Beleg. */
    @Test
    fun bauakteLexwareZuordnen() = lexwareShot("bauakte-lexware-zuordnen") { _, session ->
        var data by remember { androidx.compose.runtime.mutableStateOf<de.estrichone.core.BauakteLexware?>(null) }
        androidx.compose.runtime.LaunchedEffect(Unit) {
            data = runCatching { session.api.bauakteLexware(DemoData.EFH) }.getOrNull()?.copy(canAssign = true)
        }
        data?.let { de.estrichone.android.ui.LexwareSection(session, session.service.bauakte(DemoData.EFH)!!, it, loadSelf = false) }
    }

    /** Per E-Mail senden: Empfänger aus der Bauakte, Vorlage, Anhänge (Bauakte-PDF vorgewählt), Kopie an mich. */
    @Test
    fun bauakteEmail() = lexwareShot("bauakte-email") { _, _ ->
        de.estrichone.android.ui.CustomerMailContent(DemoData.EFH, "report:bauakte", onDone = {},
            modifier = androidx.compose.ui.Modifier.verticalScroll(rememberScrollState()))
    }

    /** Beleg zuordnen: Vorschläge mit Grund (Adresse, Kunde, Bauvorhaben), darunter weitere Belege des Kunden. */
    @Test
    fun lexwareVorschlaege() = lexwareShot("lexware-vorschlaege") { _, session ->
        androidx.compose.material3.Text("Beleg zuordnen", style = androidx.compose.material3.MaterialTheme.typography.headlineSmall)
        de.estrichone.android.ui.LexwareAssignContent(session, DemoData.EFH) {}
    }

    /** Neuer Kunde: Warnung, wenn es den Kunden in Lexware Office schon gibt. */
    @Test
    fun kundeLexwareWarnung() = lexwareShot("kunde-lexware-warnung") { _, session ->
        androidx.compose.material3.Text("Neuer Kunde: Huber Wohnbau", style = androidx.compose.material3.MaterialTheme.typography.titleMedium)
        de.estrichone.android.ui.LexwareCustomerCheck(session, remember { de.estrichone.android.ui.LexwareCheckState() }, "Huber Wohnbau", true, "",
            "83022", "Rosenheim", "", onImported = { _, _ -> })
    }

    /** Kundenkarte mit Lexware Office (Familie Schneider): Verknüpfung, Abgleich mit offener Abweichung, Belege des Kontakts. */
    @Test
    fun kundeLexware() {
        val (model, session) = lexwareDemo()
        shot("kunde-lexware") {
            val nav = remember { Nav(Tab.Customers).also { it.set(Tab.Customers, listOf(Route.Customer(LEXWARE_CUSTOMER))) } }
            MainScreen(model, session, nav)
        }
    }

    /** Lexware Office am Kunden als Block: alle Angaben in einem Bild (Verknüpfung, Abweichungen, Belege mit Summen). */
    @Test
    fun kundeLexwareBlock() = lexwareShot("kunde-lexware-block") { _, session ->
        androidx.compose.foundation.layout.Column(androidx.compose.ui.Modifier.verticalScroll(rememberScrollState())) {
            de.estrichone.android.ui.CustomerLexwareBlock(session, LEXWARE_CUSTOMER)
        }
    }

    /** Bauakte für Planer: „Einplanen“ öffnet das kompakte Blatt mit Tag, Kolonne (mit Auslastung), Tätigkeit und Uhrzeit. */
    @Test
    fun bauakteEinplanen() {
        val model = demo()
        val session = model.session.value!!
        shot("bauakte-einplanen") {
            val nav = remember {
                Nav(Tab.Bauakten).also {
                    it.set(Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH)))
                    it.planRequest = session.service.bauakte(DemoData.EFH)!!.planRequest()
                }
            }
            MainScreen(model, session, nav)
        }
    }

    // Baustelle und Kunde vor Ort: Übertragungsstand, Serienfotos, geführte Abnahme, Kundenansicht, Entwürfe, Ankunft.

    /** Ein Foto, das der Server abgelehnt hat, und zwei, die noch warten (der Abgleich der Sitzung ist dafür angehalten). */
    private fun transfer(model: AppModel) {
        val session = model.session.value!!
        val failed = session.service.addFile(DemoData.EFH, "photo", byteArrayOf(1), "Foto.jpg", "image/jpeg", caption = "Nachher, Bad EG")
        session.service.addFile(DemoData.EFH, "photo", byteArrayOf(2), "Foto.jpg", "image/jpeg", caption = "Nachher, Wohnen EG")
        session.service.addFile(DemoData.EFH, "photo", byteArrayOf(3), "Foto.jpg", "image/jpeg", caption = "Nachher, Flur EG")
        session.store.updateUpload(failed, de.estrichone.core.UploadState.Failed, 0, "FILE_TOO_LARGE")
        session.close()
    }

    @Test
    fun uebertragungHeute() = scene("uebertragung-heute", Tab.Today, ::transfer) { emptyList() }

    @Test
    fun uebertragungSynchronisation() = scene("uebertragung-synchronisation", Tab.Today, ::transfer) { listOf(Route.Sync) }

    @Test
    fun kameraSerie() = scene("kamera-serie", Tab.Bauakten, { model ->
        val backend = model.session.value!!.store.backend
        val today = java.time.LocalDate.now(de.estrichone.core.Dates.zone)
        backend.setMeta("photo_series:${DemoData.EFH}", "$today|${de.estrichone.core.PhotoSeries(de.estrichone.core.PhotoKind.After, "Bad EG").encode()}")
    }) { listOf(Route.Bauakte(DemoData.EFH), Route.Camera(DemoData.EFH)) }

    /** Schnellauswahl Geschoss und Raum (Kamera, Messung, Mangel) und Mehrfachauswahl „Geschosse“ der Basisdaten. */
    private fun floorShot(name: String, content: @Composable (de.estrichone.android.Session) -> Unit) {
        val model = demo()
        val session = model.session.value!!
        shot(name) {
            val nav = remember { Nav(Tab.Bauakten) }
            androidx.compose.runtime.CompositionLocalProvider(
                de.estrichone.android.ui.LocalNav provides nav, de.estrichone.android.ui.LocalSession provides session,
                de.estrichone.android.ui.LocalModel provides model,
            ) {
                androidx.compose.foundation.layout.Column(
                    androidx.compose.ui.Modifier.fillMaxSize().background(de.estrichone.android.ui.tones.canvas).padding(20.dp),
                    verticalArrangement = androidx.compose.foundation.layout.Arrangement.spacedBy(12.dp),
                ) { content(session) }
            }
        }
    }

    @Test
    fun geschossRaum() = floorShot("geschoss-raum") {
        val context = de.estrichone.android.ui.rememberFloorContext(DemoData.EFH)
        var floor by androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf<String?>("OG") }
        var room by androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf<String?>("Bad") }
        androidx.compose.material3.Text("Raum oder Bereich", style = androidx.compose.material3.MaterialTheme.typography.headlineSmall)
        de.estrichone.android.ui.FloorRoomPicker(context, floor, room, { f, r -> floor = f; room = r })
        androidx.compose.material3.Text("Ergibt: ${de.estrichone.core.Floors.location(floor, room)}")
    }

    @Test
    fun geschossBasisdaten() = floorShot("geschoss-basisdaten") {
        var floors by androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf<String?>("KG, EG, OG") }
        var floor by androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf<String?>("EG") }
        de.estrichone.android.ui.FloorMultiChips("Geschosse", floors) { floors = it }
        androidx.compose.material3.Text("Neuer Raum: Geschoss", style = androidx.compose.material3.MaterialTheme.typography.titleSmall)
        de.estrichone.android.ui.FloorChips(de.estrichone.core.Floors.choices(floors, emptyList<String?>()), floor, { floor = it })
    }

    /** Neue Bauakte als geführter Ablauf (Vollbild), Schritte mit erfundenen Beispielangaben. */
    private fun newBauakte(name: String, step: de.estrichone.android.ui.NewBauakteStep?, created: Boolean = false) {
        de.estrichone.android.ui.NewBauaktePreset.step = step
        de.estrichone.android.ui.NewBauaktePreset.created = created
        try {
            val model = demo()
            val session = model.session.value!!
            shot(name) {
                val nav = remember { Nav(Tab.Bauakten) }
                androidx.compose.runtime.CompositionLocalProvider(
                    de.estrichone.android.ui.LocalNav provides nav, de.estrichone.android.ui.LocalSession provides session,
                    de.estrichone.android.ui.LocalModel provides model,
                ) { de.estrichone.android.ui.NewBauakteSheet(onDismiss = {}, inDialog = false) {} }
            }
        } finally {
            de.estrichone.android.ui.NewBauaktePreset.step = null
            de.estrichone.android.ui.NewBauaktePreset.created = false
        }
    }

    @Test
    fun neueBauakteStart() = newBauakte("neue-bauakte-0-start", null)

    @Test
    fun neueBauakteBaustelle() = newBauakte("neue-bauakte-1-baustelle", de.estrichone.android.ui.NewBauakteStep.Site)

    @Test
    fun neueBauakteAufbau() = newBauakte("neue-bauakte-2-aufbau", de.estrichone.android.ui.NewBauakteStep.BuildUp)

    @Test
    fun neueBauakteVorOrt() = newBauakte("neue-bauakte-3-vor-ort", de.estrichone.android.ui.NewBauakteStep.OnSite)

    @Test
    fun neueBauakteAbschluss() = newBauakte("neue-bauakte-4-abschluss", de.estrichone.android.ui.NewBauakteStep.Finish)

    @Test
    fun neueBauakteFertig() = newBauakte("neue-bauakte-5-fertig", de.estrichone.android.ui.NewBauakteStep.Finish, created = true)

    /** Nur einen Abschnitt der Bauakte bearbeiten (Blatt über „Bearbeiten“), Inhalt ohne Blatt aufgenommen. */
    private fun sectionEditor(name: String, section: de.estrichone.android.ui.BauakteSection) {
        de.estrichone.android.ui.SectionPreset.demo = true
        try {
            val model = demo()
            val session = model.session.value!!
            shot(name) {
                val nav = remember { Nav(Tab.Bauakten) }
                androidx.compose.runtime.CompositionLocalProvider(
                    de.estrichone.android.ui.LocalNav provides nav, de.estrichone.android.ui.LocalSession provides session,
                    de.estrichone.android.ui.LocalModel provides model,
                ) {
                    androidx.compose.material3.Surface(androidx.compose.ui.Modifier.fillMaxSize(), color = de.estrichone.android.ui.tones.canvas) {
                        de.estrichone.android.ui.SectionEditor(DemoData.EFH, section, onCancel = {}, onDone = {})
                    }
                }
            }
        } finally {
            de.estrichone.android.ui.SectionPreset.demo = false
        }
    }

    /** Blatt „Baustellenadresse“ bzw. „Anschrift bearbeiten“ (Inhalt ohne Blatt aufgenommen). */
    private fun addressEditor(name: String, customer: Boolean) {
        val model = demo()
        val session = model.session.value!!
        shot(name) {
            val nav = remember { Nav(if (customer) Tab.Customers else Tab.Bauakten) }
            androidx.compose.runtime.CompositionLocalProvider(
                de.estrichone.android.ui.LocalNav provides nav, de.estrichone.android.ui.LocalSession provides session,
                de.estrichone.android.ui.LocalModel provides model,
            ) {
                androidx.compose.material3.Surface(androidx.compose.ui.Modifier.fillMaxSize(), color = de.estrichone.android.ui.tones.canvas) {
                    if (customer) {
                        val c = session.service.contact(LEXWARE_CUSTOMER)!!
                        de.estrichone.android.ui.AddressEditor("Anschrift bearbeiten", "Anschrift",
                            de.estrichone.android.ui.AddressInput(c.street.orEmpty(), c.postalCode.orEmpty(), c.city.orEmpty()),
                            de.estrichone.android.ui.CUSTOMER_ADDRESS_FOOTER, "customerAddressEditor", onCancel = {}, onSave = {})
                    } else {
                        val b = session.service.bauakte(DemoData.EFH)!!
                        de.estrichone.android.ui.AddressEditor("Baustellenadresse", "Adresse der Baustelle",
                            de.estrichone.android.ui.AddressInput(b.street.orEmpty(), b.postalCode.orEmpty(), b.city.orEmpty()),
                            de.estrichone.android.ui.siteAddressFooter(b), "siteAddressEditor", onCancel = {}, onSave = {})
                    }
                }
            }
        }
    }

    @Test
    fun abschnittAdresse() = addressEditor("abschnitt-adresse", customer = false)

    @Test
    fun kundenkarteAdresse() = addressEditor("kundenkarte-adresse", customer = true)

    @Test
    fun abschnittBemerkungen() = sectionEditor("abschnitt-bemerkungen", de.estrichone.android.ui.BauakteSection.Remarks)

    @Test
    fun abschnittBedingungen() = sectionEditor("abschnitt-bedingungen", de.estrichone.android.ui.BauakteSection.Conditions)

    /** Basisdaten erfassen, Schritt Baustellenbedingungen: Kacheln, Ja/Nein, Ort nur bei „ja“, Fotos zum Mischplatz mit Kamera. */
    @Test
    fun basisdatenBedingungen() {
        de.estrichone.android.ui.BasicsPreset.demo = true
        try {
            main("basisdaten-bedingungen", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Basics(DemoData.EFH, "conditions")))
        } finally {
            de.estrichone.android.ui.BasicsPreset.demo = false
        }
    }

    /** Basisdaten erfassen, Schritt Objekt und Estrich: Fortschritt, Kacheln für die Estrichart, Plus und Minus für Zahlen. */
    @Test
    fun basisdatenObjekt() = main("basisdaten-objekt", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Basics(DemoData.EFH, "object")))

    /** Basisdaten erfassen, Art der Fußbodenheizung: lange Werte als Zeilen untereinander, nichts abgeschnitten. */
    @Test
    fun basisdatenHeizung() = scene("basisdaten-heizung", Tab.Bauakten, {}, act = {
        // Aufklappen, wählen und zum Bild noch einmal aufklappen.
        compose.onNodeWithTag("basicsList-heatingType
heatingType").performScrollTo().performClick()
        compose.waitForIdle()
        compose.onNodeWithTag("basicsOption-thinLayer").performScrollTo().performClick()
        compose.waitForIdle()
        compose.onNodeWithTag("basicsList-heatingType
heatingType").performScrollTo().performClick()
    }) { listOf(Route.Bauakte(DemoData.EFH), Route.Basics(DemoData.EFH, "object")) }

    /** Basisdaten erfassen, Schritt Beteiligte. */
    @Test
    fun basisdatenBeteiligte() = main("basisdaten-beteiligte", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Basics(DemoData.EFH, "parties")))

    private fun acceptance(name: String, step: Int) {
        de.estrichone.android.ui.FieldPreset.acceptanceStep = step
        try {
            main(name, Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Acceptance(DemoData.EFH, null)))
        } finally {
            de.estrichone.android.ui.FieldPreset.acceptanceStep = null
        }
    }

    @Test
    fun abnahmeSchritt1() = acceptance("abnahme-1-leistung", 0)

    @Test
    fun abnahmeSchritt2() = acceptance("abnahme-2-unterschriften", 1)

    @Test
    fun abnahmeSchritt3() = acceptance("abnahme-3-zusammenfassung", 2)

    @Test
    fun abnahmeProtokoll() = main("abnahme-protokoll", Tab.Bauakten, listOf(Route.Bauakte(DemoData.KITA), Route.Acceptance(DemoData.KITA, DemoData.ACCEPTANCE)))

    @Test
    fun erstbegehungNeu() = main("erstbegehung-neu", Tab.Bauakten, listOf(Route.Bauakte(DemoData.ISARPARK), Route.Inspection(DemoData.ISARPARK, null)))

    private fun customerView(name: String, view: de.estrichone.android.ui.CustomerView) {
        val model = demo()
        val session = model.session.value!!
        shot(name) {
            val nav = remember { Nav(Tab.Bauakten).also { it.set(Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH))); it.customerView = view } }
            MainScreen(model, session, nav)
        }
    }

    @Test
    fun kundenansichtUnterschrift() = customerView("kundenansicht-unterschrift", de.estrichone.android.ui.CustomerView.Signature("Abnahmeprotokoll", listOf(
        "Bauvorhaben" to "Neubau EFH Schneider\nAm Sonnenhang 12, 84028 Landshut", "Datum" to "Heute", "Ergebnis" to "Abgenommen",
        "Umfang der Leistung" to "Zementestrich CT-C25-F4, 65 mm, 142,5 m² auf Fußbodenheizung"), "Familie Schneider") { _, _ -> })

    @Test
    fun kundenansichtFotos() = customerView("kundenansicht-fotos", de.estrichone.android.ui.CustomerView.Photos(DemoData.EFH))

    /** Entwurf des Tagesberichts nach einem Abbruch: beim Öffnen wieder da. */
    @Test
    fun tagebuchEntwurf() = tagebuchErfassung("tagebuch-entwurf", mapOf("text" to "Estrich im EG eingebracht, Randstreifen gesetzt."))

    /** Bautagebuch der Baustelle: Eintrag von heute mit Fotos des Tages. */
    @Test
    fun tagebuch() = main("tagebuch", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Area(DemoData.EFH, AreaKind.Diary)))

    /** Tagebucheintrag im Detail: Tätigkeit, Personal, Kurzfragen, Fotos, Ergänzen und Bericht. */
    @Test
    fun tagebuchDetail() = main("tagebuch-detail", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Area(DemoData.EFH, AreaKind.Diary),
        Route.DiaryEntry(DemoData.EFH, "0193a1b2-de00-7000-8000-0000000e0002")))

    /** Tagesbericht auf einem Bildschirm: was gemacht wurde, was noch zu tun ist, Anmerkungen und die Kurzfragen. */
    private fun tagebuchErfassung(name: String, draft: Map<String, String>, act: (() -> Unit)? = null) {
        val model = demo()
        val session = model.session.value!!
        session.drafts.save(de.estrichone.core.Drafts.DIARY, DemoData.EFH, draft)
        shot(name, act) {
            val nav = remember { Nav(Tab.Bauakten).also { it.set(Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH))); it.captureTask = de.estrichone.android.ui.SiteTask.Diary.with(DemoData.EFH) } }
            MainScreen(model, session, nav)
        }
    }

    private val tagesbericht = mapOf("text" to "Estrich im EG eingebracht, 65 mm, Randstreifen gesetzt.",
        "openTasks" to "Bad OG: Folie verlegen.\nFenster im OG schließen lassen.", "remarks" to "Bauherr war um 10 Uhr vor Ort.",
        "journal" to de.estrichone.core.DiaryJournal(values = mapOf("besenrein" to kotlinx.serialization.json.JsonPrimitive(true))).toJson().toString())

    @Test
    fun tagebuchErweitert() = tagebuchErfassung("tagebuch-erweitert", tagesbericht)

    /** Kurzfragen aus den Stammdaten: höchstens drei, Ja oder Nein. */
    @Test
    fun tagebuchWerte() = tagebuchErfassung("tagebuch-werte", tagesbericht) { compose.onNodeWithTag("diaryQuestion-behinderung").performScrollTo() }

    /** Bericht drucken oder teilen: Art, Zeitraum, Elemente. */
    @Test
    fun tagebuchBericht() = scene("tagebuch-bericht", Tab.Bauakten, {}, act = { compose.onNodeWithTag("diaryPrint").performClick() }) {
        listOf(Route.Bauakte(DemoData.EFH), Route.Area(DemoData.EFH, AreaKind.Diary))
    }

    /** Neuer Tagebucheintrag mit Fotos und Videos: Aufnehmen, Galerie, Vorschau der verknüpften Aufnahmen. */
    @Test
    fun tagebuchMedien() {
        val model = demo()
        val session = model.session.value!!
        session.drafts.save(de.estrichone.core.Drafts.DIARY, DemoData.EFH, mapOf("text" to "Estrich im OG eingebracht, Randstreifen nachgesetzt.",
            "media" to listOf(DemoData.photos[2].id, DemoData.photos[3].id).joinToString(",")))
        shot("tagebuch-medien") {
            val nav = remember { Nav(Tab.Bauakten).also { it.set(Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH))); it.captureTask = de.estrichone.android.ui.SiteTask.Diary.with(DemoData.EFH) } }
            MainScreen(model, session, nav)
        }
    }

    @Test
    fun benachrichtigungen() = inbox("benachrichtigungen")

    @Test
    fun benachrichtigungenUngelesen() = inbox("benachrichtigungen-ungelesen", NotificationFilter(unreadOnly = true))

    @Test
    fun benachrichtigungenNachArt() = inbox("benachrichtigungen-art", grouping = NotificationGrouping.Kind)

    @Test
    fun benachrichtigungDetail() = main("benachrichtigung-detail", Tab.Today, listOf(Route.Inbox, Route.NotificationDetail(InboxNotification(
        id = "0193a1b2-de00-7000-8000-00000000a003", category = "message", urgency = "normal", title = "Pumpe 2 ab Montag später",
        body = "Ab Montag Abholung der Pumpe 2 erst ab 6:45 Uhr am Lager. Bitte die Touren entsprechend planen und Material am Vortag laden.",
        senderName = "Sabine Wagner", createdAt = ApiDate.format(java.time.Instant.now().minusSeconds(3 * 3600)), readAt = null))))

    private fun inbox(name: String, filter: NotificationFilter = NotificationFilter(), grouping: NotificationGrouping = NotificationGrouping.Time) {
        InboxPreset.filter = filter
        InboxPreset.grouping = grouping
        try {
            main(name, Tab.Today, listOf(Route.Inbox))
        } finally {
            InboxPreset.filter = NotificationFilter()
            InboxPreset.grouping = NotificationGrouping.Time
        }
    }

    @Test
    fun helpdesk() = main("helpdesk", Tab.More, listOf(Route.Helpdesk))

    @Test
    fun helpdeskTicket() = main("helpdesk-ticket", Tab.More, listOf(Route.Helpdesk, Route.Ticket(DemoData.TICKET)))

    @Test
    fun helpdeskBewertung() = main("helpdesk-bewertung", Tab.More, listOf(Route.Helpdesk, Route.Ticket("0193a1b2-de00-7000-8000-00000000c004")))

    @Test
    fun anfragen() = main("anfragen", Tab.More, listOf(Route.Inquiries))

    @Test
    fun anfrageDetail() = main("anfrage-detail", Tab.More, listOf(Route.Inquiries, Route.Inquiry(de.estrichone.core.DemoInquiries.WAITING)))

    @Test
    fun problemMelden() = main("problem-melden", Tab.More, listOf(Route.Helpdesk, Route.ReportProblem))

    /** Demonutzer als Bauarbeiter (Rolle „Baustelle“): ohne Bearbeiten, Status und Kunden, mit Chat. */
    @Test
    fun bauakteBauarbeiter() = scene("bauakte-bauarbeiter", Tab.Bauakten, { model ->
        val session = model.session.value!!
        session.demo!!.siteWorker = true
        session.synchronizeNow()
        val deadline = System.currentTimeMillis() + 30_000
        while ("notes.write" in session.permissions.value || session.chat.value?.isAvailable != true) {
            ShadowLooper.idleMainLooper()
            Thread.sleep(50)
            check(System.currentTimeMillis() < deadline) { "Rechte des Bauarbeiters nicht geladen" }
        }
    }) { listOf(Route.Bauakte(DemoData.EFH)) }

    /** Demonutzer als IT-Bearbeiter: Rechte neu laden lassen und warten, bis sie da sind. */
    private fun agent(name: String, routes: List<Route>) = scene(name, Tab.More, { model ->
        val session = model.session.value!!
        session.demo!!.itAgent = true
        session.synchronizeNow()
        val deadline = System.currentTimeMillis() + 30_000
        while ("helpdesk.agent" !in session.permissions.value) {
            ShadowLooper.idleMainLooper()
            Thread.sleep(50)
            check(System.currentTimeMillis() < deadline) { "Rechte der Bearbeitung nicht geladen" }
        }
    }) { routes }

    @Test
    fun helpdeskItListe() = agent("helpdesk-it-liste", listOf(Route.Helpdesk))

    @Test
    fun helpdeskWartetAufSupport() = agent("helpdesk-warten-auf-support", listOf(Route.Helpdesk, Route.Ticket("0193a1b2-de00-7000-8000-00000000c005")))

    @Test
    fun helpdeskBearbeitung() = agent("helpdesk-bearbeitung", listOf(Route.Helpdesk, Route.Ticket(DemoData.TICKET)))

    @Test
    fun helpdeskMeldungAufnehmen() = agent("helpdesk-meldung-aufnehmen", listOf(Route.Helpdesk, Route.RecordTicket))

    @Test
    fun helpdeskAnleitung() = main("helpdesk-anleitung", Tab.More, listOf(Route.Helpdesk, Route.Ticket(DemoData.TICKET),
        Route.Article("0193a1b2-de00-7000-8000-00000000e001")))

    @Test
    fun einstellungen() = main("einstellungen", Tab.More)

    @Test
    fun abwesenheit() = main("abwesenheit", Tab.More, listOf(Route.Absences))

    @Test
    fun abwesenheitAntrag() = main("abwesenheit-antrag", Tab.More, listOf(Route.Absences, Route.AbsenceRequest()))

    @Test
    fun abwesenheitAenderung() = main("abwesenheit-aenderung", Tab.More) { session ->
        val approved = kotlinx.coroutines.runBlocking { session.api.myVacation() }.requests.first { it.canChange }
        listOf(Route.Absences, Route.AbsenceRequest(changing = approved))
    }

    @Test
    fun abwesenheitGenehmigung() = main("abwesenheit-genehmigung", Tab.More, listOf(Route.Absences, Route.AbsenceApprovals))

    @Test
    fun aufgaben() = main("aufgaben", Tab.More, listOf(Route.Tasks))

    // Stundenzettel und Akkordpflege (Demo-Monat mit allen Ständen).

    private fun sheets(session: Session, status: de.estrichone.core.TimesheetStatus) =
        kotlinx.coroutines.runBlocking { session.api.timesheets(de.estrichone.core.TimesheetMonth.standard(java.time.LocalDate.now(Dates.zone))) }.filter { it.status == status }.mapNotNull { it.timesheetId }

    @Test
    fun stundenzettel() = main("stundenzettel", Tab.Start, listOf(Route.Timesheets))

    @Test
    fun stundenzettelDetail() = main("stundenzettel-detail", Tab.Start) { session -> listOf(Route.Timesheets, Route.Timesheet(sheets(session, de.estrichone.core.TimesheetStatus.PieceworkDone).first())) }

    @Test
    fun stundenzettelTag() = main("stundenzettel-tag", Tab.Start) { session ->
        listOf(Route.Timesheets, Route.Timesheet(sheets(session, de.estrichone.core.TimesheetStatus.PieceworkDone).first(), scene = "tag")) }

    @Test
    fun akkord() = main("akkord", Tab.Start, listOf(Route.Timesheets, Route.Piecework))

    @Test
    fun akkordMitarbeiter() = main("akkord-mitarbeiter", Tab.Start) { session -> listOf(Route.Piecework, Route.PieceworkSheet(sheets(session, de.estrichone.core.TimesheetStatus.Piecework).first())) }

    @Test
    fun akkordTag() = main("akkord-tag", Tab.Start) { session ->
        val id = sheets(session, de.estrichone.core.TimesheetStatus.Piecework).first()
        val sheet = kotlinx.coroutines.runBlocking { session.api.timesheet(id) }
        listOf(Route.Piecework, Route.PieceworkDay(id, de.estrichone.core.PieceworkCare.nextOpen(de.estrichone.core.TimesheetEditing.rows(sheet), "", sheet.pieceRate)!!))
    }

    @Test
    fun akkordBaustelle() = main("akkord-baustelle", Tab.Start) { session ->
        val open = sheets(session, de.estrichone.core.TimesheetStatus.Piecework).map { id -> kotlinx.coroutines.runBlocking { session.api.timesheet(id) } }
        listOf(Route.Piecework, Route.PieceworkSite(de.estrichone.core.PieceworkCare.siteDays(open).first().id))
    }

    @Test
    fun tankbelege() = main("tankbelege", Tab.More, listOf(Route.FuelReceipts))

    @Test
    fun tankbelegNeu() {
        de.estrichone.android.ui.FuelPreset.filled = true
        try {
            main("tankbeleg-neu", Tab.More, listOf(Route.FuelReceipts, Route.FuelReceiptNew))
        } finally {
            de.estrichone.android.ui.FuelPreset.filled = false
        }
    }

    /** Mehr › Materialanforderungen: offene Positionen aller Baustellen. */
    @Test
    fun materialUebersicht() = main("material-uebersicht", Tab.More, listOf(Route.MaterialOverview))

    /** Material erfassen: eine Position mit Menge und Einheit, noch nicht übernommen. */
    @Test
    fun materialEingabe() {
        de.estrichone.android.ui.ShoppingPreset.text = "5 t 0/8"
        de.estrichone.android.ui.ShoppingPreset.group = "sand"
        try {
            main("material-eingabe", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Material(DemoData.EFH)))
        } finally {
            de.estrichone.android.ui.ShoppingPreset.text = ""
            de.estrichone.android.ui.ShoppingPreset.group = de.estrichone.core.MaterialGroup.OTHER
        }
    }

    /** Material erfassen: Vollbild-Ansicht Materialbedarf mit Eingabe oben und den Zeilen mit Stand darunter. */
    @Test
    fun materialAnfordern() {
        de.estrichone.android.ui.ShoppingPreset.filled = true
        try {
            main("material-anfordern", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Material(DemoData.EFH)))
        } finally {
            de.estrichone.android.ui.ShoppingPreset.filled = false
        }
    }

    /** Material erfassen: Suchleiste offen mit zuletzt verwendetem Material und Artikeln. */
    @Test
    fun materialSuche() {
        de.estrichone.android.ui.ShoppingPreset.filled = true
        de.estrichone.android.ui.ShoppingPreset.scene = "suche"
        try {
            main("material-suche", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Material(DemoData.EFH)))
        } finally {
            de.estrichone.android.ui.ShoppingPreset.filled = false
            de.estrichone.android.ui.ShoppingPreset.scene = null
        }
    }

    /** Offene Position bearbeiten: Blatt von unten mit Menge, Einheit, Geschoss und Notiz. */
    @Test
    fun materialBearbeiten() {
        de.estrichone.android.ui.ShoppingPreset.filled = true
        de.estrichone.android.ui.ShoppingPreset.scene = "zeile"
        try {
            main("material-bearbeiten", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Material(DemoData.EFH, focus = false)))
        } finally {
            de.estrichone.android.ui.ShoppingPreset.filled = false
            de.estrichone.android.ui.ShoppingPreset.scene = null
        }
    }

    /** Angeforderte Position: Stand mit Verlauf, erneut anfordern oder zurückziehen. */
    @Test
    fun materialVerlauf() {
        de.estrichone.android.ui.ShoppingPreset.filled = true
        de.estrichone.android.ui.ShoppingPreset.scene = "verlauf"
        try {
            main("material-verlauf", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Material(DemoData.EFH, focus = false)))
        } finally {
            de.estrichone.android.ui.ShoppingPreset.filled = false
            de.estrichone.android.ui.ShoppingPreset.scene = null
        }
    }

    /** Materialbedarf über „Alle anzeigen“: ohne Tastatur, Zeilen nach Stand gruppiert. */
    @Test
    fun materialListe() {
        de.estrichone.android.ui.ShoppingPreset.filled = true
        try {
            main("material-liste", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH), Route.Material(DemoData.EFH, focus = false)))
        } finally {
            de.estrichone.android.ui.ShoppingPreset.filled = false
        }
    }

    @Test
    fun kunden() = main("kunden", Tab.Customers)

    // Disposition (Planer im Demomodus): ein Tag mit Personen ohne Einsatz und Einsätzen als Karten, Personen je Einsatz oder je
    // Person einteilen, Einsatz anlegen, verschieben, freigeben, Besetzung übernehmen; Tablet mit Personenspalte und Ziehen.

    @Test
    fun disposition() = main("dispo-tag", Tab.More, listOf(Route.Dispatch()))

    @Test
    fun dispositionAuswahl() = main("dispo-auswahl", Tab.More, listOf(Route.Dispatch(scene = "auswahl")))

    @Test
    fun dispositionPerson() = main("dispo-person", Tab.More, listOf(Route.Dispatch(scene = "person")))

    @Test
    fun dispositionEinplanen() = main("dispo-einplanen", Tab.More, listOf(Route.Dispatch(scene = "einplanen")))

    @Test
    fun dispositionVerschieben() = main("dispo-verschieben", Tab.More, listOf(Route.Dispatch(scene = "verschieben")))

    @Test
    fun dispositionFreigabe() = main("dispo-freigabe", Tab.More, listOf(Route.Dispatch(scene = "freigabe")))

    @Test
    fun dispositionUebernehmen() = main("dispo-uebernehmen", Tab.More, listOf(Route.Dispatch(scene = "uebernehmen")))

    @Test
    fun dispositionZiehen() {
        org.junit.Assume.assumeTrue("Ziehen und Ablegen nur auf dem Tablet", device == "tablet")
        main("dispo-ziehen", Tab.More, listOf(Route.Dispatch(scene = "ziehen")))
    }

    // Kolonnen und Fahrzeuge: Ansicht nach Kolonnen, Menü eines Einsatzes, zuweisen, tauschen, Reihenfolge.

    @Test
    fun kolonnen() = main("kolonnen", Tab.More, listOf(Route.CrewPlan()))

    @Test
    fun kolonnenMenue() = main("kolonnen-menue", Tab.More, listOf(Route.CrewPlan(scene = "menue")))

    @Test
    fun kolonnenZuweisen() = main("kolonnen-zuweisen", Tab.More, listOf(Route.CrewPlan(scene = "zuweisen")))

    @Test
    fun kolonnenTauschen() = main("kolonnen-tauschen", Tab.More, listOf(Route.CrewPlan(scene = "tauschen")))

    @Test
    fun kolonnenReihenfolge() = main("kolonnen-reihenfolge", Tab.More, listOf(Route.CrewPlan(scene = "reihenfolge")))

    // Kalender: Telefon startet im Terminplan (Datum links, Karten in Kalenderfarbe, leere Tage zusammengefasst), Tablet in der
    // Woche mit Seitenleiste (kleiner Monat, Kalender); Monat mit Titeln je Tag und Tagesliste darunter, Kalenderauswahl, Termin mit
    // Einladung, kurzes Anlegen; dazu Tag und 3 Tage mit überlappenden Terminen, aufgeklappte Monatsübersicht, Menü und Suche.

    @Test
    fun kalender() = main("kalender", Tab.More, listOf(Route.Calendar("kalender")))

    @Test
    fun kalenderWoche() = main("kalender-woche", Tab.More, listOf(Route.Calendar("kalender-woche")))

    @Test
    fun kalenderMonat() = main("kalender-monat", Tab.More, listOf(Route.Calendar("kalender-monat")))

    @Test
    fun kalenderFilter() = main("kalender-filter", Tab.More, listOf(Route.Calendar("kalender-filter")))

    @Test
    fun kalenderTermin() = main("kalender-termin", Tab.More, listOf(Route.Calendar("kalender-termin")))

    @Test
    fun kalenderNeu() = main("kalender-neu", Tab.More, listOf(Route.Calendar("kalender-neu")))

    // Volles Formular: Wiederholung direkt unter Beginn und Ende, als Vorlage (Werktags) bzw. benutzerdefiniert mit Zusammenfassung.
    @Test
    fun kalenderNeuWiederholung() = main("kalender-neu-wiederholung", Tab.More, listOf(Route.Calendar("kalender-neu-wiederholung")))

    @Test
    fun kalenderNeuBenutzerdefiniert() = main("kalender-neu-benutzerdefiniert", Tab.More, listOf(Route.Calendar("kalender-neu-benutzerdefiniert")))

    // Serientermin als Blatt: Zeit, darunter die Wiederholung, Ort mit Route, Teilnehmer, Notiz; Bearbeiten und Löschen.
    @Test
    fun kalenderDetail() = main("kalender-detail", Tab.More, listOf(Route.Calendar("kalender-detail")))

    // Monat mit einem gewählten Tag ohne Termine (leere Tagesliste unter dem Raster).
    @Test
    fun kalenderMonatLeer() = main("kalender-monat-leer", Tab.More, listOf(Route.Calendar("kalender-monat-leer")))

    @Test
    fun kalenderListe() = main("kalender-liste", Tab.More, listOf(Route.Calendar("kalender-liste")))

    @Test
    fun kalenderTag() = main("kalender-tag", Tab.More, listOf(Route.Calendar("kalender-tag")))

    @Test
    fun kalenderDreiTage() = main("kalender-3tage", Tab.More, listOf(Route.Calendar("kalender-3tage")))

    @Test
    fun kalenderMonate() = main("kalender-monate", Tab.More, listOf(Route.Calendar("kalender-monate")))

    @Test
    fun kalenderMenue() = main("kalender-menue", Tab.More, listOf(Route.Calendar("kalender-menue")))

    @Test
    fun kalenderSuche() = main("kalender-suche", Tab.More, listOf(Route.Calendar("kalender-suche")))

    // Freies Feld im Tag angetippt: Platzhalter im Raster, darunter kurzes Anlegen (Titel, Zeit, Kalender, Sichern).
    @Test
    fun kalenderPlatzhalter() = main("kalender-platzhalter", Tab.More, listOf(Route.Calendar("kalender-platzhalter")))

    // Einsatz direkt im Kalender planen: Baustelle gewählt, Tag, Tätigkeit und Mitarbeiter (echter Einsatz der Planung).
    @Test
    fun kalenderEinsatz() = main("kalender-einsatz", Tab.More, listOf(Route.Calendar("kalender-einsatz")))

    // App-Updates (docs/app-updates.md)

    private val notes = listOf(
        AppReleaseNote("1.0.13", "EstrichONE 1.0.13", listOf(
            AppReleaseSection("Apps", listOf("Updates direkt in der App: laden, prüfen, installieren. Daten bleiben erhalten", "**Was gibt’s Neues:** nach jedem Update einmal die Neuerungen")),
            AppReleaseSection("Bauakten", listOf("Abnahme mit Unterschrift auch ohne Netz", "Fotos schneller hochladen")))),
        AppReleaseNote("1.0.12", "EstrichONE 1.0.12", listOf(AppReleaseSection("Module", listOf("Module lassen sich in der Verwaltung ein- und ausschalten")))),
    )

    private fun update(status: UpdateStatus, message: String? = null) = AppUpdateCheck(
        installedVersion = BuildConfig.VERSION_NAME, serverVersion = "1.0.13", latestVersion = "1.0.13", minimumVersion = if (status == UpdateStatus.Required) "1.0.13" else "1.0.0",
        status = status, message = message, download = AppDownload("package", "/api/v1/app-updates/android/package", "ab", 31_400_000, 10013, null, true),
        releaseNotes = notes,
    )

    @Test
    fun updateHinweis() = scene("update-hinweis", Tab.Today, { it.updater.show(UpdateState.Available(update(UpdateStatus.Recommended, "Bitte bis Freitag aktualisieren"))) }) { emptyList() }

    @Test
    fun updateInfo() = scene("update-info", Tab.More, { it.updater.show(UpdateState.Available(update(UpdateStatus.Recommended))) }) { listOf(Route.About) }

    @Test
    fun updateErforderlich() {
        val model = demo()
        model.updater.show(UpdateState.Available(update(UpdateStatus.Required, "Neue Abnahme-Funktion. Bitte heute noch aktualisieren.")))
        shot("update-erforderlich") { Root(model) }
    }

    @Test
    fun updateDownload() {
        val model = demo()
        model.updater.show(UpdateState.Downloading(update(UpdateStatus.Required), 12_600_000, 31_400_000))
        shot("update-download") { Root(model) }
    }

    @Test
    fun updateSignatur() {
        val model = demo()
        model.updater.show(UpdateState.SignatureMismatch(update(UpdateStatus.Required)))
        shot("update-signatur") { Root(model) }
    }

    @Test
    fun neuInDieserVersion() = shot("neu-in-dieser-version") {
        androidx.compose.foundation.layout.Box(androidx.compose.ui.Modifier.fillMaxSize().background(de.estrichone.android.ui.tones.canvas)) {
            WhatsNewContent(notes) {}
        }
    }

    /** Einheitlicher Zustand bei Serverproblemen (ServerStateView), wie ihn jede online ladende Seite zeigt. */
    private fun serverState(name: String, problem: de.estrichone.core.ServerProblem) = shot("serverzustand-$name") {
        androidx.compose.foundation.layout.Box(androidx.compose.ui.Modifier.fillMaxSize().background(de.estrichone.android.ui.tones.canvas)) {
            de.estrichone.android.ui.ServerStateView(problem, screen = "Bauakte", onRetry = {}, onSignIn = {})
        }
    }

    @Test
    fun serverNichtErreichbar() = serverState("nicht-erreichbar", de.estrichone.core.ServerProblem.unreachable())

    @Test
    fun serverFehler() = serverState("fehler",
        de.estrichone.core.ServerProblem.serverError(500, "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"))

    @Test
    fun serverUpdate() = serverState("update", de.estrichone.core.ServerProblem.update(null))

    @Test
    fun serverNichtGefunden() = serverState("nicht-gefunden", de.estrichone.core.ServerProblem.notFound())
}

/** Demokunde mit Verknüpfung zu Lexware Office (Familie Schneider). */
private const val LEXWARE_CUSTOMER = "0193a1b2-de00-7000-8000-0000000c0001"

@Config(application = TestApp::class, sdk = [35], qualifiers = "w411dp-h891dp-port-notnight-xxhdpi")
class PhoneLightScreenshots : ScreenshotBase("telefon", Appearance.Light)

@Config(application = TestApp::class, sdk = [35], qualifiers = "w411dp-h891dp-port-night-xxhdpi")
class PhoneDarkScreenshots : ScreenshotBase("telefon", Appearance.Dark)

@Config(application = TestApp::class, sdk = [35], qualifiers = "w1280dp-h800dp-land-notnight-xhdpi")
class TabletLightScreenshots : ScreenshotBase("tablet", Appearance.Light)

@Config(application = TestApp::class, sdk = [35], qualifiers = "w1280dp-h800dp-land-night-xhdpi")
class TabletDarkScreenshots : ScreenshotBase("tablet", Appearance.Dark)

/**
 * Lange Telefonansicht (2400 dp hoch): Heute und Bauakte vollständig, damit Kennwerte, Beschreibung und Hinweise, Aufgaben,
 * Dokumentation, Kontakte und Verlauf auf einem Bild prüfbar sind. Ablage: telefon-lang-<bildschirm>-hell.png
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(application = TestApp::class, sdk = [35], qualifiers = "w411dp-h2400dp-port-notnight-xhdpi")
class PhoneTallScreenshots {
    @get:Rule
    val compose = createComposeRule()

    init {
        de.estrichone.android.ui.Live.polling = false
        de.estrichone.android.ui.Live.fixedTime = java.time.LocalTime.of(9, 41)
    }

    private fun scene(name: String, tab: Tab, routes: List<Route>, lexware: Boolean = false) {
        val model = AppModel(ApplicationProvider.getApplicationContext())
        model.startDemo()
        val deadline = System.currentTimeMillis() + 60_000
        while (!(model.session.value?.service?.bauakten()?.isNotEmpty() == true && model.session.value?.notices?.value != null)) {
            ShadowLooper.idleMainLooper()
            Thread.sleep(50)
            check(System.currentTimeMillis() < deadline) { "Demomodus nicht bereit" }
        }
        val session = model.session.value!!
        if (lexware) {
            // Module und Rechte laden (Lexware Office ist im Demomodus eingeschaltet, Recht „Belege und Beträge sehen“).
            session.refreshSettings()
            while (!(session.modules.value.lexwareOn && "invoices.read" in session.permissions.value) && System.currentTimeMillis() < deadline) {
                ShadowLooper.idleMainLooper()
                Thread.sleep(50)
            }
        }
        compose.setContent {
            EstrichTheme(Appearance.Light) {
                val nav = remember { Nav(tab).also { it.set(tab, routes) } }
                MainScreen(model, session, nav)
            }
        }
        compose.waitForIdle()
        repeat(8) {
            Thread.sleep(200)
            ShadowLooper.idleMainLooper()
            compose.mainClock.advanceTimeBy(500)
            compose.waitForIdle()
        }
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/telefon-lang-$name-hell.png")
    }

    @Test
    fun heute() = scene("heute", Tab.Today, emptyList())

    /** Kundenkarte mit Lexware Office vollständig (Verknüpfung, Abgleich, Abweichungen, Belege). */
    @Test
    fun kundeLexware() = scene("kunde-lexware", Tab.Customers, listOf(Route.Customer(LEXWARE_CUSTOMER)), lexware = true)

    @Test
    fun bauakte() = scene("bauakte", Tab.Bauakten, listOf(Route.Bauakte(DemoData.EFH)))
}

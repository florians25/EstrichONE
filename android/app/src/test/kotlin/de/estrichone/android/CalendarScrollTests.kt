package de.estrichone.android

import androidx.compose.runtime.remember
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.getUnclippedBoundsInRoot
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithTag
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithTag
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.test.swipeDown
import androidx.compose.ui.test.swipeUp
import androidx.test.core.app.ApplicationProvider
import de.estrichone.android.ui.Appearance
import de.estrichone.android.ui.EstrichTheme
import de.estrichone.android.ui.MainScreen
import de.estrichone.android.ui.Nav
import de.estrichone.android.ui.Route
import de.estrichone.android.ui.Tab
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import org.robolectric.shadows.ShadowLooper

/**
 * Kalender am Telefon: Tag und 3 Tage scrollen senkrecht bis in die späten Stunden (Wischen startet weder Anlegen noch
 * Verschieben), die Woche fehlt im Menü. Demomodus wie in den Screenshots.
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(application = TestApp::class, sdk = [35], qualifiers = "w411dp-h891dp-port-notnight-xxhdpi")
class CalendarScrollTests {
    @get:Rule
    val compose = createComposeRule()

    init {
        de.estrichone.android.ui.Live.polling = false
        de.estrichone.android.ui.Live.fixedTime = java.time.LocalTime.of(9, 41)
    }

    private fun open(scene: String) {
        val model = AppModel(ApplicationProvider.getApplicationContext())
        model.startDemo()
        val deadline = System.currentTimeMillis() + 60_000
        while (model.session.value?.service?.bauakten()?.isNotEmpty() != true) {
            ShadowLooper.idleMainLooper()
            Thread.sleep(50)
            check(System.currentTimeMillis() < deadline) { "Demomodus nicht bereit" }
        }
        val session = model.session.value!!
        compose.setContent {
            EstrichTheme(Appearance.Light) {
                val nav = remember { Nav(Tab.More).also { it.set(Tab.More, listOf(Route.Calendar(scene))) } }
                MainScreen(model, session, nav)
            }
        }
        repeat(6) {
            Thread.sleep(200)
            ShadowLooper.idleMainLooper()
            compose.mainClock.advanceTimeBy(500)
            compose.waitForIdle()
        }
    }

    private fun settle() {
        repeat(3) {
            ShadowLooper.idleMainLooper()
            compose.mainClock.advanceTimeBy(400)
            compose.waitForIdle()
        }
    }

    private fun hourTop(label: String): Float = compose.onAllNodesWithText(label).onFirst().getUnclippedBoundsInRoot().top.value

    private fun assertScrollsToLateHours(scene: String) {
        open(scene)
        val grid = compose.onNodeWithTag("calendarTimeGrid")
        grid.assertIsDisplayed()
        // Erst ganz nach oben, dann nach unten wischen: das Raster muss folgen.
        repeat(3) { grid.performTouchInput { swipeDown() }; settle() }
        val before = hourTop("12:00")
        grid.performTouchInput { swipeUp() }
        settle()
        val after = hourTop("12:00")
        assertTrue("Raster scrollt nicht ($scene): $before -> $after", after < before - 80f)
        repeat(4) { grid.performTouchInput { swipeUp() }; settle() }
        compose.onAllNodesWithText("23:00").onFirst().assertIsDisplayed()
        // Wischen legt nichts an und verschiebt nichts.
        assertEquals(0, compose.onAllNodesWithTag("calendarPlaceholder").fetchSemanticsNodes().size)
    }

    @Test
    fun tagScrolltBisInDieSpaetenStunden() = assertScrollsToLateHours("kalender-tag")

    @Test
    fun dreiTageScrollenBisInDieSpaetenStunden() = assertScrollsToLateHours("kalender-3tage")

    @Test
    fun telefonOhneWochenansicht() {
        open("kalender-liste")
        compose.onNodeWithTag("calendarModeMenu").performClick()
        settle()
        compose.onAllNodesWithText("3 Tage").onFirst().assertIsDisplayed()
        assertEquals(0, compose.onAllNodesWithText("Woche").fetchSemanticsNodes().size)
    }
}

package de.estrichone.android

import android.view.View
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.test.assertCountEquals
import androidx.compose.ui.test.assertIsNotFocused
import androidx.compose.ui.test.getUnclippedBoundsInRoot
import androidx.compose.ui.test.isRoot
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithTag
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithTag
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.core.graphics.Insets
import androidx.core.view.WindowInsetsCompat
import androidx.test.core.app.ApplicationProvider
import com.github.takahirom.roborazzi.captureRoboImage
import de.estrichone.android.ui.Appearance
import de.estrichone.android.ui.EstrichTheme
import de.estrichone.android.ui.LocalModel
import de.estrichone.android.ui.LocalNav
import de.estrichone.android.ui.LocalSession
import de.estrichone.android.ui.Nav
import de.estrichone.android.ui.NewBauaktePreset
import de.estrichone.android.ui.NewBauakteSheet
import de.estrichone.android.ui.NewBauakteStep
import de.estrichone.android.ui.Tab
import org.junit.After
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import org.robolectric.shadows.ShadowLooper

/** Anlage einer Bauakte: Die Bildschirmtastatur verdeckt das Feld nicht, die Knöpfe unten machen solange Platz. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(application = TestApp::class, sdk = [35], qualifiers = "w411dp-h891dp-port-notnight-xxhdpi")
class KeyboardTests {
    @get:Rule
    val compose = createComposeRule()

    private lateinit var view: View

    @After
    fun reset() {
        NewBauaktePreset.step = null
    }

    private fun settle() = repeat(4) {
        ShadowLooper.idleMainLooper()
        compose.mainClock.advanceTimeBy(400)
        compose.waitForIdle()
    }

    private fun open(step: NewBauakteStep) {
        val model = AppModel(ApplicationProvider.getApplicationContext())
        model.startDemo()
        val deadline = System.currentTimeMillis() + 60_000
        while (model.session.value?.service?.bauakten()?.isNotEmpty() != true) {
            ShadowLooper.idleMainLooper()
            Thread.sleep(50)
            check(System.currentTimeMillis() < deadline) { "Demomodus nicht bereit" }
        }
        val session = model.session.value!!
        NewBauaktePreset.step = step
        compose.setContent {
            view = LocalView.current
            EstrichTheme(Appearance.Light) {
                val nav = remember { Nav(Tab.Bauakten) }
                CompositionLocalProvider(LocalNav provides nav, LocalSession provides session, LocalModel provides model) {
                    NewBauakteSheet(onDismiss = {}, inDialog = false) {}
                }
            }
        }
        settle()
    }

    /** Tastatur mit [height] dp melden, wie es das System beim Einblenden tut. */
    private fun keyboard(height: Int) {
        compose.runOnIdle {
            val pixels = (height * view.resources.displayMetrics.density).toInt()
            val insets = WindowInsetsCompat.Builder()
                .setInsets(WindowInsetsCompat.Type.ime(), Insets.of(0, 0, 0, pixels))
                .setVisible(WindowInsetsCompat.Type.ime(), height > 0)
                .build()
            view.dispatchApplyWindowInsets(insets.toWindowInsets()!!)
        }
        settle()
    }

    @Test
    fun feldBleibtUeberDerTastatur() {
        open(NewBauakteStep.Site)
        compose.onAllNodesWithTag("wizardNext").assertCountEquals(1)
        compose.onNodeWithTag("newCity").performScrollTo().performClick()
        keyboard(340)

        // Knöpfe unten weg, das Feld liegt ganz über der Tastatur.
        compose.onAllNodesWithTag("wizardNext").assertCountEquals(0)
        // Die Schreibmarke ist ein eigenes Fenster: Maß ist die Höhe der Ansicht, nicht „die“ Wurzel.
        val top = view.height / view.resources.displayMetrics.density - 340
        val field = compose.onNodeWithTag("newCity").getUnclippedBoundsInRoot()
        assertTrue("Ort endet bei ${field.bottom}, Tastatur ab $top", field.bottom.value <= top)
        compose.onAllNodes(isRoot()).onFirst().captureRoboImage("build/outputs/roborazzi/telefon-neue-bauakte-tastatur-hell.png")

        keyboard(0)
        compose.onAllNodesWithTag("wizardNext").assertCountEquals(1)
        // Nächster Schritt und zurück: kein Feld behält den Fokus, die Tastatur bleibt zu.
        compose.onNodeWithTag("wizardNext").performClick()
        settle()
        compose.onAllNodesWithTag("newCity").assertCountEquals(0)
    }

    @Test
    fun kachelSchliesstDieTastatur() {
        open(NewBauakteStep.Site)
        compose.onNodeWithTag("newTitle").performScrollTo().performClick()
        settle()
        compose.onNodeWithTag("basicsOption-${de.estrichone.core.BauakteTemplate.entries.last().key}").performScrollTo().performClick()
        settle()
        compose.onNodeWithTag("newTitle").assertIsNotFocused()
    }
}

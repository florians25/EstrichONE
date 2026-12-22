package de.estrichone.android

import android.Manifest
import android.os.Build
import android.os.Bundle
import android.view.KeyEvent
import android.view.WindowManager
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.biometric.BiometricManager
import androidx.biometric.BiometricPrompt
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.core.content.ContextCompat
import androidx.fragment.app.FragmentActivity
import de.estrichone.android.ui.Appearance
import de.estrichone.android.ui.EstrichTheme
import de.estrichone.android.ui.Root
import de.estrichone.android.ui.VolumeShutter
import de.estrichone.core.QuickShortcut

/** Einzige Activity: Compose-Oberfläche, App-Sperre per BiometricPrompt, Lautstärketaste als Kamera-Auslöser. */
class MainActivity : FragmentActivity() {
    private val model: AppModel get() = (application as EstrichApp).model
    private var lastInteraction = System.currentTimeMillis()

    private val notificationPermission = registerForActivityResult(ActivityResultContracts.RequestPermission()) {}

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        if (savedInstanceState == null) handleNotification(intent)
        setContent {
            val look by model.look.collectAsState()
            val stage by model.stage.collectAsState()
            val signedIn by model.session.collectAsState()
            val simple by model.simpleView.collectAsState()
            EstrichTheme(Appearance.entries.firstOrNull { it.name == look.first } ?: Appearance.System, look.second, largeText = signedIn?.user?.id in simple) {
                Root(model, unlock = ::unlock)
            }
            // Bestätigung der Installation (PackageInstaller) anzeigen.
            val confirmation by model.updater.confirmation.collectAsState()
            LaunchedEffect(confirmation) {
                confirmation?.let { intent ->
                    runCatching { startActivity(intent) }
                    model.updater.confirmationShown()
                }
            }
            LaunchedEffect(stage) {
                if (stage == Stage.Locked) unlock()
                if (stage == Stage.Ready && Build.VERSION.SDK_INT >= 33 &&
                    ContextCompat.checkSelfPermission(this@MainActivity, Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED) {
                    notificationPermission.launch(Manifest.permission.POST_NOTIFICATIONS)
                }
            }
        }
    }

    override fun onNewIntent(intent: android.content.Intent) {
        super.onNewIntent(intent)
        handleNotification(intent)
    }

    /** Angetippte Mitteilung bzw. Schnellzugriff des App-Symbols: Ziel merken, die Hauptansicht öffnet es nach dem Entsperren. */
    private fun handleNotification(intent: android.content.Intent?) {
        when (intent?.action) {
            ACTION_PHOTO -> QuickShortcut.PHOTO
            ACTION_DIARY -> QuickShortcut.DIARY
            ACTION_DEFECT -> QuickShortcut.DEFECT
            ACTION_SYNC -> ACTION_SYNC
            else -> null
        }?.let { action ->
            model.openAction(action)
            // Nicht bei jeder Konfigurationsänderung erneut öffnen.
            intent?.action = android.content.Intent.ACTION_MAIN
            return
        }
        val (route, id) = NotificationTarget.from(intent) ?: return
        model.openFromNotification(route, id)
        // Nicht bei jeder Konfigurationsänderung erneut öffnen.
        intent?.removeExtra("de.estrichone.notification.id")
    }

    override fun onStart() {
        super.onStart()
        model.onForeground()
    }

    override fun onStop() {
        super.onStop()
        model.onBackground()
    }

    override fun onResume() {
        super.onResume()
        // Inhalte nicht in der App-Übersicht zeigen, solange die Sperre aktiv ist.
        if (model.prefs.lockEnabled) window.addFlags(WindowManager.LayoutParams.FLAG_SECURE) else window.clearFlags(WindowManager.LayoutParams.FLAG_SECURE)
        model.onInactive((System.currentTimeMillis() - lastInteraction) / 1000)
        // Zurück aus „Apps aus dieser Quelle installieren“: Installation fortsetzen.
        model.updater.onResume()
    }

    override fun onUserInteraction() {
        super.onUserInteraction()
        val now = System.currentTimeMillis()
        model.onInactive((now - lastInteraction) / 1000)
        lastInteraction = now
    }

    override fun onKeyDown(keyCode: Int, event: KeyEvent?): Boolean {
        val shutter = VolumeShutter.listener
        if (shutter != null && (keyCode == KeyEvent.KEYCODE_VOLUME_DOWN || keyCode == KeyEvent.KEYCODE_VOLUME_UP)) {
            shutter()
            return true
        }
        return super.onKeyDown(keyCode, event)
    }

    companion object {
        /** Schnellzugriffe (res/xml/shortcuts.xml) und Mitteilung „Übertragung prüfen“. */
        const val ACTION_PHOTO = "de.estrichone.android.shortcut.PHOTO"
        const val ACTION_DIARY = "de.estrichone.android.shortcut.DIARY"
        const val ACTION_DEFECT = "de.estrichone.android.shortcut.DEFECT"
        const val ACTION_SYNC = "de.estrichone.android.action.SYNC"
    }

    /** Entsperren mit Fingerabdruck/Gesicht (Klasse 3) bzw. Gerätecode. */
    private fun unlock() {
        val authenticators = if (model.prefs.biometricUnlock) {
            BiometricManager.Authenticators.BIOMETRIC_STRONG or BiometricManager.Authenticators.DEVICE_CREDENTIAL
        } else {
            BiometricManager.Authenticators.DEVICE_CREDENTIAL
        }
        if (BiometricManager.from(this).canAuthenticate(authenticators) != BiometricManager.BIOMETRIC_SUCCESS) {
            // Ohne eingerichtete Gerätesperre lässt sich nicht prüfen: nicht aussperren.
            model.unlocked()
            return
        }
        val prompt = BiometricPrompt(this, ContextCompat.getMainExecutor(this), object : BiometricPrompt.AuthenticationCallback() {
            override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult) = model.unlocked()
        })
        prompt.authenticate(
            BiometricPrompt.PromptInfo.Builder().setTitle("EstrichONE entsperren").setSubtitle("Ihre Baustellendaten sind geschützt")
                .setAllowedAuthenticators(authenticators).build(),
        )
    }
}

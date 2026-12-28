package de.estrichone.android

import android.view.Surface
import de.estrichone.android.ui.captureRotation
import org.junit.Assert.assertEquals
import org.junit.Test

/** Quer aufgenommene Fotos liegen nicht auf der Seite (Zuordnung wie in der CameraX-Dokumentation). */
class CaptureRotationTests {
    @Test
    fun drehung() {
        assertEquals(Surface.ROTATION_0, captureRotation(0))
        assertEquals(Surface.ROTATION_0, captureRotation(350))
        assertEquals(Surface.ROTATION_270, captureRotation(90))
        assertEquals(Surface.ROTATION_180, captureRotation(180))
        assertEquals(Surface.ROTATION_90, captureRotation(270))
    }
}

package de.estrichone.android.support

import android.content.ActivityNotFoundException
import android.content.ClipData
import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.core.content.FileProvider
import java.io.File

/** Anrufen, Route, E-Mail, Dateien öffnen und teilen – über die Apps des Geräts. */
object Links {
    private fun start(context: Context, intent: Intent): Boolean = try {
        context.startActivity(intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        true
    } catch (_: ActivityNotFoundException) {
        false
    }

    fun call(context: Context, phone: String) = start(context, Intent(Intent.ACTION_DIAL, Uri.parse("tel:${phone.filter { it.isDigit() || it == '+' }}")))

    fun mail(context: Context, address: String) = start(context, Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:$address")))

    fun web(context: Context, url: String) = start(context, Intent(Intent.ACTION_VIEW, Uri.parse(if ("://" in url) url else "https://$url")))

    /** Text teilen (z. B. eine Abo-Adresse) über das Teilen-Menü des Geräts. */
    fun shareText(context: Context, subject: String, text: String) = start(
        context,
        Intent.createChooser(Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_SUBJECT, subject).putExtra(Intent.EXTRA_TEXT, text), subject),
    )

    /** Kalender-Abo (webcal) in der Kalender-App öffnen; ohne passende App false. */
    fun subscribe(context: Context, url: String) = start(context, Intent(Intent.ACTION_VIEW, Uri.parse(url)))

    /**
     * Microsoft Teams – immer in die Teams-App: 1. https-Link ausdrücklich an die Teams-App (setPackage), 2. `msteams:`,
     * 3. Google Play „Microsoft Teams installieren“. Kein Browser bzw. Custom Tab als Standard.
     * Früher entschied eine Paketabfrage vorab („installiert?“); scheiterte sie (z. B. Teams nur im Arbeitsprofil) oder war Teams nicht
     * als Standard für teams.microsoft.com eingetragen, öffnete der https-Link den Browser.
     */
    fun teams(context: Context, targets: de.estrichone.core.TeamsTargets): Boolean {
        targets.web?.let { web ->
            if (start(context, Intent(Intent.ACTION_VIEW, Uri.parse(web)).setPackage(de.estrichone.core.TeamsChatLinks.TEAMS_PACKAGE))) return true
        }
        targets.app?.let { app -> if (start(context, Intent(Intent.ACTION_VIEW, Uri.parse(app)))) return true }
        if (targets.web == null && targets.app == null) return false
        return installTeams(context)
    }

    /** Ist die Teams-App installiert (Paketabfrage, im Manifest unter <queries> freigegeben)? */
    fun teamsInstalled(context: Context): Boolean =
        runCatching { context.packageManager.getPackageInfo(de.estrichone.core.TeamsChatLinks.TEAMS_PACKAGE, 0) }.isSuccess

    /** Google Play: Microsoft Teams installieren. */
    fun installTeams(context: Context): Boolean =
        start(context, Intent(Intent.ACTION_VIEW, Uri.parse("market://details?id=${de.estrichone.core.TeamsChatLinks.TEAMS_PACKAGE}")))
            || web(context, de.estrichone.core.TeamsChatLinks.PLAY_STORE_URL)

    /** Standort in der Karten-App zeigen (Markierung mit Bezeichnung), ohne Navigation zu starten. */
    fun showOnMap(context: Context, latitude: Double, longitude: Double, label: String): Boolean =
        start(context, Intent(Intent.ACTION_VIEW, Uri.parse("geo:$latitude,$longitude?q=$latitude,$longitude(${Uri.encode(label)})")))
            || web(context, "https://www.openstreetmap.org/?mlat=$latitude&mlon=$longitude#map=17/$latitude/$longitude")

    /** Navigation zur Baustelle (Koordinaten, sonst Adresse). */
    fun route(context: Context, address: String?, latitude: Double? = null, longitude: Double? = null): Boolean {
        val target = if (latitude != null && longitude != null) "$latitude,$longitude" else Uri.encode(address ?: return false)
        return start(context, Intent(Intent.ACTION_VIEW, Uri.parse("google.navigation:q=$target")))
            || start(context, Intent(Intent.ACTION_VIEW, Uri.parse("geo:0,0?q=$target")))
            || start(context, Intent(Intent.ACTION_VIEW, Uri.parse("https://www.google.com/maps/dir/?api=1&destination=$target")))
    }

    private fun cacheFile(context: Context, bytes: ByteArray, name: String): Uri {
        val dir = File(context.cacheDir, "shared").apply { mkdirs() }
        val file = File(dir, name.replace('/', '_'))
        file.writeBytes(bytes)
        return FileProvider.getUriForFile(context, "${context.packageName}.files", file)
    }

    /** Datei mit passender App ansehen (PDF-Anzeige, Bildbetrachter). */
    fun open(context: Context, bytes: ByteArray, name: String, mime: String): Boolean {
        val uri = cacheFile(context, bytes, name)
        return start(context, Intent(Intent.ACTION_VIEW).setDataAndType(uri, mime).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
    }

    /** Eine Datei teilen (WhatsApp, Mail …): echte Datei mit Endung und Typ, Leserecht über den FileProvider. */
    fun share(context: Context, bytes: ByteArray, name: String, mime: String): Boolean = shareAll(context, listOf(Triple(bytes, name, mime)))

    /** Mehrere Dateien teilen (ACTION_SEND_MULTIPLE); Typ gemeinsam, z. B. video/mp4, video/\*, image/\* oder \*\/\*. */
    fun shareAll(context: Context, files: List<Triple<ByteArray, String, String>>): Boolean {
        if (files.isEmpty()) return false
        clearShared(context)
        val uris = files.map { (bytes, name, _) -> cacheFile(context, bytes, name) }
        val mime = commonMime(files.map { it.third })
        val send = if (uris.size == 1) {
            Intent(Intent.ACTION_SEND).setType(mime).putExtra(Intent.EXTRA_STREAM, uris[0])
        } else {
            Intent(Intent.ACTION_SEND_MULTIPLE).setType(mime).putParcelableArrayListExtra(Intent.EXTRA_STREAM, ArrayList(uris))
        }
        // ClipData: das Leserecht gilt so auch für die App, die im Auswahlmenü gewählt wird.
        send.clipData = ClipData.newRawUri(files[0].second, uris[0]).apply { uris.drop(1).forEach { addItem(ClipData.Item(it)) } }
        send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        val chooser = Intent.createChooser(send, if (uris.size == 1) "Teilen" else "${uris.size} Dateien teilen")
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        return start(context, chooser)
    }

    /** Datei als Anhang einer E-Mail an [address] (Mail-App wählen); Betreff und Text sind vorbelegt. */
    fun mailFile(context: Context, address: String?, subject: String, text: String, bytes: ByteArray, name: String, mime: String): Boolean {
        clearShared(context)
        val uri = cacheFile(context, bytes, name)
        val send = Intent(Intent.ACTION_SEND).setType(mime).putExtra(Intent.EXTRA_STREAM, uri).putExtra(Intent.EXTRA_SUBJECT, subject).putExtra(Intent.EXTRA_TEXT, text)
        if (!address.isNullOrBlank()) send.putExtra(Intent.EXTRA_EMAIL, arrayOf(address))
        send.clipData = ClipData.newRawUri(name, uri)
        send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        return start(context, Intent.createChooser(send, "Per E-Mail senden").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
    }

    /** Text teilen (z. B. den Freigabelink einer Abnahme). */
    fun shareText(context: Context, text: String, subject: String? = null): Boolean =
        start(context, Intent.createChooser(Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, text).putExtra(Intent.EXTRA_SUBJECT, subject), "Teilen"))

    /** Gemeinsamer Typ: gleich → dieser, gleiche Hauptart → „video/\*“, sonst „\*\/\*“. */
    fun commonMime(types: List<String>): String {
        val distinct = types.map { it.lowercase() }.distinct()
        if (distinct.size == 1) return distinct[0]
        val heads = distinct.map { it.substringBefore('/') }.distinct()
        return if (heads.size == 1) "${heads[0]}/*" else "*/*"
    }

    /** Frühere geteilte Kopien entfernen (Videos sind groß); die gerade geteilten bleiben bis zum nächsten Teilen. */
    private fun clearShared(context: Context) {
        File(context.cacheDir, "shared").listFiles()?.forEach { it.delete() }
    }

    /** Temporäre Ausgabedatei für die Kamera-App (Video). */
    fun captureUri(context: Context, name: String): Pair<File, Uri> {
        val dir = File(context.cacheDir, "capture").apply { mkdirs() }
        val file = File(dir, name)
        return file to FileProvider.getUriForFile(context, "${context.packageName}.files", file)
    }
}

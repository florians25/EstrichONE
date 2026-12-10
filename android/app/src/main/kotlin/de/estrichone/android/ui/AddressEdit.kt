package de.estrichone.android.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SheetValue
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import de.estrichone.core.Contact

/** Straße, PLZ und Ort (eingegeben; leere Felder gelten als „keine Angabe“). */
data class AddressInput(val street: String = "", val postalCode: String = "", val city: String = "") {
    /** Gleich bis auf Leerzeichen am Rand. */
    fun sameAs(street: String?, postalCode: String?, city: String?): Boolean =
        this.street.trim() == street.orEmpty().trim() && this.postalCode.trim() == postalCode.orEmpty().trim() && this.city.trim() == city.orEmpty().trim()
}

/**
 * Inhalt eines Blatts zum Bearbeiten einer Anschrift: oben Abbrechen, Titel und Sichern, darunter dieselben großen Eingaben
 * wie bei der Anlage einer Bauakte. Auch für Bildschirmfotos ohne Blatt.
 */
@Composable
fun AddressEditor(title: String, section: String, initial: AddressInput, footer: String, tag: String,
    onChanged: (Boolean) -> Unit = {}, onCancel: () -> Unit, onSave: (AddressInput) -> Unit) {
    var street by remember { mutableStateOf(initial.street) }
    var postalCode by remember { mutableStateOf(initial.postalCode) }
    var city by remember { mutableStateOf(initial.city) }
    val changed = !AddressInput(street, postalCode, city).sameAs(initial.street, initial.postalCode, initial.city)
    androidx.compose.runtime.SideEffect { onChanged(changed) }
    Column(Modifier.fillMaxWidth().navigationBarsPadding().imePadding().testTag(tag)) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            TextButton(onClick = onCancel, modifier = Modifier.heightIn(min = 48.dp).testTag("addressEditCancel")) { Text("Abbrechen") }
            Text(title, style = MaterialTheme.typography.titleMedium, textAlign = TextAlign.Center, modifier = Modifier.weight(1f))
            Button(onClick = { onSave(AddressInput(street, postalCode, city)) }, modifier = Modifier.heightIn(min = 48.dp).testTag("addressEditSave")) {
                Text("Sichern")
            }
        }
        Column(Modifier.verticalScroll(rememberScrollState()).padding(horizontal = 20.dp, vertical = 12.dp).readable(),
            verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text(section, style = SectionTitle)
            SectionCard(padding = PaddingValues(16.dp)) {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    Text("Straße und Hausnummer", style = MaterialTheme.typography.titleSmall)
                    OutlinedTextField(street, { street = it.take(200) }, singleLine = true, placeholder = { Text("z. B. Birkenweg 14") },
                        modifier = Modifier.fillMaxWidth().testTag("addressStreet"),
                        keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words))
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Column(Modifier.weight(0.35f), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                            Text("PLZ", style = MaterialTheme.typography.titleSmall)
                            OutlinedTextField(postalCode, { postalCode = it.filter(Char::isDigit).take(5) }, singleLine = true,
                                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                                modifier = Modifier.fillMaxWidth().testTag("addressPostalCode"))
                        }
                        Column(Modifier.weight(0.65f), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                            Text("Ort", style = MaterialTheme.typography.titleSmall)
                            OutlinedTextField(city, { city = it.take(100) }, singleLine = true,
                                modifier = Modifier.fillMaxWidth().testTag("addressCity"),
                                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words))
                        }
                    }
                }
            }
            Secondary(footer)
        }
    }
}

/** Blatt von unten mit [AddressEditor]; Wischen oder Zurück fragt nach, wenn etwas geändert wurde. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun AddressEditSheet(title: String, section: String, initial: AddressInput, footer: String, tag: String,
    onDismiss: () -> Unit, onSave: (AddressInput) -> Unit) {
    var dirty by remember { mutableStateOf(false) }
    var confirmDiscard by remember { mutableStateOf(false) }
    val currentDirty by rememberUpdatedState(dirty)
    val state = rememberModalBottomSheetState(skipPartiallyExpanded = true,
        confirmValueChange = { value -> value != SheetValue.Hidden || !currentDirty.also { if (it) confirmDiscard = true } })
    ModalBottomSheet(onDismissRequest = { if (dirty) confirmDiscard = true else onDismiss() }, sheetState = state, containerColor = tones.canvas) {
        AddressEditor(title, section, initial, footer, tag, onChanged = { dirty = it },
            onCancel = { if (dirty) confirmDiscard = true else onDismiss() }, onSave = onSave)
    }
    if (confirmDiscard) {
        AlertDialog(onDismissRequest = { confirmDiscard = false },
            title = { Text("Änderungen verwerfen?") },
            confirmButton = { TextButton(onClick = { confirmDiscard = false; onDismiss() }) { Text("Verwerfen", color = tones.danger) } },
            dismissButton = { TextButton(onClick = { confirmDiscard = false }) { Text("Weiter bearbeiten") } })
    }
}

/** Von Hand gesetzter Standort (wie die Anzeige „Von Hand festgelegt“, auch ältere Stände ohne Herkunft): bleibt erhalten. */
fun manualLocation(b: de.estrichone.core.Bauakte): Boolean = b.hasLocation && b.locationSource != "address"

/** Hinweis unter der Baustellenadresse: was nach dem Sichern mit dem Standort geschieht. */
fun siteAddressFooter(b: de.estrichone.core.Bauakte): String =
    if (manualLocation(b)) "Der Standort wurde von Hand gesetzt und bleibt erhalten. Übertragen wird, sobald eine Verbindung besteht."
    else "Nach dem Sichern ermittelt der Server den Standort aus der Adresse. Übertragen wird, sobald eine Verbindung besteht."

/**
 * Baustellenadresse einer Bauakte bearbeiten (Recht „Bauakten bearbeiten“ wie im Web): nur geänderte Felder gehen über den
 * Abgleich (offline möglich, Konflikte wie bei den Basisdaten). Den Standort ermittelt danach der Server aus der Adresse,
 * ein von Hand gesetzter bleibt.
 */
@Composable
fun SiteAddressSheet(bauakteId: String, onDismiss: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val bauakte = remember(bauakteId) { session.service.bauakte(bauakteId) } ?: return
    AddressEditSheet("Baustellenadresse", "Adresse der Baustelle", AddressInput(bauakte.street.orEmpty(), bauakte.postalCode.orEmpty(), bauakte.city.orEmpty()),
        siteAddressFooter(bauakte), "siteAddressEditor", onDismiss) { input ->
        val latest = session.service.bauakte(bauakteId) ?: bauakte
        val changes = buildMap<String, Any?> {
            if (input.street.trim() != latest.street.orEmpty().trim()) put("street", input.street)
            if (input.postalCode.trim() != latest.postalCode.orEmpty().trim()) put("postalCode", input.postalCode)
            if (input.city.trim() != latest.city.orEmpty().trim()) put("city", input.city)
        }
        if (changes.isNotEmpty()) {
            session.service.updateBauakte(bauakteId, changes)
            model.message(if (manualLocation(latest)) "Adresse gespeichert. Übertragen wird, sobald eine Verbindung besteht."
                else "Adresse gespeichert. Der Standort wird nach der Übertragung aus der Adresse ermittelt.")
        }
        onDismiss()
    }
}

/**
 * Anschrift eines Kunden bearbeiten (Recht „Kunden bearbeiten“ wie im Web): nur geänderte Felder gehen über den Abgleich
 * (offline möglich); den Abgleich mit Lexware Office übernimmt der Server.
 */
@Composable
fun CustomerAddressSheet(contact: Contact, onDismiss: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    AddressEditSheet("Anschrift bearbeiten", "Anschrift", AddressInput(contact.street.orEmpty(), contact.postalCode.orEmpty(), contact.city.orEmpty()),
        CUSTOMER_ADDRESS_FOOTER, "customerAddressEditor", onDismiss) { input ->
        if (!input.sameAs(contact.street, contact.postalCode, contact.city)) {
            session.service.updateContact(contact, mapOf("street" to input.street, "postalCode" to input.postalCode, "city" to input.city))
            model.message("Anschrift gespeichert. Übertragen wird, sobald eine Verbindung besteht.")
        }
        onDismiss()
    }
}

const val CUSTOMER_ADDRESS_FOOTER = "Übertragen wird, sobald eine Verbindung besteht. Rechnungs- und Lieferanschrift pflegt das Büro."

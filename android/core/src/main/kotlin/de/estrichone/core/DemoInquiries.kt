package de.estrichone.core

import kotlinx.serialization.json.JsonObject
import java.time.Instant
import java.time.LocalDate

/** Anfragen im Demomodus (wie DemoInquiries.swift): ansehen, antworten, Notiz und Status. */
class DemoInquiries {
    companion object {
        const val WAITING = "0193a1b2-de00-7000-8000-00000000e201"
        const val NEW = "0193a1b2-de00-7000-8000-00000000e202"
    }

    private class Item(val id: String, val number: String, val name: String, val subject: String, val street: String, val city: Pair<String, String>, val area: Double,
        val notes: String, val minutesAgo: Long, var status: String, var waiting: Boolean, val answers: List<Pair<String, String>>,
        val files: List<Map<String, Any?>> = emptyList(), val entries: MutableList<Map<String, Any?>> = mutableListOf(), val added: MutableList<Map<String, Any?>> = mutableListOf())

    private val items = listOf(
        Item(WAITING, "A-2026-0018", "Petra Lang", "Heizestrich Neubau", "Birkenweg 4", "84034" to "Landshut", 142.0,
            "Wir bauen ein Einfamilienhaus und brauchen Estrich für Erd- und Obergeschoss. Die Fußbodenheizung wird im März verlegt.", 60 * 26, "inProgress", true,
            listOf("Projektart" to "Neubau", "Fußbodenheizung" to "Ja", "Stockwerk" to "Erdgeschoss und Obergeschoss"),
            listOf(mapOf("id" to DemoData.PDF, "name" to "Grundriss.pdf", "contentType" to "application/pdf", "sizeBytes" to 412_000)),
            mutableListOf(entry("statusChanged", 60 * 5, status = "inProgress", user = "Sabine Wagner"),
                entry("note", 60 * 5 - 1, "Preis erst nach der Besichtigung nennen.", user = "Sabine Wagner"),
                entry("messageToCustomer", 60 * 4, "Vielen Dank für Ihre Anfrage. Passt Ihnen ein Termin vor Ort am Dienstag um 10 Uhr?", user = "Sabine Wagner"),
                entry("customerMessage", 25, "Dienstag um 10 Uhr passt gut. Der Bauleiter ist auch da."))),
        Item(NEW, "A-2026-0019", "Markus Huber", "Estrich Garage", "Am Anger 12", "84028" to "Landshut", 38.5,
            "Zementestrich für eine Doppelgarage mit Gefälle zum Tor.", 42, "open", false, listOf("Projektart" to "Anbau")),
    )

    private fun entry(kind: String, minutesAgo: Long, text: String? = null, status: String? = null, user: String? = null): Map<String, Any?> =
        mapOf("id" to java.util.UUID.randomUUID().toString(), "kind" to kind, "text" to text, "status" to status, "userName" to user, "minutesAgo" to minutesAgo)

    private fun at(minutesAgo: Long) = ApiDate.format(Instant.now().minusSeconds(minutesAgo * 60))

    private fun summary(i: Item): Map<String, Any?> = mapOf("id" to i.id, "kind" to "inquiry", "number" to i.number, "source" to "website", "formName" to "Website",
        "callerName" to i.name, "callerPhone" to "0871 555 0199", "callerEmail" to "kunde@example.org", "subject" to i.subject, "notes" to i.notes,
        "inquiryStatus" to i.status, "areaSquareMeters" to i.area, "desiredStart" to LocalDate.now().plusWeeks(6).toString(), "siteStreet" to i.street,
        "sitePostalCode" to i.city.first, "siteCity" to i.city.second, "handledByName" to "Sabine Wagner", "calledAt" to at(i.minutesAgo), "awaitingReply" to i.waiting)

    private fun detail(i: Item): JsonObject = json("inquiry" to summary(i), "answers" to i.answers.map { mapOf("label" to it.first, "value" to it.second) },
        "entries" to (listOf(entry("received", i.minutesAgo)) + i.entries + i.added).map { it - "minutesAgo" + ("at" to at(it["minutesAgo"] as Long)) },
        "files" to i.files, "statusUrl" to "https://estrichone.example/anfrage/demo", "canMail" to true, "updateMails" to "on")

    fun handle(method: String, parts: List<String>, query: Map<String, String?>, body: JsonObject): Pair<Int, Any?> {
        val user = DemoData.USER_NAME
        if (parts.size == 1) return 200 to items.filter { query["open"] != "true" || it.status == "open" || it.status == "inProgress" }.map(::summary)
        val item = items.firstOrNull { it.id == parts[1] } ?: return 404 to json("code" to "NOT_FOUND", "detail" to "Nicht gefunden")
        val text = body.str("text")
        when (parts.getOrNull(2)) {
            "messages" -> { item.waiting = false; item.added += entry("messageToCustomer", 0, text, user = user) }
            "notes" -> item.added += entry("note", 0, text, user = user)
            "convert" -> return 422 to json("code" to "DEMO", "detail" to "Im Demomodus lassen sich Anfragen nicht in Bauakten übernehmen.")
            "status" -> {
                item.status = body.str("status") ?: item.status
                item.added += entry("statusChanged", 0, status = item.status, user = user)
                return 200 to json(*summary(item).toList().toTypedArray())
            }
        }
        return 200 to detail(item)
    }
}

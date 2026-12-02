package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class PortalTests {
    private val detailJson = """
        {"site":{"id":"s1","number":"2026-014","title":"EFH Muster","street":"Hauptstraße 1","postalCode":"84028","city":"Landshut",
         "latitude":48.53,"longitude":12.15,"validFrom":"2026-12-01","validUntil":null,
         "areas":{"plans":true,"documents":false,"info":true,"appointments":true,"photos":false,"upload":true,"messages":true},
         "nextAppointment":null,"newFiles":2,"unreadMessages":1,"endsInDays":3},
         "contacts":[{"role":"Bauleitung","name":"Anna Admin","phone":"0871 1","email":null}],
         "siteNotes":"Schlüssel beim Hausmeister","info":null,"appointments":[],
         "plans":[{"id":"f1","kind":"document","name":"Grundriss.pdf","contentType":"application/pdf","sizeBytes":1234,"caption":null,
         "folder":null,"createdAt":"2026-12-01T08:00:00.0000000+00:00","hasPreview":false,"own":false,"category":"plan","group":"Pläne","isNew":true}],
         "documents":[],"photos":[],"uploads":[],"messages":[{"id":"m1","fromOffice":false,"authorName":"P","text":"x","createdAt":"2026-12-01T09:00:00Z","readAt":"2026-12-01T10:00:00Z"}],
         "lastVisitAt":"2026-11-30T08:00:00Z"}
    """.trimIndent()

    @Test
    fun liestEineBaustelleDesPortals() {
        val detail = EstrichOneApi.json.decodeFromString(PortalSiteDetail.serializer(), detailJson)
        assertEquals("2026-014 EFH Muster", detail.site.heading)
        assertEquals("Hauptstraße 1, 84028 Landshut", detail.site.address)
        assertEquals("ab 01.12.2026", detail.site.period)
        assertTrue(detail.site.areas.upload)
        assertFalse(detail.site.areas.photos)
        assertEquals("Grundriss.pdf", detail.plans.single().name)
        assertTrue(detail.plans.single().isNew)
        assertTrue(detail.plans.single().isPdf)
        assertEquals(listOf("2 neue Dateien", "1 neue Antwort", "Freigabe endet in 3 Tagen"), detail.site.badges.map { it.text })
        assertEquals("gelesen", detail.messages.single().status)
        assertEquals(listOf("Pläne"), Portal.groupFiles(detail.allDocuments).map { it.name })
        assertTrue(Portal.matches(detail.plans.single(), "grund"))
        assertTrue(Portal.matches(detail.plans.single(), "PLÄNE"))
        assertFalse(Portal.matches(detail.plans.single(), "Dach"))
    }

    @Test
    fun aeltererServerOhneKennzeichen() {
        val json = detailJson.replace(",\"newFiles\":2,\"unreadMessages\":1,\"endsInDays\":3", "")
        assertTrue(EstrichOneApi.json.decodeFromString(PortalSiteDetail.serializer(), json).site.badges.isEmpty())
    }

    @Test
    fun kennzeichenBegruessungAgendaUndKalenderWieImWeb() {
        assertEquals(listOf("1 neue Datei", "Freigabe endet heute"), Portal.badges(1, 0, 0).map { it.text })
        assertEquals(listOf("2 neue Antworten", "Freigabe endet morgen"), Portal.badges(0, 2, 1).map { it.text })
        assertEquals("Guten Morgen, Paul Kachel", Portal.greeting("Paul Kachel", 8))
        assertEquals("Guten Tag, Paul Kachel", Portal.greeting("Paul Kachel", 14))
        assertEquals("Guten Abend, Paul Kachel", Portal.greeting("Paul Kachel", 20))
        assertEquals("Heute, 02.12.2026", Portal.agendaDay("2026-12-02", "2026-12-02"))
        assertEquals("Morgen, 01.01.2027", Portal.agendaDay("2027-01-01", "2026-12-31"))
        assertEquals("Mo. 07.12.2026", Portal.agendaDay("2026-12-07", "2026-12-02"))
        assertEquals("ganztägig (bis 09.12.2026)", Portal.appointmentTime(PortalAppointment("a", "2026-12-07", "2026-12-09", null, null, "x")))
        assertEquals("07:30 bis 16:00 Uhr", Portal.appointmentTime(PortalAppointment("a", "2026-12-07", null, "07:30:00", "16:00:00", "x")))
        assertEquals("portal/appointments.ics", Portal.calendarPath())
        assertEquals("portal/sites/s/appointments.ics", Portal.calendarPath("s"))
        val own = PortalFile("u", "document", "Aufmaß.pdf", "application/pdf", 1, createdAt = "2026-12-01T08:00:00Z", own = true, group = "Meine Uploads")
        val other = PortalFile("o", "document", "b.pdf", "application/pdf", 1, createdAt = "2026-12-01T08:00:00Z", group = "Statik")
        val plan = PortalFile("p", "document", "a.pdf", "application/pdf", 1, createdAt = "2026-12-01T08:00:00Z", group = "Pläne")
        assertEquals(listOf("Pläne", "Statik", "Meine Uploads"), Portal.groupFiles(listOf(own, other, plan)).map { it.name })
    }

    @Test
    fun texteWieImWeb() {
        assertEquals("unbefristet", Portal.periodText(null, null))
        assertEquals("01.12.2026 bis 31.01.2027", Portal.periodText("2026-12-01", "2027-01-31"))
        val single = PortalAppointment("a", "2026-12-07", null, "07:30:00", "16:00:00", "x")
        assertEquals("Mo. 07.12.2026, 07:30 bis 16:00 Uhr", single.text)
        val multi = PortalAppointment("b", "2026-12-07", "2026-12-09", "07:30:00", null, "x")
        assertEquals("07.12.2026 bis 09.12.2026, ab 07:30 Uhr", multi.text)
        assertTrue(multi.isUpcoming("2026-12-09"))
        assertFalse(multi.isUpcoming("2026-12-10"))
        assertEquals("portal/sites/s/files/f/content", Portal.filePath("s", "f"))
    }

    @Test
    fun portalkontoAusDerAnmeldung() {
        val old = EstrichOneApi.json.decodeFromString(UserSummary.serializer(), """{"id":"u","displayName":"a","userName":"a","email":null}""")
        assertFalse(old.isPortal)
        val portal = EstrichOneApi.json.decodeFromString(UserSummary.serializer(), """{"id":"u","displayName":"a","userName":"a","email":null,"isPortalUser":true}""")
        assertTrue(portal.isPortal)
    }
}

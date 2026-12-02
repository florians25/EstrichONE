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
         "nextAppointment":null},
         "contacts":[{"role":"Bauleitung","name":"Anna Admin","phone":"0871 1","email":null}],
         "siteNotes":"Schlüssel beim Hausmeister","info":null,"appointments":[],
         "plans":[{"id":"f1","kind":"document","name":"Grundriss.pdf","contentType":"application/pdf","sizeBytes":1234,"caption":null,
         "folder":null,"createdAt":"2026-12-01T08:00:00.0000000+00:00","hasPreview":false,"own":false}],
         "documents":[],"photos":[],"uploads":[],"messages":[]}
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

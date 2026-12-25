package com.beshkan.app.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class IspProfileCatalogTest {
    @Test
    fun mapsAllFifteenIranianIspsByAsnAndMccMnc() {
        assertEquals(15, IspProfileCatalog.profiles.size)
        assertEquals("mci", IspProfileCatalog.mapAsnOrOrg(197207, "").id)
        assertEquals("irancell", IspProfileCatalog.mapAsnOrOrg(44244, "").id)
        assertEquals("rightel", IspProfileCatalog.mapAsnOrOrg(57218, "").id)
        assertEquals("sabanet", IspProfileCatalog.mapAsnOrOrg(39501, "").id)
        assertEquals("sabanet", IspProfileCatalog.mapAsnOrOrg(48159, "").id)
        assertEquals("tci", IspProfileCatalog.mapAsnOrOrg(58224, "").id)
        assertEquals("shatel", IspProfileCatalog.mapAsnOrOrg(31549, "").id)
        assertEquals("asiatech", IspProfileCatalog.mapAsnOrOrg(43754, "").id)
        assertEquals("hiweb", IspProfileCatalog.mapAsnOrOrg(56402, "").id)
        assertEquals("pishgaman", IspProfileCatalog.mapAsnOrOrg(49100, "").id)
        assertEquals("fanava", IspProfileCatalog.mapAsnOrOrg(41881, "").id)
        assertEquals("respina", IspProfileCatalog.mapAsnOrOrg(42337, "").id)
        assertEquals("afranet", IspProfileCatalog.mapAsnOrOrg(25184, "").id)
        assertEquals("mobinnet", IspProfileCatalog.mapAsnOrOrg(50810, "").id)
        assertEquals("zitel", IspProfileCatalog.mapAsnOrOrg(206065, "").id)

        assertEquals("mci", IspProfileCatalog.mapMccMnc("43211", "").id)
        assertEquals("irancell", IspProfileCatalog.mapMccMnc("43235", "").id)
        assertEquals("rightel", IspProfileCatalog.mapMccMnc("43220", "").id)
    }

    @Test
    fun ordersStrategiesForIspProperly() {
        val mci = IspProfileCatalog.orderedStrategiesForIsp("mci", isCellular = true, lastWorkingId = "")
        assertEquals("ir-cellular-tlsrec", mci.first().id)

        val saba = IspProfileCatalog.orderedStrategiesForIsp("sabanet", isCellular = false, lastWorkingId = "")
        assertEquals("ir-xray-frag-tls", saba.first().id)
        assertNotNull(saba.first().xrayFragment)
        assertEquals("ir-sabanet-tlsminor", saba[1].id)

        val shatel = IspProfileCatalog.orderedStrategiesForIsp("shatel", isCellular = false, lastWorkingId = "")
        assertEquals("ir-home-shatel", shatel.first().id)
        assertTrue(shatel.size == 19)
    }
}
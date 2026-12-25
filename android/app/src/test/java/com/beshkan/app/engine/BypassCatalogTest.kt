package com.beshkan.app.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class BypassCatalogTest {
    @Test
    fun strategiesAndSocialParity() {
        assertEquals(12, BypassCatalog.iranStrategies.size)
        assertEquals(19, BypassCatalog.socialPresets.size)
        val cellQueue = BypassCatalog.orderedStrategies(isCellular = true, lastWorkingId = "")
        assertTrue(cellQueue.first().cellularFriendly)
        val wifiQueue = BypassCatalog.orderedStrategies(isCellular = false, lastWorkingId = "")
        assertEquals("ir-universal", wifiQueue.first().id)
        val remembered = BypassCatalog.orderedStrategies(isCellular = true, lastWorkingId = "ir-tdlte")
        assertEquals("ir-tdlte", remembered.first().id)
    }

    @Test
    fun irDirectExclusionsMatch() {
        assertTrue(BypassCatalog.isExcludedDirectDomain("shaparak.ir"))
        assertTrue(BypassCatalog.isExcludedDirectDomain("api.digikala.com"))
        assertTrue(BypassCatalog.isExcludedDirectDomain("www.aparat.com"))
        assertTrue(BypassCatalog.isExcludedDirectDomain("bank.ir"))
        assertFalse(BypassCatalog.isExcludedDirectDomain("www.youtube.com"))
        assertFalse(BypassCatalog.isExcludedDirectDomain("web.telegram.org"))
    }
}

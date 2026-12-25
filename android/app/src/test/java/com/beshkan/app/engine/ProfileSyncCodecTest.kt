package com.beshkan.app.engine

import com.beshkan.app.model.AppSettings
import com.beshkan.app.model.ThemeMode
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ProfileSyncCodecTest {
    @Test
    fun compactAndJsonRoundTrip() {
        val settings = AppSettings(
            themeMode = ThemeMode.DARK,
            titleBarHex = "#1E2430",
            mainBackgroundHex = "#14161B",
            sidebarHex = "#1B1E26",
            controlSurfaceHex = "#232732",
            accentTextHex = "#38BDF8",
            handSkinHex = "#FFCC4D",
            language = "en",
            fontScale = 1.15f,
            fontFamilyName = "Sans-Serif",
            soundEnabled = false,
            discordEnabled = true,
            selectedGameIds = listOf("valorant", "steam"),
            selectedSocialIds = listOf("youtube", "telegram", "spotify")
        )
        val profile = ProfileSyncCodec.fromSettings(settings, listOf("example.com"))
        val code = ProfileSyncCodec.encodeCompact(profile)
        assertTrue(code.startsWith(ProfileSyncCodec.PREFIX))
        val decoded = ProfileSyncCodec.decode(code)
        assertNotNull(decoded)
        assertEquals(ThemeMode.DARK, decoded!!.themeMode)
        assertEquals("en", decoded.language)
        assertEquals(1.15f, decoded.fontScale, 0.001f)
        assertEquals(listOf("valorant", "steam"), decoded.selectedGameIds)
        assertEquals(listOf("youtube", "telegram", "spotify"), decoded.selectedSocialIds)
        assertEquals(listOf("example.com"), decoded.customDomains)

        val decodedJson = ProfileSyncCodec.decode(ProfileSyncCodec.toJson(profile))
        assertNotNull(decodedJson)
        assertEquals("#FFCC4D", decodedJson!!.handSkinHex)
    }

    @Test
    fun desktopSyncVectorDecodesCleanly() {
        val desktopVector = "BSK1:HY3LDoIwEEX_Zdw2xLaIpktAvsCdcVGhRZM-CC1EYvx3Z1jNybl3Zr6wguIMst9HD-oOB34VpTwCQyp5xeudarQVkZDiLAWRvNRtdyHquqYpW3gwcDqMoMAE1Dbh0YKfkCy6m35Fr9GnMICy2iXDYMCXeV6QRvq9ahdnHTK1stGeTiYKtrjk5WnQZ-PMOGOEyRTz225U6gdqmY_2kzNFH3Hz9wc"
        val decoded = ProfileSyncCodec.decode(desktopVector)
        assertNotNull(decoded)
        assertEquals(ThemeMode.DARK, decoded!!.themeMode)
        assertEquals("en", decoded.language)
        assertEquals(1.15f, decoded.fontScale, 0.001f)
        assertEquals("Tahoma", decoded.fontFamilyName)
        assertEquals(listOf("valorant", "steam"), decoded.selectedGameIds)
        assertEquals(listOf("youtube", "telegram", "spotify"), decoded.selectedSocialIds)
        assertEquals(listOf("example.com"), decoded.customDomains)
    }

    @Test
    fun cleanFirstLaunchDefaults() {
        val fresh = AppSettings()
        assertEquals("fa", fresh.language)
        assertEquals(1.0f, fresh.fontScale, 0.001f)
        assertEquals("", fresh.fontFamilyName)
        assertTrue(fresh.discordEnabled)
        assertTrue(fresh.selectedGameIds.isEmpty())
        assertTrue(fresh.selectedSocialIds.isEmpty())
    }
}

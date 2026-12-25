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
        val desktopVector = "BSK1:TZDLboMwEEX_ZdhSgnkkyKsGUhatlEhNdlUWLphHCxhhkxJF_HvHBNrICx_fmXvt8Q0uQIkJqp62BOgHGOTF8VwbTCSPrEk4UYjqWpPjOhvX0eQG4S4ONMVxFHk7OJtQsSYHCrxBOZMYahEfKUPtxApRM9RlkwLNWCW5CSleqboeKdd3X1glOtYo3aU4q3Wk1IWr6FX_yVFXvOJ5hyWstEKV2VU3Janu4gOr24pbiZicCV_CmfyjEp_SDk96gnZA0w3K9C4RlBrEvUj5VpeRj4fo7ejjoceDFMm39OlqRZyNZeMilNiBHRh3x2j-ZzkPWeGcdXo_vG73c5bqxBdrMKtlUj6rznp4O_U817g7RxyjlNpdJyVai59lkCJbqM3m7xx_AQ"
        val decoded = ProfileSyncCodec.decode(desktopVector)
        assertNotNull(decoded)
        assertEquals(ThemeMode.DARK, decoded!!.themeMode)
        assertEquals("en", decoded.language)
        assertEquals(1.15f, decoded.fontScale, 0.001f)
        assertEquals("Tahoma", decoded.fontFamilyName)
        assertEquals(listOf("valorant", "steam"), decoded.selectedGameIds)
        assertEquals(listOf("youtube", "telegram", "spotify"), decoded.selectedSocialIds)
        assertEquals(listOf("example.com"), decoded.customDomains)
        assertTrue(decoded.customProxyEnabled)
        assertTrue(decoded.proxyAutoSwitch)
        assertEquals("px-2", decoded.activeProxyId)
        assertEquals(2, decoded.proxyConfigs.size)
        assertEquals("SOCKS5", decoded.proxyConfigs[0].protocolLabel)
        assertEquals("NodeB", decoded.proxyConfigs[1].name)
        assertEquals("mci", decoded.selectedIspId)
        assertTrue(decoded.smartHybridTunnelEnabled)
        assertTrue(decoded.autoFailoverToTunnel)
        assertTrue(!decoded.publicFallbackEnabled)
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
        assertTrue(!fresh.customProxyEnabled)
        assertTrue(!fresh.proxyAutoSwitch)
        assertTrue(fresh.proxyConfigs.isEmpty())
    }
}

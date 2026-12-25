package com.beshkan.app.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class UpdateServiceTest {
    @Test
    fun compareVersionsWorks() {
        assertTrue(UpdateService.compareVersions("0.3.0", "0.2.1") > 0)
        assertEquals(0, UpdateService.compareVersions("0.2.1", "0.2.1"))
        assertTrue(UpdateService.compareVersions("0.2.0", "0.2.1") < 0)
    }

    @Test
    fun parseReleaseSelectsBeshkanApk() {
        val sample = """
            {
              "tag_name": "v0.3.0",
              "draft": false,
              "prerelease": false,
              "body": "# Beshkan\n- Faster cellular bypass",
              "assets": [
                {"name": "BeshkanSetup.exe", "size": 1000, "browser_download_url": "https://github.com/arshiatxd/beshkan/releases/download/v0.3.0/BeshkanSetup.exe"},
                {"name": "Beshkan-v0.3.0-android.apk", "size": 5000, "browser_download_url": "https://github.com/arshiatxd/beshkan/releases/download/v0.3.0/Beshkan-v0.3.0-android.apk"}
              ]
            }
        """.trimIndent()
        val info = UpdateService.parseRelease(sample, "0.2.1")
        assertNotNull(info)
        assertEquals("0.3.0", info!!.version)
        assertTrue(info.downloadUrl.endsWith(".apk"))
        assertNull(UpdateService.parseRelease(sample, "0.3.0"))
    }
}

package com.beshkan.app.service

import android.app.PendingIntent
import android.content.Intent
import android.net.VpnService
import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import com.beshkan.app.MainActivity
import com.beshkan.app.model.ConnectionPhase

class BeshkanTileService : TileService() {
    override fun onStartListening() {
        super.onStartListening()
        syncTile()
    }

    override fun onClick() {
        super.onClick()
        val state = BeshkanVpnService.uiState.value
        if (state.phase == ConnectionPhase.CONNECTED || state.phase == ConnectionPhase.CONNECTING) {
            startService(Intent(this, BeshkanVpnService::class.java).apply { action = BeshkanVpnService.ACTION_DISCONNECT })
            syncTile(Tile.STATE_INACTIVE, "Beshkan")
            return
        }

        val prepare = VpnService.prepare(this)
        if (prepare != null) {
            val launch = Intent(this, MainActivity::class.java).apply { addFlags(Intent.FLAG_ACTIVITY_NEW_TASK) }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
                startActivityAndCollapse(PendingIntent.getActivity(this, 1, launch, PendingIntent.FLAG_IMMUTABLE))
            } else {
                @Suppress("DEPRECATION")
                startActivityAndCollapse(launch)
            }
            return
        }

        val startIntent = Intent(this, BeshkanVpnService::class.java).apply { action = BeshkanVpnService.ACTION_CONNECT }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            startForegroundService(startIntent)
        } else {
            startService(startIntent)
        }
        syncTile(Tile.STATE_ACTIVE, "Connecting...")
    }

    private fun syncTile(overrideState: Int? = null, overrideSubtitle: String? = null) {
        val tile = qsTile ?: return
        val s = BeshkanVpnService.uiState.value
        tile.state = overrideState ?: when (s.phase) {
            ConnectionPhase.CONNECTED, ConnectionPhase.CONNECTING -> Tile.STATE_ACTIVE
            else -> Tile.STATE_INACTIVE
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            tile.subtitle = overrideSubtitle ?: when (s.phase) {
                ConnectionPhase.CONNECTED -> if (s.latencyMs > 0) "${s.latencyMs} ms" else "Connected"
                ConnectionPhase.CONNECTING -> "Connecting"
                else -> "Ready"
            }
        }
        tile.updateTile()
    }
}

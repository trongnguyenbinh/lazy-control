package io.github.hlgaukll.lazycontrol.ring

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.BatteryManager
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import kotlinx.coroutines.awaitCancellation

internal class BatteryWatch(private val context: Context, private val phone: ManagedPhone) : BroadcastReceiver() {
    suspend fun run() {
        try {
            context.registerReceiver(this, IntentFilter(Intent.ACTION_BATTERY_CHANGED))?.let(::tell)
            awaitCancellation()
        } finally {
            context.unregisterReceiver(this)
            phone.batteryChanged(null)
        }
    }

    override fun onReceive(context: Context, intent: Intent) = tell(intent)

    private fun tell(intent: Intent) = phone.batteryChanged(
        BatteryLevel.of(
            intent.getIntExtra(BatteryManager.EXTRA_LEVEL, UNKNOWN),
            intent.getIntExtra(BatteryManager.EXTRA_SCALE, UNKNOWN),
            intent.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0)
        )
    )

    private companion object {
        const val UNKNOWN = -1
    }
}

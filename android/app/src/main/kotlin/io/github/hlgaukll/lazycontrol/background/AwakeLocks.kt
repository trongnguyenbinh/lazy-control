package io.github.hlgaukll.lazycontrol.background

import android.net.wifi.WifiManager
import android.os.PowerManager

class AwakeLocks(power: PowerManager, wifi: WifiManager) {
    private val processor = power.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, NAME).apply { setReferenceCounted(false) }

    @Suppress("DEPRECATION")
    private val radio = wifi.createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, NAME).apply { setReferenceCounted(false) }

    fun hold(limit: Long) {
        processor.acquire(limit)
        radio.acquire()
    }

    fun release() {
        if (processor.isHeld) processor.release()
        if (radio.isHeld) radio.release()
    }

    private companion object {
        const val NAME = "LazyControl:transfer"
    }
}

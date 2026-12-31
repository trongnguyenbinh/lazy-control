package io.github.hlgaukll.lazycontrol.background

import android.net.wifi.WifiManager

class QuickRadio(wifi: WifiManager) {
    private val lock = wifi.createWifiLock(WifiManager.WIFI_MODE_FULL_LOW_LATENCY, NAME).apply { setReferenceCounted(false) }

    fun setOn(isOn: Boolean) {
        if (isOn) lock.acquire() else if (lock.isHeld) lock.release()
    }

    private companion object {
        const val NAME = "LazyControl:remote"
    }
}

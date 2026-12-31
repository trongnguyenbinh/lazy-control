package io.github.hlgaukll.lazycontrol.network

import android.net.wifi.WifiManager
import java.net.InetSocketAddress
import java.net.MulticastSocket
import java.net.SocketAddress

internal class LockedMulticastSocket(private val lock: WifiManager.MulticastLock) : MulticastSocket(null as SocketAddress?) {
    fun listenOn(port: Int) {
        lock.setReferenceCounted(false)
        lock.acquire()
        reuseAddress = true
        bind(InetSocketAddress(port))
    }

    override fun close() {
        super.close()
        lock.release()
    }
}

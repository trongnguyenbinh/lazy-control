package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

internal class Discovery(
    private val sockets: NetworkSockets,
    private val nearby: NearbyList,
    private val times: LinkTimes,
    private val announcement: () -> Announcement
) {
    suspend fun run(): Unit = coroutineScope {
        launch {
            while (true) {
                delay(EXPIRE_INTERVAL)
                nearby.expire(times.forget)
            }
        }
        while (true) {
            try {
                sockets.openDiscovery()?.use { use(it) }
            } catch (_: IOException) {
                nearby.clear()
            }
            delay(times.announce)
        }
    }

    private suspend fun use(port: DiscoveryPort): Unit = coroutineScope {
        launch {
            while (true) {
                blocking(port) { port.send(announcement().write()) }
                delay(times.announce)
            }
        }
        while (true) {
            val datagram = blocking(port) { port.receive() }
            Announcement.read(datagram.content)?.let { nearby.hear(it, datagram.host, datagram.isDirect) }
        }
    }

    private companion object {
        const val EXPIRE_INTERVAL = 1_000L
    }
}

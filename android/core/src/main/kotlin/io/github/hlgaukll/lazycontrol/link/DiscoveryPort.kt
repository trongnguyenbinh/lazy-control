package io.github.hlgaukll.lazycontrol.link

import java.io.Closeable

class Datagram(val content: ByteArray, val host: String, val isDirect: Boolean = false)

interface DiscoveryPort : Closeable {
    fun send(datagram: ByteArray)

    fun receive(): Datagram
}

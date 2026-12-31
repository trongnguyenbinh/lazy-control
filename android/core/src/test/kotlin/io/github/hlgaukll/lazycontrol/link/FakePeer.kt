package io.github.hlgaukll.lazycontrol.link

import java.io.Closeable
import java.io.IOException
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.withTimeout
import kotlinx.coroutines.withTimeoutOrNull

class FakePeer(val identity: Identity, private val version: Int = 4, private val kind: DeviceKind = DeviceKind.PC) : Closeable {
    private val tls = SecureSockets(identity)
    private val open = mutableListOf<Closeable>()
    val session = "00112233445566778899aabbccddeeff"

    internal fun dial(port: Int): Connection {
        val raw = Socket().also { open += it }
        raw.connect(InetSocketAddress(LoopbackSockets.loopback, port), 2_000)
        return Connection(raw, tls.secure(raw, isClient = true)) { System.nanoTime() / 1_000_000 }
    }

    fun listen(): ServerSocket = ServerSocket(0, 50, LoopbackSockets.loopback).also { open += it }

    internal fun accept(server: ServerSocket): Connection {
        val raw = server.accept().also { open += it }
        return Connection(raw, tls.secure(raw, isClient = false)) { System.nanoTime() / 1_000_000 }
    }

    fun hello(purpose: Purpose, token: String = if (purpose == Purpose.PAIR) "" else session, look: Int? = null) =
        Message(MessageType.HELLO, Hello(version, "Desk", purpose, token, kind, look).write())

    internal suspend fun openSession(port: Int): Connection {
        val control = dial(port)
        control.send(hello(Purpose.SESSION))
        check(control.readHello().session == session)
        val data = dial(port)
        data.send(hello(Purpose.DATA))
        check(data.readHello().purpose == Purpose.DATA)
        return control
    }

    override fun close() = open.forEach { it.close() }
}

internal suspend fun Connection.isRefused(limit: Long = 5_000): Boolean {
    val hasEnded = withTimeoutOrNull(limit) {
        try {
            read(MessageType.entries.toSet())
            false
        } catch (_: IOException) {
            isActive
        }
    }
    return hasEnded == true
}

internal suspend fun Connection.next(type: MessageType): Message = withTimeout(5_000) {
    var message = read(MessageType.entries.toSet())
    while (message.type != type) message = read(MessageType.entries.toSet())
    message
}

internal suspend fun Connection.collect(time: Long): List<MessageType> {
    val types = mutableListOf<MessageType>()
    try {
        withTimeout(time) { while (true) types += read(MessageType.entries.toSet()).type }
    } catch (_: Exception) {
        delay(1)
    }
    return types
}

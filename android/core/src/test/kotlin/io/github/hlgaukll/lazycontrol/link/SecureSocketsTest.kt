package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import java.net.ServerSocket
import java.net.Socket
import java.security.cert.X509Certificate
import java.util.concurrent.CompletableFuture
import java.util.concurrent.ExecutionException
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLException
import javax.net.ssl.SSLSocket
import javax.net.ssl.TrustManager
import javax.net.ssl.X509TrustManager
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class SecureSocketsTest {
    @Test
    fun `nothing below TLS 1_2 is chosen, also when nothing else is there`() {
        assertArrayEquals(arrayOf("TLSv1.3", "TLSv1.2"), SecureSockets.protocolsOf(arrayOf("SSLv3", "TLSv1", "TLSv1.1", "TLSv1.2", "TLSv1.3")))
        assertArrayEquals(arrayOf("TLSv1.2"), SecureSockets.protocolsOf(arrayOf("TLSv1.1", "TLSv1.2")))
        assertThrows(SSLException::class.java) { SecureSockets.protocolsOf(arrayOf("SSLv3", "TLSv1", "TLSv1.1")) }
        assertThrows(SSLException::class.java) { SecureSockets.protocolsOf(emptyArray()) }
    }

    @Test
    fun `both directions offer only TLS 1_2 and 1_3 and show both certificates`() = connected { dialed, accepted ->
        listOf(dialed, accepted).forEach { assertEquals(setOf("TLSv1.2", "TLSv1.3"), it.enabledProtocols.toSet()) }
        assertEquals(TestIdentities.higher.id, DeviceId.of(dialed.session.peerCertificates.first()))
        assertEquals(TestIdentities.lower.id, DeviceId.of(accepted.session.peerCertificates.first()))
    }

    @Test
    fun `a caller without a certificate is refused`() {
        ServerSocket(0, 1, LoopbackSockets.loopback).use { server ->
            val accepting = CompletableFuture.supplyAsync {
                server.accept().use { SecureSockets(TestIdentities.higher).secure(it, isClient = false) }
            }
            Socket(LoopbackSockets.loopback, server.localPort).use { raw ->
                val context = SSLContext.getInstance("TLS").apply { init(null, arrayOf<TrustManager>(Anyone), null) }
                val caller = context.socketFactory.createSocket(raw, "127.0.0.1", raw.port, true) as SSLSocket
                try {
                    caller.startHandshake()
                    caller.inputStream.read()
                } catch (_: IOException) {
                    raw.close()
                }
            }
            val failure = assertThrows(ExecutionException::class.java) { accepting.get(5, TimeUnit.SECONDS) }
            assertTrue(failure.cause is SSLException, failure.cause.toString())
        }
    }

    private fun connected(check: (SSLSocket, SSLSocket) -> Unit) {
        ServerSocket(0, 1, LoopbackSockets.loopback).use { server ->
            val accepting = CompletableFuture.supplyAsync { SecureSockets(TestIdentities.higher).secure(server.accept(), isClient = false) }
            SecureSockets(TestIdentities.lower).secure(Socket(LoopbackSockets.loopback, server.localPort), isClient = true).use { dialed ->
                accepting.get(5, TimeUnit.SECONDS).use { check(dialed, it) }
            }
        }
    }

    private object Anyone : X509TrustManager {
        override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = Unit
        override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) = Unit
        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
    }
}

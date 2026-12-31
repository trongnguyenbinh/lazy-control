package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.*
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class RealLinkTest {
    private inner class Device(scope: kotlinx.coroutines.CoroutineScope, identity: Identity, val other: Identity, hub: DiscoveryHub) {
        val sockets = LoopbackSockets(hub)
        val folder = MemoryFolder()
        val link: Link = Link(
            identity, { "Phone" }, MemoryStore(listOf(KnownPc(other.id, "O", getsFiles = true, sendsFiles = true))), sockets,
            { System.nanoTime() / 1_000_000 }, TransferHandler { transfers }, quick
        )
        val transfers: Transfers = Transfers(scope, link.known, link.filesOn, link::send, folder)
        val job = scope.launch { link.run() }

        init {
            link.setFiles(true)
        }

        fun state() = "states " + transfers.view.value.transfers.map { listOf(it.isIncoming, it.state, it.doneBytes, it.problem) } + link.connected.value + transfers.view.value.receivers.size

        suspend fun ready() = transfers.view.first { other.id in it.receivers }
    }

    @Test
    fun `files go both ways over real connections that break`() = transferTest(25_000) {
        val hub = DiscoveryHub()
        val a = Device(this, TestIdentities.lower, TestIdentities.higher, hub)
        val b = Device(this, TestIdentities.higher, TestIdentities.lower, hub)
        a.ready()
        b.ready()
        val large = contentOf(40_000_000, 5)
        val other = contentOf(30_000_000, 6)
        a.transfers.send(b.other.id.let { TestIdentities.higher.id }, MemorySource.of("a.bin" to large))
        b.transfers.send(TestIdentities.lower.id, MemorySource.of("b.bin" to other))
        launch {
            repeat(4) {
                kotlinx.coroutines.delay(5_000)
                for (d in listOf(a, b)) println(d.state())
            }
        }
        repeat(2) { round ->
            b.transfers.view.first { view -> view.transfers.any { it.isIncoming && it.doneBytes > round * 8_000_000L } }
            a.sockets.cut()
            b.sockets.cut()
            println("cut at ${b.transfers.view.value.transfers.map { it.doneBytes }}")
        }
        b.transfers.view.first { view -> view.transfers.size == 2 && view.transfers.all { it.state == TransferState.DONE } }
        a.transfers.view.first { view -> view.transfers.all { it.state == TransferState.DONE } }
        assertEquals(mapOf("a.bin" to sha256(large)), b.folder.published)
        assertEquals(mapOf("b.bin" to sha256(other)), a.folder.published)
        a.job.cancelAndJoin()
        b.job.cancelAndJoin()
    }
}

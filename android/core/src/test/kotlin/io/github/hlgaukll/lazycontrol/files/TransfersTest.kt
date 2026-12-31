package io.github.hlgaukll.lazycontrol.files

import java.io.IOException
import java.nio.ByteBuffer
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class TransfersTest {
    private class Pair(scope: CoroutineScope, pcFolder: ReceivingFolder = MemoryFolder()) {
        val phone = TestDevice(scope, PC)
        val pc = TestDevice(scope, PHONE, pcFolder)
        val wire = Wire(scope, phone, pc)

        suspend fun connected() = apply {
            wire.connect()
            phone.transfers.view.first { PC in it.receivers }
            pc.transfers.view.first { PHONE in it.receivers }
        }
    }

    private val large = contentOf(5_000_001, 3)
    private val small = contentOf(10, 4)

    @Test
    fun `files arrive with the same content in both directions`() = transferTest {
        val pair = Pair(this).connected()
        val toPc = MemorySource.of("a.bin" to large, "b.txt" to small, "empty" to ByteArray(0))
        val toPhone = MemorySource.of("c.bin" to large)
        assertEquals(SendResult.STARTED, pair.phone.transfers.send(PC, toPc))
        assertEquals(SendResult.STARTED, pair.pc.transfers.send(PHONE, toPhone))
        val sent = pair.phone.transfer { it.state == TransferState.DONE && !it.isIncoming }
        val received = pair.phone.transfer { it.state == TransferState.DONE && it.isIncoming }
        pair.pc.transfer { it.state == TransferState.DONE && it.isIncoming }
        assertEquals(
            mapOf(
                "a.bin" to sha256(large),
                "b.txt" to sha256(small),
                "empty" to "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
            ),
            pair.pc.memory.published
        )
        assertEquals(mapOf("c.bin" to sha256(large)), pair.phone.memory.published)
        assertEquals(1_600_000_000_000, pair.pc.memory.modifiedOf("a.bin"))
        assertEquals(5_000_011, sent.doneBytes)
        assertEquals(5_000_011, sent.totalBytes)
        assertEquals(3, sent.count)
        assertEquals("a.bin", sent.name)
        assertEquals(5_000_001, received.doneBytes)
        until { toPc.isClosed && toPhone.isClosed }
    }

    @Test
    fun `the sender sees the progress while it sends`() = transferTest {
        val pair = Pair(this).connected()
        val start = CompletableDeferred<Unit>()
        val gate = CompletableDeferred<Unit>()
        val source = MemorySource.of("a.bin" to large)
        pair.phone.transfers.send(PC, object : FileSource by source {
            override suspend fun read(entry: Int, position: Long, target: ByteBuffer) {
                start.await()
                if (position >= 2_097_152) gate.await()
                source.read(entry, position, target)
            }
        })
        pair.phone.awaitState(TransferState.RUNNING)
        delay(300)
        start.complete(Unit)
        assertEquals(TransferState.RUNNING, pair.phone.transfer { it.doneBytes == 2_097_152L }.state)
        gate.complete(Unit)
        pair.phone.awaitState(TransferState.DONE)
    }

    @Test
    fun `a folder arrives with its content and its empty folders`() = transferTest {
        val pair = Pair(this).connected()
        val source = MemorySource(
            "Trip", 1,
            listOf(
                SourceEntry("Trip", isFolder = true, size = null, modified = 7),
                SourceEntry("one.jpg", isFolder = false, size = 10, modified = null, folder = 0),
                SourceEntry("Day 1", isFolder = true, size = null, modified = 7, folder = 0),
                SourceEntry("two.jpg", isFolder = false, size = 5_000_001, modified = 8, folder = 2),
                SourceEntry("Empty", isFolder = true, size = null, modified = 7, folder = 0)
            ),
            mapOf(1 to small, 3 to large)
        )
        pair.phone.transfers.send(PC, source)
        pair.pc.awaitState(TransferState.DONE)
        assertEquals(mapOf("Trip/one.jpg" to sha256(small), "Trip/Day 1/two.jpg" to sha256(large)), pair.pc.memory.published)
        assertEquals(listOf("Trip/Empty"), pair.pc.memory.folders)
        assertEquals(1_700_000_000_000, pair.pc.memory.modifiedOf("Trip/one.jpg"))
    }

    @Test
    fun `an empty folder that cannot be created is named and the transfer is done`() = transferTest {
        val pair = Pair(this).connected()
        pair.pc.memory.refusesFolders = true
        pair.phone.transfers.send(PC, MemorySource("New", 1, listOf(SourceEntry("New", true, null, 7)), emptyMap()))
        assertEquals(listOf("New"), pair.pc.awaitState(TransferState.DONE).missing)
    }

    @Test
    fun `files that cannot be sent are left out and named`() = transferTest {
        val pair = Pair(this).connected()
        val long = "x".repeat(255)
        val entries = listOf(
            SourceEntry("cloud.doc", isFolder = false, size = null, modified = 7),
            SourceEntry(long, isFolder = true, size = null, modified = 7),
            SourceEntry(long, isFolder = true, size = null, modified = 7, folder = 1),
            SourceEntry(long, isFolder = true, size = null, modified = 7, folder = 2),
            SourceEntry(long, isFolder = true, size = null, modified = 7, folder = 3),
            SourceEntry("deep", isFolder = true, size = null, modified = 7, folder = 4),
            SourceEntry("deeper.txt", isFolder = false, size = 10, modified = 7, folder = 5),
            SourceEntry("CON.txt", isFolder = false, size = 10, modified = 7)
        )
        pair.phone.transfers.send(PC, MemorySource("cloud.doc", 3, entries, mapOf(7 to small)))
        val sent = pair.phone.awaitState(TransferState.DONE)
        assertEquals(listOf("cloud.doc", "deep", "deeper.txt"), sent.missing)
        assertEquals(mapOf("_CON.txt" to sha256(small)), pair.pc.memory.published)
    }

    @Test
    fun `nothing is offered when no file can be sent`() = transferTest {
        val pair = Pair(this).connected()
        pair.phone.transfers.send(PC, MemorySource("cloud.doc", 1, listOf(SourceEntry("cloud.doc", false, null, 7)), emptyMap()))
        assertEquals(TransferProblem.FilesMissing, pair.phone.awaitState(TransferState.FAILED).problem)
        assertEquals(emptyList<String>(), pair.phone.sent.toList())
    }

    @Test
    fun `a file above 4 GB arrives without being held in memory`() = transferTest(180_000) {
        val folder = CheckingFolder()
        val pair = Pair(this, folder).connected()
        pair.phone.transfers.send(PC, GeneratedSource(4_294_967_301))
        val received = pair.pc.awaitState(TransferState.DONE)
        assertEquals(4_294_967_301, received.doneBytes)
        assertEquals(4_294_967_301, folder.bytes)
        assertEquals(0, folder.wrongPieces)
        assertTrue(folder.isPublished)
    }

    @Test
    fun `a pause on either side stops the transfer and going on ends it`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 2
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        val waiting = pair.pc.transfer { it.state == TransferState.WAITING && it.doneBytes > 0 }
        val sent = pair.phone.transfer { true }
        pair.phone.transfers.pause(sent.number)
        assertFalse(pair.pc.awaitState(TransferState.PAUSED).isPausedHere)
        pair.pc.transfers.pause(waiting.number)
        assertTrue(pair.pc.transfer { it.isPausedHere }.state == TransferState.PAUSED)
        pair.wire.closeFiles()
        pair.wire.allowedPieces = 100
        pair.wire.openFiles()
        pair.pc.transfers.resume(waiting.number)
        until { pair.pc.sent.last() == "running" }
        val paused = pair.pc.transfer { !it.isPausedHere }
        assertEquals(TransferState.PAUSED, paused.state)
        assertTrue(pair.pc.memory.published.isEmpty())
        pair.phone.transfers.resume(sent.number)
        pair.pc.awaitState(TransferState.DONE)
        assertEquals(mapOf("a.bin" to sha256(large)), pair.pc.memory.published)
    }

    @Test
    fun `a lost files connection goes on at the same position`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 3
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        until { pair.wire.allowedPieces == 0 }
        pair.wire.closeFiles()
        delay(300)
        val before = pair.pc.awaitState(TransferState.WAITING).doneBytes
        assertTrue(before in 1..3_145_728)
        pair.wire.allowedPieces = 5 - ((before + 1_048_575) / 1_048_576).toInt()
        pair.wire.openFiles()
        pair.pc.awaitState(TransferState.DONE)
        assertEquals(0, pair.wire.allowedPieces)
        assertEquals(mapOf("a.bin" to sha256(large)), pair.pc.memory.published)
    }

    @Test
    fun `a lost session goes on after the offer was repeated`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 2
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        until { pair.wire.allowedPieces == 0 }
        pair.wire.disconnect()
        pair.phone.awaitState(TransferState.WAITING)
        pair.pc.awaitState(TransferState.WAITING)
        assertEquals(emptySet<String>(), pair.phone.transfers.view.first { it.receivers.isEmpty() }.receivers)
        pair.wire.allowedPieces = 100
        pair.wire.connect()
        pair.pc.awaitState(TransferState.DONE)
        pair.phone.awaitState(TransferState.DONE)
        assertEquals(listOf("offer send false", "offer send true"), pair.phone.sent.toList())
        assertEquals(listOf("accepted", "accepted", "done"), pair.pc.sent.toList())
        assertEquals(mapOf("a.bin" to sha256(large)), pair.pc.memory.published)
    }

    @Test
    fun `an end that was not told is told after the next connection`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 2
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        until { pair.wire.allowedPieces == 0 }
        pair.wire.disconnect()
        pair.pc.transfers.cancel(pair.pc.awaitState(TransferState.WAITING).number)
        pair.wire.connect()
        pair.phone.awaitState(TransferState.CANCELLED)
        assertEquals(listOf("accepted", "cancelled"), pair.pc.sent.toList())
    }

    @Test
    fun `cancelling on either side ends both and leaves nothing behind`() = transferTest {
        for (isSender in listOf(true, false)) {
            val pair = Pair(this).connected()
            pair.wire.allowedPieces = 2
            val source = MemorySource.of("a.bin" to large)
            pair.phone.transfers.send(PC, source)
            pair.pc.transfer { it.doneBytes > 0 }
            val here = if (isSender) pair.phone else pair.pc
            here.transfers.cancel(here.transfer { true }.number)
            pair.phone.awaitState(TransferState.CANCELLED)
            pair.pc.awaitState(TransferState.CANCELLED)
            until { pair.pc.memory.pending.isEmpty() && source.isClosed }
            assertTrue(pair.pc.memory.published.isEmpty())
        }
    }

    @Test
    fun `a pause of the receiver is told again after the session was lost`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 2
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        val received = pair.pc.transfer { it.doneBytes > 0 }
        pair.pc.transfers.pause(received.number)
        pair.phone.awaitState(TransferState.PAUSED)
        pair.wire.disconnect()
        pair.wire.allowedPieces = 100
        pair.wire.connect()
        until { pair.pc.sent.size == 4 }
        assertEquals(listOf("accepted", "paused", "paused", "accepted"), pair.pc.sent.toList())
        delay(250)
        assertEquals(TransferState.PAUSED, pair.phone.view.transfers.single().state)
        pair.pc.transfers.resume(received.number)
        pair.phone.awaitState(TransferState.DONE)
    }

    @Test
    fun `a sender that goes on while the session is lost is not waited for`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 2
        pair.pc.transfers.send(PHONE, MemorySource.of("a.bin" to large))
        pair.phone.transfer { it.doneBytes > 0 }
        val sent = pair.pc.transfer { true }
        pair.pc.transfers.pause(sent.number)
        pair.phone.awaitState(TransferState.PAUSED)
        pair.wire.disconnect()
        pair.pc.transfers.resume(sent.number)
        pair.wire.allowedPieces = 100
        pair.wire.connect()
        pair.phone.awaitState(TransferState.DONE)
        assertEquals(mapOf("a.bin" to sha256(large)), pair.phone.memory.published)
    }

    @Test
    fun `a file that cannot be published is named`() = transferTest {
        for (failure in listOf(IOException("No access."), IllegalStateException("No access."))) {
            val pair = Pair(this).connected()
            pair.pc.memory.publishFailure = failure
            pair.phone.transfers.send(PC, MemorySource.of("a.txt" to small, "b.txt" to small))
            val received = pair.pc.awaitState(TransferState.FAILED)
            assertEquals(TransferProblem.FilesMissing, received.problem)
            assertEquals(setOf("a.txt", "b.txt"), received.missing.toSet())
            assertTrue(pair.pc.memory.pending.isEmpty())
        }
    }

    @Test
    fun `a cancel at the moment of the last piece shows what happened to the files`() = transferTest(60_000) {
        val ends = mutableSetOf<TransferState>()
        repeat(60) { round ->
            val pair = Pair(this).connected()
            pair.phone.transfers.send(PC, MemorySource.of("a.txt" to small))
            while (pair.pc.sent.isEmpty()) Thread.onSpinWait()
            val number = 1
            val until = System.nanoTime() + round * 20_000L
            while (System.nanoTime() < until) Thread.onSpinWait()
            pair.pc.transfers.cancel(number)
            val received = pair.pc.transfer { it.isEnded }
            val sent = pair.phone.transfer { it.isEnded }
            until { pair.pc.memory.pending.isEmpty() }
            assertEquals(received.state == TransferState.DONE, pair.pc.memory.published.isNotEmpty())
            assertEquals(received.state, sent.state)
            ends += received.state
        }
    }

    @Test
    fun `a cancel of the sender while the files are published shows the real result on both`() = transferTest {
        val pair = Pair(this).connected()
        val gate = CompletableDeferred<Unit>()
        pair.pc.memory.publishing = gate
        pair.phone.transfers.send(PC, MemorySource.of("a.txt" to small))
        pair.pc.memory.isStoredOrPublished.await()
        pair.phone.transfers.cancel(1)
        pair.phone.awaitState(TransferState.CANCELLED)
        gate.complete(Unit)
        pair.pc.awaitState(TransferState.DONE)
        pair.phone.awaitState(TransferState.DONE)
    }

    @Test
    fun `a cancel of the sender at any moment ends with what happened to the files`() = transferTest(60_000) {
        repeat(60) { round ->
            val pair = Pair(this).connected()
            pair.phone.transfers.send(PC, MemorySource.of("a.txt" to small))
            while (pair.pc.sent.isEmpty()) Thread.onSpinWait()
            val until = System.nanoTime() + round * 20_000L
            while (System.nanoTime() < until) Thread.onSpinWait()
            pair.phone.transfers.cancel(1)
            val received = pair.pc.transfer { it.isEnded }.state
            until { pair.pc.memory.pending.isEmpty() }
            assertEquals(received == TransferState.DONE, pair.pc.memory.published.isNotEmpty())
            pair.phone.awaitState(if (received == TransferState.DONE) TransferState.DONE else TransferState.CANCELLED)
        }
    }

    @Test
    fun `a thousand small files arrive`() = transferTest(60_000) {
        val pair = Pair(this).connected()
        val files = List(1_000) { "file $it.txt" to contentOf(it, it) }
        pair.phone.transfers.send(PC, MemorySource.of(*files.toTypedArray()))
        assertEquals(499_500, pair.pc.awaitState(TransferState.DONE).doneBytes)
        pair.phone.awaitState(TransferState.DONE)
        assertEquals(files.associate { it.first to sha256(it.second) }, pair.pc.memory.published)
    }

    @Test
    fun `a changed file and a file without access are named and the others arrive`() = transferTest {
        val pair = Pair(this).connected()
        val source = MemorySource.of("a.bin" to large, "b.txt" to small, "c.txt" to small, "d.txt" to small)
        source.stamps[0] = FileStamp(5_000_001, 1_600_000_000_001)
        source.unreadable += 1
        source.stamps[2] = FileStamp(11, 1_600_000_000_000)
        pair.phone.transfers.send(PC, source)
        val received = pair.pc.awaitState(TransferState.FAILED)
        assertEquals(TransferProblem.FilesMissing, received.problem)
        assertEquals(setOf("a.bin", "b.txt", "c.txt"), received.missing.toSet())
        pair.phone.awaitState(TransferState.FAILED)
        assertEquals(mapOf("d.txt" to sha256(small)), pair.pc.memory.published)
        assertTrue(pair.pc.memory.pending.isEmpty())
    }

    @Test
    fun `too little space receives nothing and names what is missing`() = transferTest {
        val pair = Pair(this).connected()
        pair.pc.memory.free = 5_000_000
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        assertEquals(TransferProblem.NoSpace(1), pair.pc.awaitState(TransferState.FAILED).problem)
        pair.phone.awaitState(TransferState.FAILED)
        assertTrue(pair.pc.memory.published.isEmpty() && pair.pc.memory.pending.isEmpty())
    }

    @Test
    fun `a full storage pauses the transfer until the user goes on`() = transferTest {
        val pair = Pair(this).connected()
        pair.pc.memory.fullWrites = 1
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        val paused = pair.pc.transfer { it.state == TransferState.PAUSED }
        assertEquals(TransferProblem.StorageFull, paused.problem)
        pair.phone.awaitState(TransferState.PAUSED)
        pair.pc.transfers.resume(paused.number)
        assertNull(pair.pc.awaitState(TransferState.DONE).problem)
        assertEquals(mapOf("a.bin" to sha256(large)), pair.pc.memory.published)
    }

    @Test
    fun `an existing name is kept and two transfers never share a name`() = transferTest {
        val pair = Pair(this).connected()
        pair.pc.memory.taken += "a.txt"
        pair.phone.transfers.send(PC, MemorySource.of("a.txt" to small))
        pair.phone.transfers.send(PC, MemorySource.of("a.txt" to small))
        until { pair.pc.memory.published.size == 2 }
        assertEquals(setOf("a (2).txt", "a (3).txt"), pair.pc.memory.published.keys)
    }

    @Test
    fun `taking the permission away ends the transfers of that direction`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 2
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        pair.pc.transfer { it.doneBytes > 0 }
        pair.phone.allow(getsFiles = false)
        pair.phone.awaitState(TransferState.CANCELLED)
        assertEquals(TransferProblem.Gone, pair.pc.awaitState(TransferState.FAILED).problem)
        assertEquals("gone", pair.phone.sent.last())
        until { pair.pc.memory.pending.isEmpty() }
        val unused = MemorySource.of("a" to small)
        assertEquals(SendResult.UNAVAILABLE, pair.phone.transfers.send(PC, unused))
        assertTrue(unused.isClosed)
    }

    @Test
    fun `a receiver that takes the permission away answers cancelled`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 2
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        pair.pc.transfer { it.doneBytes > 0 }
        pair.pc.allow(sendsFiles = false)
        pair.phone.awaitState(TransferState.CANCELLED)
        assertEquals("cancelled", pair.pc.sent.last())
    }

    @Test
    fun `without permission an offer is refused`() = transferTest {
        val pair = Pair(this).connected()
        pair.pc.allow(sendsFiles = false)
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        pair.phone.awaitState(TransferState.REFUSED)
        assertEquals(emptyList<TransferView>(), pair.pc.view.transfers)
    }

    @Test
    fun `turning files off ends everything without a message`() = transferTest {
        val pair = Pair(this).connected()
        pair.wire.allowedPieces = 2
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        pair.pc.transfer { it.doneBytes > 0 }
        pair.pc.isOn.value = false
        pair.phone.receiveFilesOn(false)
        pair.phone.awaitState(TransferState.CANCELLED)
        pair.pc.awaitState(TransferState.CANCELLED)
        assertEquals(listOf("offer send false"), pair.phone.sent.toList())
        assertEquals(listOf("accepted"), pair.pc.sent.toList())
        assertEquals(SendResult.UNAVAILABLE, pair.phone.transfers.send(PC, MemorySource.of("a" to small)))
    }

    @Test
    fun `the wait for a PC ends after 15 seconds`() = transferTest {
        val pair = Pair(this)
        val waiting = async { pair.phone.transfers.awaitReceivers() }
        until { pair.phone.timer.sleeping(15_000) == 1 }
        pair.phone.timer.advance(15_000)
        assertEquals(emptySet<String>(), waiting.await())
        val found = async { pair.phone.transfers.awaitReceivers() }
        pair.wire.connect()
        assertEquals(setOf(PC), found.await())
    }

    @Test
    fun `waiting counts as work for 10 minutes`() = transferTest {
        val pair = Pair(this).connected()
        assertEquals(TransferActivity.NONE, pair.phone.view.activity)
        pair.wire.allowedPieces = 2
        pair.phone.transfers.send(PC, MemorySource.of("a.bin" to large))
        until { pair.wire.allowedPieces == 0 }
        pair.phone.awaitState(TransferState.WAITING)
        assertEquals(TransferActivity.WORKING, pair.phone.view.activity)
        until { pair.phone.timer.sleeping(600_000) == 1 }
        pair.phone.timer.advance(599_999)
        assertEquals(TransferActivity.WORKING, pair.phone.view.activity)
        pair.phone.timer.advance(1)
        pair.phone.transfers.view.first { it.activity == TransferActivity.WAITING }
        pair.phone.transfers.pause(pair.phone.view.transfers.single().number)
        pair.phone.transfers.view.first { it.activity == TransferActivity.PAUSED }
        pair.phone.transfers.cancel(pair.phone.view.transfers.single().number)
        pair.phone.transfers.view.first { it.activity == TransferActivity.NONE }
        pair.phone.transfers.hide(pair.phone.view.transfers.single().number)
        pair.phone.transfers.view.first { it.transfers.isEmpty() }
    }

    @Test
    fun `forgotten files are deleted once at the start`() = transferTest {
        val pair = Pair(this).connected()
        pair.phone.transfers.send(PC, MemorySource.of("a.txt" to small))
        pair.pc.awaitState(TransferState.DONE)
        assertEquals(1, pair.pc.memory.forgotten)
    }
}

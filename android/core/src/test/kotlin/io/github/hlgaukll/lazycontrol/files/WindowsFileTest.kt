package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Link
import io.github.hlgaukll.lazycontrol.link.LoopbackSockets
import io.github.hlgaukll.lazycontrol.link.MemoryStore
import io.github.hlgaukll.lazycontrol.link.PairingResult
import io.github.hlgaukll.lazycontrol.link.PcAddress
import io.github.hlgaukll.lazycontrol.link.TestIdentities
import io.github.hlgaukll.lazycontrol.link.WindowsPeer
import io.github.hlgaukll.lazycontrol.link.quick
import java.io.File
import java.nio.ByteBuffer
import java.nio.file.Files
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicLong
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Assumptions.assumeTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.condition.EnabledIfEnvironmentVariable

class WindowsFileTest {
    private class Phone(val folder: ReceivingFolder, val windows: WindowsPeer) {
        val sockets = LoopbackSockets()
        lateinit var transfers: Transfers
        lateinit var id: String
        lateinit var own: String
        lateinit var there: File

        suspend fun connect(scope: CoroutineScope) = apply {
            val (_, windowsId, port) = windows.expect("ready").split(' ')
            id = windowsId
            val identity = TestIdentities.below(id)
            own = identity.id
            val link = Link(
                identity, { "Phone" }, MemoryStore(), sockets, { System.nanoTime() / 1_000_000 }, TransferHandler { transfers }, quick
            )
            transfers = Transfers(scope, link.known, link.filesOn, link::send, folder)
            val job = scope.launch { link.run() }
            windows.say("phone ${link.port.first { it != null }}")
            windows.say("open 1")
            delay(200)
            val pairing = scope.async { link.pair(PcAddress("127.0.0.1", port.toInt()), id) }
            val digits = link.pairing.first { it?.digits != null }!!.digits!!
            windows.expect("digits")
            link.confirmPairing(digits)
            windows.say("answer 1")
            assertEquals(PairingResult.PAIRED, pairing.await())
            link.connected.first { it.isNotEmpty() }
            link.allow(id, getsFiles = true, sendsFiles = true)
            windows.say("allow $own")
            windows.say("files 1")
            link.setFiles(true)
            ready()
            windows.say("where")
            there = File(windows.expect("folder ").removePrefix("folder "))
            stop = { job.cancelAndJoin() }
        }

        var stop: suspend () -> Unit = {}

        suspend fun ready() = transfers.view.first { id in it.receivers }

        fun send(source: FileSource) = assertEquals(SendResult.STARTED, transfers.send(id, source))

        suspend fun transfer(condition: (TransferView) -> Boolean) =
            transfers.view.first { it.transfers.any(condition) }.transfers.first(condition)
    }

    private class Slow(private val source: FileSource) : FileSource by source {
        private val turn = Mutex()

        override suspend fun read(entry: Int, position: Long, target: ByteBuffer) {
            turn.withLock { delay(60) }
            source.read(entry, position, target)
        }
    }

    private class Watched(private val folder: ReceivingFolder, private val wrote: suspend (Int) -> Unit) : ReceivingFolder by folder {
        override suspend fun create(path: String, size: Long, modified: Long): PendingFile {
            val file = folder.create(path, size, modified)
            return object : PendingFile by file {
                override suspend fun write(position: Long, content: ByteBuffer) {
                    val length = content.remaining()
                    file.write(position, content)
                    wrote(length)
                }
            }
        }
    }

    private fun onWindows(limit: Long, folder: ReceivingFolder, test: suspend CoroutineScope.(Phone) -> Unit) {
        assumeTrue(WindowsPeer.isBuilt, "LinkPeer is not built. Run: dotnet build desktop/tests/LinkPeer")
        transferTest(limit) {
            WindowsPeer.start().use {
                val phone = Phone(folder, it).connect(this)
                test(phone)
                phone.stop()
            }
        }
    }

    private suspend fun withFolder(use: suspend (File) -> Unit) {
        val folder = Files.createTempDirectory("lazy-control-files").toFile()
        try {
            use(folder)
        } finally {
            folder.deleteRecursively()
        }
    }

    @Test
    fun `fifty megabytes go to Windows and back over a cut connection`() {
        lateinit var phone: Phone
        val memory = MemoryFolder()
        val received = AtomicLong()
        val isCutDown = AtomicBoolean()
        val isCutUp = AtomicBoolean()
        val folder = Watched(memory) {
            if (received.addAndGet(it.toLong()) > 20_000_000 && isCutDown.compareAndSet(false, true)) phone.sockets.cut()
        }
        onWindows(90_000, folder) { connected ->
            phone = connected
            val up = contentOf(50_000_000, 11)
            val source = MemorySource.of("up.bin" to up)
            phone.send(object : FileSource by source {
                override suspend fun read(entry: Int, position: Long, target: ByteBuffer) {
                    if (position >= 20_000_000 && isCutUp.compareAndSet(false, true)) phone.sockets.cut()
                    source.read(entry, position, target)
                }
            })
            assertEquals(TransferState.DONE, phone.transfer { it.isEnded }.state)
            assertEquals(sha256(up), sha256(File(phone.there, "up.bin").readBytes()))
            withFolder { folder ->
                val down = contentOf(50_000_000, 12)
                val file = File(folder, "down.bin").apply { writeBytes(down) }
                phone.ready()
                phone.windows.say("big ${phone.own} ${file.path}")
                assertEquals(TransferState.DONE, phone.transfer { it.isIncoming && it.isEnded }.state)
                assertEquals(mapOf("down.bin" to sha256(down)), memory.published)
            }
            assertTrue(isCutUp.get() && isCutDown.get())
        }
    }

    @Test
    fun `a folder with an empty folder goes both ways`() {
        val memory = MemoryFolder()
        onWindows(60_000, memory) { phone ->
            val content = contentOf(3_000_000, 7)
            val entries = listOf(
                SourceEntry("Trip", isFolder = true, size = null, modified = 7),
                SourceEntry("Day 1", isFolder = true, size = null, modified = 7, folder = 0),
                SourceEntry("ảnh.jpg", isFolder = false, size = 3_000_000, modified = 1_600_000_000_000, folder = 1),
                SourceEntry("Empty", isFolder = true, size = null, modified = 7, folder = 0)
            )
            phone.send(MemorySource("Trip", 1, entries, mapOf(2 to content)))
            assertEquals(TransferState.DONE, phone.transfer { it.isEnded }.state)
            val trip = File(phone.there, "Trip")
            assertArrayEquals(content, File(trip, "Day 1/ảnh.jpg").readBytes())
            assertEquals(1_600_000_000_000, File(trip, "Day 1/ảnh.jpg").lastModified())
            assertEquals(emptyList<String>(), File(trip, "Empty").list()?.toList())
            phone.windows.say("big ${phone.own} ${trip.path}")
            assertEquals(TransferState.DONE, phone.transfer { it.isIncoming && it.isEnded }.state)
            assertEquals(mapOf("Trip/Day 1/ảnh.jpg" to sha256(content)), memory.published)
            assertEquals(listOf("Trip/Empty"), memory.folders)
        }
    }

    @Test
    fun `a pause on either side holds the transfer`() {
        val memory = MemoryFolder()
        onWindows(60_000, Watched(memory) { delay(30) }) { phone ->
            val content = contentOf(50_000_000, 8)
            phone.send(Slow(MemorySource.of("up.bin" to content)))
            val sent = phone.transfer { it.doneBytes > 0 }
            phone.transfers.pause(sent.number)
            phone.windows.expect("exchange 1 Paused")
            delay(2_500)
            val done = phone.transfer { true }.doneBytes
            delay(500)
            assertEquals(done, phone.transfer { true }.doneBytes)
            assertTrue(done < 50_000_000)
            phone.windows.say("pause 1 1")
            delay(200)
            phone.transfers.resume(sent.number)
            delay(300)
            assertEquals(TransferState.PAUSED, phone.transfer { true }.state)
            phone.windows.say("pause 1 0")
            assertEquals(TransferState.DONE, phone.transfer { it.isEnded }.state)
            val file = File(phone.there, "up.bin")
            assertEquals(sha256(content), sha256(file.readBytes()))

            phone.windows.say("big ${phone.own} ${file.path}")
            val received = phone.transfer { it.isIncoming && it.doneBytes > 0 }
            phone.windows.say("pause 2 1")
            phone.transfer { it.isIncoming && it.state == TransferState.PAUSED }
            assertTrue(memory.published.isEmpty())
            phone.transfers.pause(received.number)
            phone.windows.say("pause 2 0")
            delay(300)
            assertEquals(TransferState.PAUSED, phone.transfer { it.isIncoming }.state)
            phone.transfers.resume(received.number)
            assertEquals(TransferState.DONE, phone.transfer { it.isIncoming && it.isEnded }.state)
            assertEquals(mapOf("up.bin" to sha256(content)), memory.published)
        }
    }

    @Test
    fun `a cancel on either side ends both and leaves nothing behind`() {
        val memory = MemoryFolder()
        onWindows(60_000, Watched(memory) { delay(30) }) { phone ->
            val content = contentOf(50_000_000, 9)
            for (number in 1..2) {
                phone.send(Slow(MemorySource.of("up.bin" to content)))
                val sent = phone.transfer { it.doneBytes > 0 && !it.isEnded }
                if (number == 1) phone.transfers.cancel(sent.number) else phone.windows.say("cancel $number")
                assertEquals(TransferState.CANCELLED, phone.transfer { it.number == sent.number && it.isEnded }.state)
                phone.windows.expect("exchange $number Cancelled")
            }
            until { phone.there.listFiles { file -> "up" in file.name }.isNullOrEmpty() }
            withFolder { folder ->
                val file = File(folder, "down.bin").apply { writeBytes(content) }
                for (number in 3..4) {
                    phone.windows.say("big ${phone.own} ${file.path}")
                    val received = phone.transfer { it.isIncoming && it.doneBytes > 0 && !it.isEnded }
                    if (number == 3) phone.transfers.cancel(received.number) else phone.windows.say("cancel $number")
                    val end = phone.transfer { it.number == received.number && it.isEnded }
                    assertEquals(TransferState.CANCELLED, end.state)
                    phone.windows.expect("exchange $number Cancelled")
                }
            }
            until { memory.pending.isEmpty() }
            assertTrue(memory.published.isEmpty())
        }
    }

    @Test
    fun `a cancel on Windows while the phone publishes shows the real result on both`() {
        val memory = MemoryFolder()
        onWindows(60_000, memory) { phone ->
            withFolder { folder ->
                val file = File(folder, "down.bin").apply { writeBytes(contentOf(3_000_000, 5)) }
                val gate = CompletableDeferred<Unit>()
                memory.publishing = gate
                phone.windows.say("big ${phone.own} ${file.path}")
                memory.isStoredOrPublished.await()
                phone.windows.say("cancel 1")
                phone.windows.expect("exchange 1 Cancelled")
                gate.complete(Unit)
                phone.windows.expect("exchange 1 Done")
                assertEquals(TransferState.DONE, phone.transfer { it.isEnded }.state)
            }
        }
    }

    @Test
    fun `a cancel on the phone at the end of a transfer shows what Windows did`() {
        onWindows(90_000, MemoryFolder()) { phone ->
            val ends = mutableListOf<String>()
            for (number in 1..30) {
                val answered = AtomicInteger()
                val source = MemorySource.of(*Array(200) { "$number-$it.txt" to contentOf(10, it) })
                phone.send(object : FileSource by source {
                    override suspend fun read(entry: Int, position: Long, target: ByteBuffer) {
                        source.read(entry, position, target)
                        answered.incrementAndGet()
                    }
                })
                until { answered.get() == 200 }
                val moment = System.nanoTime() + number * 300_000L
                while (System.nanoTime() < moment) Thread.onSpinWait()
                phone.transfers.cancel(number)
                until { phone.windows.lines.any { it.isEndOf(number) } }
                val end = phone.windows.lines.first { it.isEndOf(number) }.substringAfterLast(' ')
                ends += end
                val shown = if (end == "Done") TransferState.DONE else TransferState.CANCELLED
                phone.transfer { it.name == "$number-0.txt" && it.state == shown }
                assertEquals(end == "Done", File(phone.there, "$number-199.txt").exists())
            }
            println("ENDS ${ends.groupingBy { it }.eachCount()}")
        }
    }

    private fun String.isEndOf(number: Int) = this in listOf("Done", "Failed", "Cancelled").map { "exchange $number $it" }

    @Test
    fun `a thousand small files go both ways`() {
        val memory = MemoryFolder()
        onWindows(90_000, memory) { phone ->
            val contents = List(1_000) { contentOf(it * 3, it) }
            val entries = listOf(SourceEntry("many", isFolder = true, size = null, modified = 7)) +
                List(1_000) { SourceEntry("$it.txt", isFolder = false, size = it * 3L, modified = 7_000, folder = 0) }
            phone.send(MemorySource("many", 1, entries, contents.withIndex().associate { it.index + 1 to it.value }))
            assertEquals(TransferState.DONE, phone.transfer { it.isEnded }.state)
            val many = File(phone.there, "many")
            assertEquals(1_000, many.list()?.size)
            contents.forEachIndexed { index, content -> assertArrayEquals(content, File(many, "$index.txt").readBytes()) }
            phone.windows.say("big ${phone.own} ${many.path}")
            assertEquals(TransferState.DONE, phone.transfer { it.isIncoming && it.isEnded }.state)
            assertEquals(contents.withIndex().associate { "many/${it.index}.txt" to sha256(it.value) }, memory.published)
        }
    }

    @Test
    @EnabledIfEnvironmentVariable(named = "LARGE_FILE", matches = "1")
    fun `a file above 4 GB goes to Windows and back`() {
        val folder = CheckingFolder()
        onWindows(1_200_000, folder) { phone ->
            val size = 4_294_967_301
            var start = System.nanoTime()
            phone.send(GeneratedSource(size))
            assertEquals(TransferState.DONE, phone.transfer { it.isEnded }.state)
            println("LARGE up ${(System.nanoTime() - start) / 1_000_000} ms")
            val file = File(phone.there, "big.bin")
            assertEquals(size, file.length())
            start = System.nanoTime()
            phone.windows.say("big ${phone.own} ${file.path}")
            assertEquals(TransferState.DONE, phone.transfer { it.isIncoming && it.isEnded }.state)
            println("LARGE down ${(System.nanoTime() - start) / 1_000_000} ms")
            assertEquals(listOf(size, 0, true), listOf(folder.bytes, folder.wrongPieces, folder.isPublished))
        }
    }
}

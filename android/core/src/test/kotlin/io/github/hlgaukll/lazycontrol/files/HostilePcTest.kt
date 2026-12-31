package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import java.io.IOException
import java.nio.ByteBuffer
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Deferred
import kotlinx.coroutines.async
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class HostilePcTest {
    private class Pc(private val scope: CoroutineScope) {
        val phone = TestDevice(scope, PC)
        private var toPhone = Channel<Message>(100)
        private var toPc = Channel<Message>(100)
        lateinit var serving: Deferred<String?>

        suspend fun connect(): Pc = apply {
            phone.transfers.started(PC)
            phone.receiveFilesOn(true)
            openFiles()
            phone.transfers.view.first { PC in it.receivers }
        }

        fun openFiles() {
            toPhone = Channel(100)
            toPc = Channel(100)
            val channel = MemoryChannel(toPc, toPhone)
            serving = scope.async {
                try {
                    phone.transfers.serveFiles(PC, channel)
                    null
                } catch (error: IOException) {
                    error.message
                }
            }
        }

        suspend fun offer(id: String, kind: OfferKind = OfferKind.SEND, again: Boolean = false) =
            phone.receive(Offer(id, kind, 1, "x", again))

        suspend fun send(message: Message) = toPhone.send(message)

        suspend fun listRequest(): ListRequest = next(MessageType.LIST).let { ListRequest.read(it.content) }

        suspend fun readRequest(): ReadRequest = next(MessageType.READ).let { ReadRequest.read(it.content) }

        suspend fun next(type: MessageType): Message = toPc.receive().also { assertEquals(type, it.type) }

        fun askedOrNull(): ReadRequest? = toPc.tryReceive().getOrNull()?.let { ReadRequest.read(it.content) }

        fun nothingAsked() = toPc.tryReceive().isFailure

        suspend fun answer(items: List<FileItem>, more: Boolean = false) {
            val request = listRequest()
            send(Message(MessageType.ITEMS, ItemsPage(request.request, items, more).write()))
        }

        suspend fun answer(request: ReadRequest, size: Int = request.length) =
            send(Message(MessageType.BYTES, Piece(request.request, ByteBuffer.wrap(ByteArray(size))).write()))

        suspend fun fail(request: UInt, reason: ReadFailureReason) =
            send(Message(MessageType.READ_FAILED, ReadFailure(request, reason).write()))

        suspend fun untilSent(status: String) = until { status in phone.sent }
    }

    private val first = "00000000000000000000000000000001"
    private val second = "00000000000000000000000000000002"

    @Test
    fun `a list that breaks the rules ends the offer and the connection`() = transferTest {
        val lists = listOf(
            listOf(FileItem("../a", 1, 0)),
            listOf(FileItem("/a", 1, 0)),
            listOf(FileItem("a\\b", 1, 0)),
            listOf(FileItem("a", 1, 0), FileItem("A", 1, 0)),
            listOf(FileItem("folder/a", 1, 0)),
            listOf(FileItem("a", 1, 0), FileItem("a/b", 1, 0)),
            listOf(FileItem("a", Long.MAX_VALUE, 0), FileItem("b", 1, 0))
        )
        for (list in lists) {
            val pc = Pc(this).connect()
            pc.offer(first)
            pc.answer(list)
            assertEquals(TransferProblem.RulesBroken, pc.phone.awaitState(TransferState.FAILED).problem)
            assertEquals("The list is not allowed.", pc.serving.await())
            pc.untilSent("cancelled")
            assertEquals(listOf("accepted", "cancelled"), pc.phone.sent.toList())
            assertTrue(pc.phone.memory.pending.isEmpty() && pc.phone.memory.published.isEmpty())
        }
    }

    @Test
    fun `a page that cannot be read ends the offer`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        val request = pc.listRequest()
        val json = """{"request":${request.request},"items":[{"path":"a","size":-1,"modified":0}],"more":false}"""
        pc.send(Message(MessageType.ITEMS, json.encodeToByteArray()))
        assertEquals(TransferProblem.RulesBroken, pc.phone.awaitState(TransferState.FAILED).problem)
        assertEquals("A number is outside its range.", pc.serving.await())
        pc.untilSent("cancelled")
    }

    @Test
    fun `more than 100,000 items end the offer`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        for (page in 0 until 50) pc.answer(List(2_000) { FileItem("p$page-$it", 0, 0) }, more = true)
        pc.answer(listOf(FileItem("one more", 0, 0)))
        assertEquals(TransferProblem.RulesBroken, pc.phone.awaitState(TransferState.FAILED).problem)
    }

    @Test
    fun `pages are asked one after the other`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        val request = pc.listRequest()
        assertEquals(0, request.from)
        pc.send(Message(MessageType.ITEMS, ItemsPage(request.request, listOf(FileItem("a", 3, 0), FileItem("b", 0, 0)), true).write()))
        val next = pc.listRequest()
        assertEquals(2, next.from)
        assertEquals(first, next.id)
        pc.send(Message(MessageType.ITEMS, ItemsPage(next.request, emptyList(), false).write()))
        val read = pc.readRequest()
        assertEquals(ReadRequest(read.request, first, 0, 0, 3), read)
        pc.answer(read)
        assertEquals(3, pc.phone.awaitState(TransferState.DONE).doneBytes)
    }

    @Test
    fun `a piece of the wrong length ends the offer and the connection`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 3, 0)))
        pc.answer(pc.readRequest(), 2)
        assertEquals(TransferProblem.RulesBroken, pc.phone.awaitState(TransferState.FAILED).problem)
        assertEquals("The answer does not fit its request.", pc.serving.await())
        pc.untilSent("cancelled")
    }

    @Test
    fun `an answer that nobody asked for closes the connection`() = transferTest {
        val pc = Pc(this).connect()
        pc.fail(9u, ReadFailureReason.GONE)
        assertEquals("The answer belongs to no open request.", pc.serving.await())
    }

    @Test
    fun `at most 8 MiB are open`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 20_971_520, 0)))
        val asked = List(8) { pc.readRequest() }
        assertEquals(8_388_608, asked.sumOf { it.length })
        until { pc.phone.timer.sleeping(30_000) == 9 }
        assertTrue(pc.nothingAsked())
        pc.answer(asked.first())
        assertEquals(9, (asked + pc.readRequest()).map { it.position }.toSet().size)
        assertTrue(pc.nothingAsked())
    }

    @Test
    fun `a paused transfer asks for nothing more`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 20_971_520, 0)))
        val asked = List(8) { pc.readRequest() }
        val number = pc.phone.awaitState(TransferState.RUNNING).number
        pc.phone.transfers.pause(number)
        pc.answer(asked.first())
        pc.phone.transfer { it.doneBytes == 1_048_576L }
        delay(100)
        assertTrue(pc.nothingAsked())
        pc.phone.transfers.resume(number)
        assertEquals(1_048_576, pc.readRequest().length)
    }

    @Test
    fun `at most 32 requests are open`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(List(40) { FileItem("f$it", 1, 0) })
        val asked = List(32) { pc.readRequest() }
        assertEquals(32, asked.map { it.request }.toSet().size)
        until { pc.phone.timer.sleeping(30_000) == 32 }
        assertTrue(pc.nothingAsked())
    }

    @Test
    fun `a file without an answer is given up after three requests of 30 seconds`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 3, 0)))
        val asked = List(3) {
            val request = pc.readRequest()
            until { pc.phone.timer.sleeping(30_000) == 1 }
            pc.phone.timer.advance(30_000)
            request
        }
        assertEquals(listOf("a"), pc.phone.awaitState(TransferState.FAILED).missing)
        assertEquals(3, asked.map { it.request }.toSet().size)
        asked.forEach { pc.answer(it) }
        pc.offer(second)
        pc.listRequest()
        assertTrue(pc.serving.isActive)
    }

    @Test
    fun `a PC that answers nothing ends the transfer after three connections`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 104_857_600, 0), FileItem("b", 104_857_600, 0)))
        repeat(3) {
            repeat(8) { pc.readRequest() }
            pc.staySilent()
        }
        assertEquals(TransferProblem.NoAnswer, pc.phone.awaitState(TransferState.FAILED).problem)
        pc.untilSent("failed")
        until { pc.phone.memory.pending.isEmpty() }
    }

    @Test
    fun `a refused request counts as an answer`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 104_857_600, 0), FileItem("b", 104_857_600, 0)))
        repeat(2) {
            repeat(8) { pc.readRequest() }
            pc.staySilent()
        }
        val asked = List(8) { pc.readRequest() }
        until { pc.phone.timer.sleeping(30_000) == 9 }
        pc.fail(asked.first().request, ReadFailureReason.UNREADABLE)
        pc.readRequest()
        pc.staySilent()
        repeat(2) {
            repeat(8) { pc.readRequest() }
            pc.staySilent()
        }
        assertEquals(TransferProblem.NoAnswer, pc.phone.awaitState(TransferState.FAILED).problem)
    }

    @Test
    fun `an answer that nobody asked for does not start the count of silent connections again`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 104_857_600, 0), FileItem("b", 104_857_600, 0)))
        repeat(8) { pc.readRequest() }
        pc.staySilent()
        repeat(8) { pc.readRequest() }
        pc.fail(4_000_000_000u, ReadFailureReason.UNREADABLE)
        assertEquals("The answer belongs to no open request.", pc.serving.await())
        pc.openFiles()
        repeat(2) {
            repeat(8) { pc.readRequest() }
            pc.staySilent()
        }
        assertEquals(TransferProblem.NoAnswer, pc.phone.awaitState(TransferState.FAILED).problem)
    }

    @Test
    fun `a PC that never answers for the list ends the transfer`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        repeat(3) {
            pc.listRequest()
            until { pc.phone.timer.sleeping(30_000) == 1 }
            pc.phone.timer.advance(30_000)
        }
        assertEquals(TransferProblem.NoAnswer, pc.phone.awaitState(TransferState.FAILED).problem)
        pc.untilSent("failed")
    }

    @Test
    fun `a slow PC that still answers is not cut off`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 20_971_520, 0)))
        val asked = ArrayDeque<ReadRequest>()
        repeat(8) { asked += pc.readRequest() }
        until { pc.phone.timer.sleeping(30_000) == 9 }
        pc.phone.awaitState(TransferState.RUNNING)
        while (pc.phone.view.transfers.single().state == TransferState.RUNNING) {
            pc.phone.timer.advance(10_000)
            asked.removeFirstOrNull()?.let { pc.answer(it) }
            delay(120)
            while (true) asked += pc.askedOrNull() ?: break
        }
        assertEquals(TransferState.DONE, pc.phone.view.transfers.single().state)
        assertTrue(pc.serving.isActive)
    }

    @Test
    fun `a cancel while a file is created leaves nothing behind`() = transferTest {
        val pc = Pc(this).connect()
        val gate = CompletableDeferred<Unit>()
        pc.phone.memory.created = gate
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 0, 0)))
        pc.phone.memory.isStoredOrPublished.await()
        pc.phone.transfers.cancel(pc.phone.awaitState(TransferState.RUNNING).number)
        delay(100)
        gate.complete(Unit)
        until { pc.phone.memory.pending.isEmpty() }
    }

    @Test
    fun `a cancel while a file is published keeps the file`() = transferTest {
        val pc = Pc(this).connect()
        val gate = CompletableDeferred<Unit>()
        pc.phone.memory.publishing = gate
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 0, 0)))
        pc.phone.memory.isStoredOrPublished.await()
        pc.phone.transfers.cancel(pc.phone.awaitState(TransferState.RUNNING).number)
        delay(100)
        gate.complete(Unit)
        pc.phone.awaitState(TransferState.DONE)
        assertEquals(setOf("a"), pc.phone.memory.published.keys)
        pc.untilSent("done")
        assertEquals(listOf("accepted", "done"), pc.phone.sent.toList())
    }

    @Test
    fun `a cancel while a folder is published comes too late`() = transferTest {
        val pc = Pc(this).connect()
        val gate = CompletableDeferred<Unit>()
        pc.phone.memory.publishing = gate
        pc.offer(first)
        pc.answer(listOf(FileItem("f", null, 0), FileItem("f/a", 0, 0), FileItem("f/b", 0, 0)))
        pc.phone.memory.isStoredOrPublished.await()
        pc.phone.receive(first, OfferStatus.CANCELLED)
        gate.complete(Unit)
        pc.phone.awaitState(TransferState.DONE)
        assertEquals(setOf("f/a", "f/b"), pc.phone.memory.published.keys)
    }

    @Test
    fun `a storage that cannot delete does not stop the transfers`() = transferTest {
        val pc = Pc(this)
        pc.phone.memory.failsToForget = true
        pc.phone.memory.failsToDelete = true
        pc.connect()
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 3, 0), FileItem("b", 0, 0)))
        pc.fail(pc.readRequest().request, ReadFailureReason.UNREADABLE)
        assertEquals(TransferProblem.FilesMissing, pc.phone.awaitState(TransferState.FAILED).problem)
        assertEquals(setOf("b"), pc.phone.memory.published.keys)
        pc.offer(second)
        pc.answer(listOf(FileItem("f", null, 0), FileItem("f/c", 0, 0), FileItem("f/d", 3, 0)))
        val request = pc.readRequest()
        until { pc.phone.memory.pending.isNotEmpty() }
        pc.fail(request.request, ReadFailureReason.GONE)
        pc.phone.transfer { it.problem == TransferProblem.Gone }
    }

    @Test
    fun `each wait has its own 10 minutes`() = transferTest {
        val pc = Pc(this).connect()
        pc.phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
        until { pc.phone.timer.sleeping(600_000) == 1 }
        pc.phone.timer.advance(100_000)
        pc.phone.transfers.send(PC, MemorySource.of("b" to ByteArray(10)))
        pc.phone.transfers.view.first { view -> view.transfers.count { it.state == TransferState.OFFERED } == 2 }
        pc.phone.timer.advance(500_000)
        until { pc.phone.timer.sleeping(100_000) == 1 }
        assertEquals(TransferActivity.WORKING, pc.phone.view.activity)
        pc.phone.timer.advance(100_000)
        pc.phone.transfers.view.first { it.activity == TransferActivity.WAITING }
    }

    @Test
    fun `an open offer is repeated before the files connection is there`() = transferTest {
        val pc = Pc(this).connect()
        pc.phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
        until { pc.phone.sent.size == 1 }
        pc.phone.transfers.ended(PC)
        pc.serving.cancel()
        pc.phone.transfers.started(PC)
        pc.phone.receiveFilesOn(true)
        until { pc.phone.sent.size == 2 }
    }

    @Test
    fun `an offer fetched from the shelf ends with the permission`() = transferTest {
        val pc = Pc(this)
        pc.phone.allow(sendsFiles = false)
        pc.connect()
        pc.offer(first, OfferKind.SHELF)
        pc.phone.allow()
        val entry = pc.phone.transfers.view.first { it.shelf.size == 1 }.shelf.single()
        pc.phone.transfers.fetch(entry.number)
        pc.phone.allow(sendsFiles = false)
        pc.untilSent("cancelled")
        pc.phone.awaitState(TransferState.CANCELLED)
    }

    @Test
    fun `an offer that is gone ends the transfer`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.fail(pc.listRequest().request, ReadFailureReason.GONE)
        assertEquals(TransferProblem.Gone, pc.phone.awaitState(TransferState.FAILED).problem)
    }

    @Test
    fun `a request outside the file ends the offer and the connection`() = transferTest {
        for ((item, position, length) in listOf(Triple(0, 8L, 3), Triple(1, 0L, 1), Triple(0, Long.MAX_VALUE, 1))) {
            val pc = Pc(this).connect()
            pc.phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
            val id = pc.offeredId()
            pc.send(Message(MessageType.READ, ReadRequest(1u, id, item, position, length).write()))
            assertEquals("The piece is outside the file.", pc.serving.await())
            pc.untilSent("gone")
            assertEquals(TransferProblem.RulesBroken, pc.phone.awaitState(TransferState.FAILED).problem)
        }
    }

    @Test
    fun `too many open requests close the connection`() = transferTest {
        val pc = Pc(this).connect()
        val source = StuckSource()
        pc.phone.transfers.send(PC, source)
        val id = pc.offeredId()
        for (number in 1u..9u) pc.send(Message(MessageType.READ, ReadRequest(number, id, 0, 0, 1_048_576).write()))
        assertEquals("Too many requests are open.", pc.serving.await())
    }

    @Test
    fun `an unknown offer and one without permission are answered as gone`() = transferTest {
        val pc = Pc(this).connect()
        pc.send(Message(MessageType.LIST, ListRequest(5u, first, 0).write()))
        assertEquals(ReadFailure(5u, ReadFailureReason.GONE), ReadFailure.read(pc.next(MessageType.READ_FAILED).content))
        pc.phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
        val id = pc.offeredId()
        pc.phone.allow(getsFiles = false)
        pc.send(Message(MessageType.READ, ReadRequest(6u, id, 0, 0, 1).write()))
        assertEquals(ReadFailure(6u, ReadFailureReason.GONE), ReadFailure.read(pc.next(MessageType.READ_FAILED).content))
    }

    @Test
    fun `a long list is sent in pages below 256 KiB`() = transferTest {
        val pc = Pc(this).connect()
        val entries = List(5_000) { SourceEntry("$it-" + "é".repeat(100), isFolder = false, size = 1, modified = 7) }
        pc.phone.transfers.send(PC, MemorySource("many", 5_000, entries, emptyMap()))
        val id = pc.offeredId()
        val paths = mutableListOf<String>()
        var pages = 0
        do {
            pc.send(Message(MessageType.LIST, ListRequest(1u, id, paths.size).write()))
            val page = ItemsPage.read(pc.next(MessageType.ITEMS).content)
            paths += page.items.map { it.path }
            pages++
        } while (page.more)
        assertEquals(5_000, paths.toSet().size)
        assertTrue(pages > 4)
        pc.send(Message(MessageType.LIST, ListRequest(1u, id, 100_000).write()))
        assertEquals(ItemsPage(1u, emptyList(), false), ItemsPage.read(pc.next(MessageType.ITEMS).content))
    }

    @Test
    fun `a repeated offer is not started again`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(second, again = true)
        pc.untilSent("cancelled")
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 0, 0)))
        pc.phone.awaitState(TransferState.DONE)
        pc.offer(first, again = true)
        until { pc.phone.sent.size == 4 }
        assertEquals(listOf("cancelled", "accepted", "done", "done"), pc.phone.sent.toList())
    }

    @Test
    fun `offers for the clipboard and for dragging are ignored`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first, OfferKind.COPY)
        pc.offer(second, OfferKind.DRAG)
        assertTrue(pc.phone.sent.isEmpty() && pc.phone.view.shelf.isEmpty())
    }

    @Test
    fun `an offer that was lost on the way is offered as a new one`() = transferTest {
        val pc = Pc(this).connect()
        pc.phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
        val id = pc.offeredId()
        pc.phone.transfers.ended(PC)
        pc.connect()
        until { pc.phone.sent.size == 2 }
        pc.phone.receive(id, OfferStatus.ACCEPTED)
        pc.phone.awaitState(TransferState.RUNNING)
        pc.phone.transfers.ended(PC)
        pc.connect()
        until { pc.phone.sent.size == 3 }
        assertEquals(listOf("offer send false", "offer send false", "offer send true"), pc.phone.sent.toList())
    }

    @Test
    fun `a storage or a source that fails in an unexpected way ends the transfer`() = transferTest {
        val pc = Pc(this).connect()
        pc.phone.memory.isBroken = true
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 0, 0)))
        assertEquals(TransferProblem.StorageUnavailable, pc.phone.awaitState(TransferState.FAILED).problem)
        val source = MemorySource("a", 1, listOf(SourceEntry("a", false, 1, 7)), emptyMap())
        pc.phone.transfers.send(PC, source)
        until { pc.phone.sent.last() == "offer send false" }
        pc.phone.sentMessages.receive()
        pc.phone.sentMessages.receive()
        val id = Offer.read(pc.phone.sentMessages.receive().content).id
        pc.send(Message(MessageType.READ, ReadRequest(1u, id, 0, 0, 1).write()))
        assertEquals(ReadFailure(1u, ReadFailureReason.UNREADABLE), ReadFailure.read(pc.next(MessageType.READ_FAILED).content))
    }

    @Test
    fun `the 101st open offer is refused`() = transferTest {
        val pc = Pc(this).connect()
        repeat(101) { pc.offer(it.toString().padStart(32, '0')) }
        pc.untilSent("refused")
        assertEquals(100, pc.phone.sent.count { it == "accepted" })
        assertEquals("refused", pc.phone.sent.last())
    }

    @Test
    fun `an offer that is not repeated within 5 seconds is gone`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        pc.offer(second, OfferKind.SHELF)
        pc.phone.transfers.view.first { it.shelf.size == 1 }
        pc.phone.transfers.ended(PC)
        pc.serving.cancel()
        pc.connect()
        until { pc.phone.timer.sleeping(5_000) == 1 }
        pc.phone.timer.advance(4_999)
        assertNull(pc.phone.view.transfers.single().problem)
        pc.phone.timer.advance(1)
        assertEquals(TransferProblem.Gone, pc.phone.awaitState(TransferState.FAILED).problem)
        pc.phone.transfers.view.first { it.shelf.isEmpty() }
    }

    @Test
    fun `an offer on the shelf can be fetched again and removed`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first, OfferKind.SHELF)
        val entry = pc.phone.transfers.view.first { it.shelf.isNotEmpty() }.shelf.single()
        assertEquals(ShelfView(entry.number, PC, "x", 1, isFetching = false), entry)
        repeat(2) { round ->
            pc.phone.transfers.fetch(entry.number)
            pc.answer(listOf(FileItem("a", 0, 0)))
            until { pc.phone.sent.count { it == "done" } == round + 1 }
            pc.phone.transfers.view.first { view -> view.transfers.size == round + 1 && view.transfers.all { it.isEnded } }
        }
        until { pc.phone.memory.published.keys == setOf("a", "a (2)") }
        pc.phone.transfers.fetch(entry.number)
        pc.phone.transfers.view.first { it.shelf.single().isFetching }
        pc.phone.transfers.cancel(pc.phone.view.transfers.first().number)
        pc.untilSent("failed")
        pc.phone.transfers.view.first { it.shelf.size == 1 && !it.shelf.single().isFetching }
        pc.phone.transfers.removeFromShelf(entry.number)
        pc.untilSent("cancelled")
        pc.phone.transfers.view.first { it.shelf.isEmpty() }
    }

    @Test
    fun `the shelf shows an offer once its PC may send`() = transferTest {
        val pc = Pc(this)
        pc.phone.allow(sendsFiles = false)
        pc.connect()
        pc.offer(first, OfferKind.SHELF)
        assertTrue(pc.phone.view.shelf.isEmpty())
        pc.phone.allow()
        pc.phone.transfers.view.first { it.shelf.size == 1 }
        pc.phone.receive(first, OfferStatus.GONE)
        pc.phone.transfers.view.first { it.shelf.isEmpty() }
    }

    @Test
    fun `an offer on the shelf ends when its PC may no longer send`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first, OfferKind.SHELF)
        pc.phone.transfers.view.first { it.shelf.size == 1 }
        pc.phone.allow(sendsFiles = false)
        pc.untilSent("cancelled")
        pc.phone.allow()
        pc.phone.transfers.view.first { it.shelf.isEmpty() }
    }

    @Test
    fun `an offer on the shelf that was never allowed waits for the permission`() = transferTest {
        val pc = Pc(this)
        pc.phone.allow(sendsFiles = false)
        pc.connect()
        pc.offer(first, OfferKind.SHELF)
        pc.phone.transfers.view.first { PC in it.receivers }
        pc.phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
        pc.phone.awaitState(TransferState.OFFERED)
        pc.phone.allow(getsFiles = false, sendsFiles = false)
        pc.phone.awaitState(TransferState.CANCELLED)
        pc.untilSent("gone")
        assertEquals(listOf("offer send false", "gone"), pc.phone.sent.toList())
        pc.phone.allow()
        pc.phone.transfers.view.first { it.shelf.size == 1 }
    }

    @Test
    fun `the view says when the files are being published`() = transferTest {
        val gate = CompletableDeferred<Unit>()
        val pc = publishingFolder(this, gate)
        val number = pc.phone.transfer { it.isPublishing }.number
        pc.phone.transfers.pause(number)
        pc.phone.receive(first, OfferStatus.PAUSED)
        pc.phone.transfers.ended(PC)
        pc.phone.transfers.view.first { it.receivers.isEmpty() }
        val shown = pc.phone.view.transfers.single()
        gate.complete(Unit)
        assertEquals(listOf(TransferState.RUNNING, false, true), listOf(shown.state, shown.isPausedHere, shown.isPublishing))
        assertFalse(pc.phone.awaitState(TransferState.DONE).isPublishing)
    }

    private suspend fun publishingFolder(scope: CoroutineScope, gate: CompletableDeferred<Unit>): Pc {
        val pc = Pc(scope).connect()
        pc.phone.memory.publishing = gate
        pc.offer(first)
        pc.answer(listOf(FileItem("f", null, 0), FileItem("f/a", 0, 0), FileItem("f/b", 0, 0)))
        pc.phone.memory.isStoredOrPublished.await()
        return pc
    }

    @Test
    fun `qa files off and permission gone while publishing`() = transferTest {
        val gate = CompletableDeferred<Unit>()
        val pc = publishingFolder(this, gate)
        pc.phone.allow(sendsFiles = false)
        pc.phone.receiveFilesOn(false)
        delay(200)
        gate.complete(Unit)
        pc.phone.awaitState(TransferState.DONE)
        assertEquals(setOf("f/a", "f/b"), pc.phone.memory.published.keys)
    }

    @Test
    fun `qa pause while publishing`() = transferTest {
        val gate = CompletableDeferred<Unit>()
        val pc = publishingFolder(this, gate)
        pc.phone.transfers.pause(pc.phone.awaitState(TransferState.RUNNING).number)
        gate.complete(Unit)
        pc.phone.awaitState(TransferState.DONE)
        pc.untilSent("done")
        assertEquals(listOf("accepted", "done"), pc.phone.sent.toList())
    }

    @Test
    fun `qa session lost while publishing and the offer not repeated`() = transferTest {
        val gate = CompletableDeferred<Unit>()
        val pc = publishingFolder(this, gate)
        pc.phone.transfers.ended(PC)
        pc.serving.cancel()
        pc.connect()
        until { pc.phone.timer.sleeping(5_000) == 1 }
        pc.phone.timer.advance(5_000)
        delay(200)
        gate.complete(Unit)
        pc.phone.awaitState(TransferState.DONE)
        assertEquals(setOf("f/a", "f/b"), pc.phone.memory.published.keys)
    }

    @Test
    fun `qa the completing file that cannot be published fails the transfer`() = transferTest {
        val pc = Pc(this).connect()
        pc.phone.memory.publishFailure = java.io.IOException("no")
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 0, 0)))
        assertEquals(listOf("a"), pc.phone.awaitState(TransferState.FAILED).missing)
        assertTrue(pc.phone.memory.pending.isEmpty() && pc.phone.memory.published.isEmpty())
    }

    @Test
    fun `a result after the own cancel is shown once`() = transferTest {
        val ends = listOf(OfferStatus.DONE to TransferState.DONE, OfferStatus.FAILED to TransferState.FAILED)
        for ((told, shown) in ends) {
            val pc = Pc(this).connect()
            val id = pc.cancelledOffer()
            pc.phone.receive(id, told)
            pc.phone.awaitState(shown)
            ends.forEach { pc.phone.receive(id, it.first) }
            assertEquals(shown, pc.stateAfterwards())
        }
    }

    @Test
    fun `an offer stays ended after its late result`() = transferTest {
        val pc = Pc(this).connect()
        val id = pc.cancelledOffer()
        pc.phone.receive(id, OfferStatus.DONE)
        pc.phone.awaitState(TransferState.DONE)
        assertTrue(pc.isGone(id))
        pc.phone.transfers.ended(PC)
        pc.serving.cancel()
        pc.connect()
        assertEquals(TransferState.DONE, pc.stateAfterwards())
        pc.untilSent("offer send false")
        until { pc.phone.sent.size == 3 }
        assertEquals(listOf("offer send false", "cancelled", "offer send false"), pc.phone.sent.toList())
    }

    @Test
    fun `a failure that the own cancel caused keeps the cancel`() = transferTest {
        val pc = Pc(this).connect()
        val id = pc.cancelledOffer()
        assertTrue(pc.isGone(id))
        pc.phone.receive(id, OfferStatus.FAILED)
        assertEquals(TransferState.CANCELLED, pc.stateAfterwards())
    }

    @Test
    fun `files that arrived are shown although a request was refused after the cancel`() = transferTest {
        val pc = Pc(this).connect()
        val id = pc.cancelledOffer()
        assertTrue(pc.isGone(id))
        pc.phone.receive(id, OfferStatus.DONE)
        pc.phone.awaitState(TransferState.DONE)
    }

    @Test
    fun `a refused request of another offer does not explain a failure`() = transferTest {
        val pc = Pc(this).connect()
        val id = pc.cancelledOffer()
        assertTrue(pc.isGone(first))
        pc.phone.receive(id, OfferStatus.FAILED)
        pc.phone.awaitState(TransferState.FAILED)
    }

    @Test
    fun `a late result counts only in the session of the cancel`() = transferTest {
        val pc = Pc(this).connect()
        val id = pc.cancelledOffer()
        pc.phone.transfers.ended(PC)
        pc.serving.cancel()
        pc.connect()
        pc.phone.receive(id, OfferStatus.DONE)
        assertEquals(TransferState.CANCELLED, pc.stateAfterwards())
    }

    @Test
    fun `no result is awaited for an offer that ended in another way`() = transferTest {
        val byPermission = Pc(this).connect()
        byPermission.phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
        val taken = byPermission.offeredId()
        byPermission.phone.allow(getsFiles = false)
        byPermission.phone.awaitState(TransferState.CANCELLED)
        byPermission.phone.receive(taken, OfferStatus.DONE)
        byPermission.phone.allow()
        assertEquals(TransferState.CANCELLED, byPermission.stateAfterwards())

        val byPc = Pc(this).connect()
        byPc.phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
        val cancelled = byPc.offeredId()
        byPc.phone.receive(cancelled, OfferStatus.CANCELLED)
        byPc.phone.awaitState(TransferState.CANCELLED)
        byPc.phone.receive(cancelled, OfferStatus.DONE)
        assertEquals(TransferState.CANCELLED, byPc.stateAfterwards())
    }

    @Test
    fun `a piece that is being read during the cancel is answered as gone`() = transferTest {
        for (failure in listOf(null, IOException("Closed."))) {
            val pc = Pc(this).connect()
            val gate = CompletableDeferred<Unit>()
            val isReading = CompletableDeferred<Unit>()
            val source = MemorySource.of("a" to ByteArray(10))
            pc.phone.transfers.send(PC, object : FileSource by source {
                override suspend fun read(entry: Int, position: Long, target: ByteBuffer) {
                    isReading.complete(Unit)
                    gate.await()
                    failure?.let { throw it }
                    source.read(entry, position, target)
                }
            })
            val id = pc.offeredId()
            pc.send(Message(MessageType.READ, ReadRequest(4u, id, 0, 0, 10).write()))
            isReading.await()
            pc.phone.transfers.cancel(1)
            gate.complete(Unit)
            assertEquals(ReadFailure(4u, ReadFailureReason.GONE), ReadFailure.read(pc.next(MessageType.READ_FAILED).content))
            pc.phone.receive(id, OfferStatus.FAILED)
            assertEquals(TransferState.CANCELLED, pc.stateAfterwards())
        }
    }

    @Test
    fun `a cancel while the list is fetched ends as cancelled`() = transferTest {
        val pc = Pc(this).connect()
        pc.offer(first)
        val request = pc.listRequest()
        pc.phone.receive(first, OfferStatus.CANCELLED)
        pc.fail(request.request, ReadFailureReason.GONE)
        assertEquals(TransferState.CANCELLED, pc.stateAfterwards())
        pc.untilSent("offer send false")
        assertEquals(listOf("accepted", "offer send false"), pc.phone.sent.toList())
    }

    @Test
    fun `a cancel of the PC while publishing is answered with the result`() = transferTest {
        for (failure in listOf(null, IOException("No access."))) {
            val gate = CompletableDeferred<Unit>()
            val pc = publishingFolder(this, gate)
            pc.phone.receive(first, OfferStatus.CANCELLED)
            pc.phone.memory.publishFailure = failure
            gate.complete(Unit)
            val told = if (failure == null) "done" else "failed"
            pc.untilSent(told)
            assertEquals(listOf("accepted", told), pc.phone.sent.toList())
        }
    }

    @Test
    fun `publishing ends a pause of this side`() = transferTest {
        val pc = Pc(this).connect()
        val creating = CompletableDeferred<Unit>()
        val publishing = CompletableDeferred<Unit>()
        pc.phone.memory.created = creating
        pc.offer(first)
        pc.answer(listOf(FileItem("a", 0, 0)))
        pc.phone.memory.isStoredOrPublished.await()
        pc.phone.transfers.pause(1)
        pc.untilSent("paused")
        pc.phone.memory.publishing = publishing
        creating.complete(Unit)
        val shown = pc.phone.transfer { it.isPublishing }
        val sent = pc.phone.sent.toList()
        publishing.complete(Unit)
        assertEquals(listOf(TransferState.RUNNING, false), listOf(shown.state, shown.isPausedHere))
        pc.phone.awaitState(TransferState.DONE)
        pc.untilSent("done")
        assertEquals(listOf("accepted", "paused", "running", "done"), pc.phone.sent.toList())
        assertFalse("done" in sent)
    }

    private suspend fun Pc.cancelledOffer(): String {
        phone.transfers.send(PC, MemorySource.of("a" to ByteArray(10)))
        val id = offeredId()
        phone.transfers.cancel(1)
        phone.awaitState(TransferState.CANCELLED)
        untilSent("cancelled")
        return id
    }

    private suspend fun Pc.isGone(id: String): Boolean {
        send(Message(MessageType.LIST, ListRequest(5u, id, 0).write()))
        return ReadFailure.read(next(MessageType.READ_FAILED).content) == ReadFailure(5u, ReadFailureReason.GONE)
    }

    private suspend fun Pc.stateAfterwards(): TransferState {
        phone.transfers.view.first { PC in it.receivers }
        phone.transfers.send(PC, MemorySource.of("later" to ByteArray(10)))
        phone.transfer { it.name == "later" }
        return phone.transfers.view.value.transfers.single { it.number == 1 }.state
    }

    private suspend fun Pc.staySilent() {
        until { phone.timer.sleeping(30_000) == 9 }
        phone.timer.advance(30_000)
        until { phone.timer.sleeping(30_000) == 1 || !serving.isActive }
        if (serving.isActive) phone.timer.advance(30_000)
        assertEquals("The other side does not answer.", serving.await())
        openFiles()
    }

    private suspend fun Pc.offeredId(): String {
        until { phone.sent.isNotEmpty() }
        return Offer.read(phone.sentMessages.receive().content).id
    }

    private class StuckSource : FileSource {
        override val name = "a"
        override val count = 1

        override suspend fun list() = listOf(SourceEntry("a", isFolder = false, size = 1_048_576, modified = 7))

        override suspend fun stampOf(entry: Int): FileStamp = Channel<FileStamp>().receive()

        override suspend fun read(entry: Int, position: Long, target: ByteBuffer) = Unit

        override fun close() = Unit
    }
}

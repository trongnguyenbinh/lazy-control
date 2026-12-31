package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.files.FilesConnection
import io.github.hlgaukll.lazycontrol.look.ContentAccess
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.manage.RingPlayer
import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.notices.NoticeActor
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import java.io.IOException
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.CopyOnWriteArraySet
import java.util.concurrent.atomic.AtomicInteger
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeout

val quick = LinkTimes(hello = 2_000, pairing = 5_000, secondDial = 300, retry = 300, filesRetry = 300, contentRetry = 300, lookWait = 500, announce = 100, afterUse = 200, shortestRetry = 100)

class MemoryStore(var saved: List<KnownPc> = emptyList()) : PcStore {
    var isBroken = false
    val threads = CopyOnWriteArraySet<Thread>()

    override fun load() = saved

    override fun save(pcs: List<KnownPc>) {
        threads += Thread.currentThread()
        if (isBroken) throw IOException("The disk is full.")
        saved = pcs
    }
}

class TestHandler : LinkHandler {
    val log = CopyOnWriteArrayList<String>()
    val files = AtomicInteger()
    var beforeEnd: suspend () -> Unit = {}

    override suspend fun started(pcId: String) {
        log += "started"
    }

    override suspend fun received(pcId: String, message: Message) {
        log += "received ${message.type}"
    }

    override suspend fun serveFiles(pcId: String, files: FilesConnection) {
        this.files.incrementAndGet()
        try {
            while (true) log += "files ${files.receive().type}"
        } finally {
            this.files.decrementAndGet()
        }
    }

    override suspend fun ended(pcId: String) {
        beforeEnd()
        log += "ended"
    }
}

object NoSound : RingPlayer {
    override fun start(number: Long) = Unit

    override fun stop() = Unit
}

object NoNotices : NoticeActor {
    override fun dismiss(key: String) = false

    override fun reply(key: String, text: String) = false
}

class TestLink(
    val identity: Identity,
    hub: DiscoveryHub? = null,
    known: List<KnownPc> = emptyList(),
    times: LinkTimes = quick,
    name: String = "Phone",
    controlled: ControlledDevice? = null,
    clock: Clock = Clock { System.nanoTime() / 1_000_000 },
    clipboard: SharedClipboard = SharedClipboard(clock) { _, _ -> },
    phone: ManagedPhone = ManagedPhone(NoSound, clock),
    pcs: ManagedPcs = ManagedPcs(clock),
    steered: SteeredPcs? = null,
    mirror: Mirror = Mirror(clock, NoNotices, { _, _ -> }, emptyList()),
    content: PhoneContent = PhoneContent(clock, hasPhotos = false, { ContentAccess() }, { })
) {
    val store = MemoryStore(known)
    val sockets = LoopbackSockets(hub)
    val handler = TestHandler()
    val trace = CopyOnWriteArrayList<Pair<LinkStep, Exception>>()
    private val device = controlled ?: ControlledDevice({ }, clock)
    val link = Link(
        identity, { name }, store, sockets, clock, handler, times, device, clipboard, phone, pcs, steered ?: SteeredPcs(clock, device), mirror, content
    ) { step, error ->
        trace += step to error
    }
    private var job: Job? = null

    suspend fun start() {
        job = scope.launch { link.run() }
        link.port.until { it != null }
    }

    suspend fun stop() {
        job?.cancelAndJoin()
    }

    fun confirm() = link.pairing.value?.digits?.let(link::confirmPairing)

    suspend fun address() = PcAddress("127.0.0.1", link.port.until { it != null }!!)

    suspend fun connectedTo(other: Identity) = link.connected.until { list -> list.any { it.id == other.id } }

    companion object {
        val scope = CoroutineScope(Dispatchers.Default)
    }
}

suspend fun <T> Flow<T>.until(limit: Long = 8_000, predicate: suspend (T) -> Boolean): T = withTimeout(limit) { first(predicate) }

suspend fun eventually(limit: Long = 8_000, condition: () -> Boolean) = withTimeout(limit) {
    while (!condition()) kotlinx.coroutines.delay(10)
}

package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.look.ContentAccess
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.manage.RingPlayer
import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.notices.NoticeActor
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import java.io.IOException
import java.net.BindException
import java.net.ServerSocket
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull

class Link(
    private val identity: Identity,
    private val name: () -> String,
    store: PcStore,
    private val sockets: NetworkSockets,
    clock: Clock,
    handler: LinkHandler,
    private val times: LinkTimes = LinkTimes(),
    private val controlled: ControlledDevice = ControlledDevice({ }, clock),
    private val clipboard: SharedClipboard = SharedClipboard(clock) { _, _ -> },
    private val phone: ManagedPhone = ManagedPhone(NoSound, clock),
    private val pcs: ManagedPcs = ManagedPcs(clock),
    private val steered: SteeredPcs = SteeredPcs(clock, controlled),
    private val mirror: Mirror = Mirror(clock, NoNotices, { _, _ -> }, emptyList()),
    private val content: PhoneContent = PhoneContent(clock, hasPhotos = false, { ContentAccess() }, { }),
    trace: (LinkStep, Exception) -> Unit = { _, _ -> }
) {
    private val linkEvents = LinkEvents()
    private val knownPcs = KnownPcs(store, linkEvents)
    private val nearbyList = NearbyList(identity.id, clock)
    private val sessions = Sessions(identity.id)
    private val ownFiles = MutableStateFlow(false)
    private val linkTrace = LinkTrace(trace)
    private val surroundings =
        SessionSurroundings(ownFiles, handler, clock, times, controlled, clipboard, phone, pcs, steered, mirror, content, linkTrace) { knownPcs.find(it) }
    private val connector = Connector(identity.id, name, sockets, SecureSockets(identity), clock, times, linkTrace)
    private val desk = PairingDesk(identity.id, connector, knownPcs, nearbyList, linkEvents, clock, times)
    private val dialer = Dialer(identity.id, connector, knownPcs, nearbyList, sessions, surroundings, linkEvents)
    private val entrance = Entrance(sockets, connector, knownPcs, sessions, desk, surroundings, linkEvents)
    private val listeningPort = MutableStateFlow<Int?>(null)
    private val edits = Dispatchers.IO.limitedParallelism(1)
    private val running = Mutex()

    @Volatile
    private var scope: CoroutineScope? = null

    val port: StateFlow<Int?> = listeningPort.asStateFlow()
    val known: StateFlow<List<KnownPc>> = knownPcs.all
    val nearby: StateFlow<List<NearbyPc>> = nearbyList.all
    val connected: StateFlow<List<ConnectedPc>> = sessions.connected
    val pairing: StateFlow<PairingView?> = desk.view
    val filesOn: StateFlow<Boolean> = ownFiles.asStateFlow()
    val events: SharedFlow<LinkEvent> = linkEvents.all

    var isPairingOpen: Boolean by desk::isOpen

    suspend fun run(): Unit = running.withLock {
        controlled.linkChanged(isOpen = true)
        steered.linkChanged(isOpen = true)
        val work = CoroutineScope(currentCoroutineContext().minusKey(Job) + Dispatchers.IO).async { keepListening() }
        try {
            work.await()
        } finally {
            withContext(NonCancellable + Dispatchers.IO) {
                controlled.linkChanged(isOpen = false)
                steered.linkChanged(isOpen = false)
                withTimeoutOrNull(times.farewell) { sessions.awaitControlSent() }
                work.cancelAndJoin()
            }
        }
    }

    suspend fun runWhile(needed: Flow<Boolean>): Unit = coroutineScope {
        var job: Job? = null
        needed.distinctUntilChanged().collectLatest { isNeeded ->
            if (!isNeeded) {
                delay(times.afterUse)
                job?.cancelAndJoin()
            } else if (job?.isActive != true) {
                job = launch { run() }
            }
        }
    }

    fun setFiles(isOn: Boolean) {
        ownFiles.value = isOn
    }

    suspend fun send(pcId: String, message: Message) {
        val session = sessions.find(pcId)?.takeIf { it.isRunning } ?: throw IOException("The other side is not connected.")
        session.send(message)
    }

    suspend fun pair(address: PcAddress, expectedId: String?): PairingResult {
        val work = scope?.async { desk.start(address, expectedId) } ?: return PairingResult.FAILED
        try {
            return work.await()
        } catch (_: CancellationException) {
            currentCoroutineContext().ensureActive()
            return PairingResult.CANCELLED
        } finally {
            work.cancel()
        }
    }

    fun confirmPairing(digits: String) {
        if (!controlled.isBusy) desk.confirm(digits)
    }

    fun cancelPairing() = desk.cancel()

    suspend fun allow(pcId: String, getsFiles: Boolean? = null, sendsFiles: Boolean? = null): Unit =
        edit(pcId) { it.copy(getsFiles = getsFiles ?: it.getsFiles, sendsFiles = sendsFiles ?: it.sendsFiles) }

    suspend fun allowControl(pcId: String, isAllowed: Boolean): Unit = edit(pcId) { it.copy(controls = isAllowed) }

    suspend fun allowClipboard(pcId: String, getsClipboard: Boolean? = null, sendsClipboard: Boolean? = null): Unit =
        edit(pcId) { it.copy(getsClipboard = getsClipboard ?: it.getsClipboard, sendsClipboard = sendsClipboard ?: it.sendsClipboard) }

    suspend fun allowManaging(pcId: String, isAllowed: Boolean): Unit = edit(pcId) { it.copy(managesPhone = isAllowed) }

    suspend fun allowMirror(pcId: String, change: (MirrorRights) -> MirrorRights): Unit = edit(pcId) { it.copy(mirror = change(it.mirror)) }

    suspend fun allowContent(pcId: String, change: (ContentRights) -> ContentRights): Unit =
        edit(pcId, { if (pcId in content.stopped.value) it.copy(content = it.content.copy(isStopped = true)) else it }) { it.copy(content = change(it.content)) }

    suspend fun forget(pcId: String): Unit = withContext(edits) {
        knownPcs.remove(pcId)
        sessions.find(pcId)?.stop(SessionStoppedException())
    }

    private suspend fun edit(pcId: String, now: (KnownPc) -> KnownPc = { it }, change: (KnownPc) -> KnownPc): Unit = withContext(edits) {
        knownPcs.update(pcId) { stored ->
            val old = now(stored)
            change(old).also { if (it.hasMoreRightsThan(old) && controlled.isBusy) throw IOException("A computer controls this device.") }
        }
    }

    private suspend fun keepListening() {
        while (true) {
            ignoringLostConnection(linkEvents::failed) { listen().use { runOn(it) } }
            delay(times.retry)
        }
    }

    private suspend fun runOn(listener: ServerSocket) {
        try {
            coroutineScope {
                scope = this
                listeningPort.value = listener.localPort
                launch { entrance.run(listener) }
                launch { dialer.run() }
                launch { knownPcs.all.collect { rightsChanged() } }
                launch { controlled.repeatKeys() }
                launch { clipboard.run() }
                launch { phone.run() }
                launch { pcs.run() }
                launch { steered.run() }
                launch { mirror.run() }
                launch { mirror.noticeViewer.floods.collect(::stopShowing) }
                launch { controlled.view.collect { steered.refresh() } }
                launch { Discovery(sockets, nearbyList, times) { announcement(listener.localPort) }.run() }
            }
        } finally {
            scope = null
            listeningPort.value = null
            nearbyList.clear()
        }
    }

    private suspend fun stopShowing(pcId: String) {
        try {
            allowMirror(pcId) { it.copy(showsNotices = false) }
        } catch (error: IOException) {
            linkEvents.failed(error)
        }
    }

    private fun rightsChanged() {
        controlled.refresh()
        clipboard.refresh()
        phone.refresh()
        mirror.refresh(knownPcs.all.value)
        content.refresh(knownPcs.all.value.map { it.id }.toSet())
    }

    private fun listen(): ServerSocket = try {
        sockets.listen(PcAddress.PREFERRED_PORT)
    } catch (_: BindException) {
        sockets.listen(ANY_PORT)
    }

    private fun announcement(port: Int) = Announcement(Hello.CURRENT_VERSION, identity.id, name(), port, DeviceKind.PHONE)

    private object NoSound : RingPlayer {
        override fun start(number: Long) = Unit

        override fun stop() = Unit
    }

    private object NoNotices : NoticeActor {
        override fun dismiss(key: String) = false

        override fun reply(key: String, text: String) = false
    }

    private companion object {
        const val ANY_PORT = 0
    }
}

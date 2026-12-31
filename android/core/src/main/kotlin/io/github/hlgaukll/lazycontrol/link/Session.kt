package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.clipboard.ContentSlot
import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.control.ControlPeer
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.files.FilesConnection
import io.github.hlgaukll.lazycontrol.files.Offer
import io.github.hlgaukll.lazycontrol.files.OfferKind
import io.github.hlgaukll.lazycontrol.look.ContentPeer
import io.github.hlgaukll.lazycontrol.look.LookMoment
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.pictures.AskedPictures
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import io.github.hlgaukll.lazycontrol.steering.SteeredPeer
import java.io.IOException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull

internal class SessionSurroundings(
    val ownFiles: StateFlow<Boolean>,
    val handler: LinkHandler,
    val clock: Clock,
    val times: LinkTimes,
    val controlled: ControlledDevice,
    val clipboard: SharedClipboard,
    val phone: ManagedPhone,
    val pcs: ManagedPcs,
    val steered: SteeredPcs,
    val mirror: Mirror,
    val content: PhoneContent,
    val trace: LinkTrace,
    val rightsOf: (String) -> KnownPc?
)

internal class Session(
    private val control: Connection,
    private val hello: Hello,
    val isOwn: Boolean,
    private val surroundings: SessionSurroundings
) {
    private val times = surroundings.times
    private val clock = surroundings.clock
    private val handler = surroundings.handler
    private val outbox = Outbox(control)
    private val stopped = CompletableDeferred<Exception>()
    private val filesOn = MutableStateFlow(FilesOn())
    private val shortTimes = MutableStateFlow(ShortTimes())
    private val peer = Peer()
    private val contentLink = ContentLink(peer.look, clock, times) { surroundings.content.serve(peer, { it.read(PhoneContent.asked) }, it::send) }
    private var hasData = isOwn
    private var files: Connection? = null

    private data class FilesOn(val told: Boolean? = null, val there: Boolean = false) {
        val both: Boolean get() = told == true && there
    }

    private inner class Peer : ControlPeer, PcPeer, SteeredPeer, MirrorPeer, ContentPeer {
        private val replies = Channel<Message>(MAX_REPLIES)
        private val unsent = MutableStateFlow(0)

        override val id: String get() = pcId
        override val name: String get() = hello.name
        override val isAllowed: Boolean get() = rights?.controls == true
        override val hasClipboard: Boolean get() = hello.hasClipboard
        override val getsClipboard: Boolean get() = hasClipboard && rights?.getsClipboard == true
        override val sendsClipboard: Boolean get() = hasClipboard && rights?.sendsClipboard == true
        override val managesPhone: Boolean get() = hello.hasPhoneState && rights?.managesPhone == true
        override val mirrorRights: MirrorRights get() = rights?.mirror?.takeIf { hello.hasMirror } ?: MirrorRights()
        override val contentRights: ContentRights get() = rights?.content ?: ContentRights()
        override val outgoing = ContentSlot()
        override val askedPictures = AskedPictures(clock)
        override val look = MutableStateFlow(LookMoment())
        private val rights: KnownPc? get() = surroundings.rightsOf(pcId)

        override fun post(message: Message) {
            unsent.update { it + 1 }
            if (replies.trySend(message).isFailure) stop(SessionStoppedException())
        }

        override fun setControl(isOn: Boolean) = change(isOn) { copy(control = it) }

        override fun setSteering(isOn: Boolean) = change(isOn) { copy(steering = it) }

        override fun setCountdown(isOn: Boolean) = change(isOn) { copy(countdown = it) }

        private fun change(isOn: Boolean, change: ShortTimes.(Long?) -> ShortTimes) {
            val since = if (isOn) clock.milliseconds() else null
            shortTimes.update { it.change(since) }
            if (isOn) post(Message(MessageType.ALIVE))
        }

        suspend fun run() {
            for (message in replies) {
                outbox.send(message)
                unsent.update { it - 1 }
            }
        }

        suspend fun awaitSent() {
            unsent.first { it == 0 }
            outbox.awaitSent()
        }
    }

    val pcId: String get() = control.peerId
    val token: String get() = hello.session
    val gone = CompletableDeferred<Unit>()

    @Volatile
    var isRunning = false
        private set

    val view: ConnectedPc get() = ConnectedPc(pcId, hello.name, hello.kind, hello.version, filesOn.value.there)

    fun stop(reason: Exception) {
        stopped.complete(reason)
    }

    private suspend fun stopAfter(error: IOException) = stop(if (currentCoroutineContext().isActive) error else SessionStoppedException())

    fun end() {
        stop(SessionStoppedException())
        outbox.end()
        gone.complete(Unit)
    }

    suspend fun send(message: Message) = outbox.send(message)

    suspend fun awaitControlSent() = firstOf({ awaitStopped() }) {
        if (!hello.hasControl) return@firstOf
        surroundings.steered.awaitTaken(peer)
        peer.awaitSent()
    }

    suspend fun run(data: Connection?, openFiles: suspend (suspend (Connection) -> Unit) -> Unit, openContent: OpenContent, changed: () -> Unit) {
        isRunning = true
        handler.started(pcId)
        try {
            firstOf({ awaitStopped() }) {
                launch { outbox.run() }
                launch { watch() }
                launch { peer.run() }
                tellConnected()
                if (hello.hasControl) launch { surroundings.steered.serve(peer, ::sendWhole) }
                if (hello.hasMirror) launch { surroundings.mirror.serve(peer, outbox::send) }
                if (data != null) launch { useData(data) }
                if (hello.hasFiles) launch { tellFilesOn() }
                if (hello.hasFiles && isOwn) launch { keepFiles(openFiles) }
                if (hello.hasContent && isOwn) launch { contentLink.keep(openContent) }
                launch { filesOn.collect { changed() } }
                while (true) handle(control.read(types))
            }
        } catch (error: IOException) {
            stopAfter(error)
            throw error
        } finally {
            stop(SessionStoppedException())
            tellDisconnected()
            outbox.end()
            withContext(NonCancellable) {
                surroundings.trace.tell(LinkStep.SESSION, stopped.await())
                handler.ended(pcId)
            }
        }
    }

    suspend fun serveData(connection: Connection, greet: suspend () -> Unit) {
        if (!claimData()) return
        try {
            whileRunning {
                greet()
                useData(connection)
            }
        } catch (error: IOException) {
            stopAfter(error)
            throw error
        } finally {
            stop(SessionStoppedException())
        }
    }

    suspend fun serveFiles(connection: Connection, greet: suspend () -> Unit) = whileRunning {
        within(times.hello) { filesOn.first { it.both } }
        within(times.hello) { greet() }
        runFiles(connection)
    }

    suspend fun serveContent(connection: Connection, look: Int, greet: suspend () -> Unit) = whileRunning {
        if (hello.hasContent) contentLink.take(connection, look, greet)
    }

    suspend fun whileRunning(work: suspend CoroutineScope.() -> Unit) = firstOf({ awaitStopped() }, work)

    private suspend fun awaitStopped() {
        stopped.await()
    }

    @Synchronized
    private fun claimData(): Boolean = !hasData.also { hasData = true }

    @Synchronized
    private fun replaceFiles(connection: Connection) {
        files?.close()
        files = connection
    }

    private suspend fun handle(message: Message) {
        when (message.type) {
            MessageType.ENTER, MessageType.LEAVE, MessageType.REPORT, MessageType.WRITE -> when {
                hello.hasControl -> takeInput(message)
                message.type == MessageType.ENTER -> outbox.send(Message(MessageType.ENTER_REPLY, Flag.write(false)))
            }
            MessageType.CONTROL_STATE, MessageType.ENTER_REPLY, MessageType.TAKE_BACK, MessageType.BLOCKED ->
                if (hello.hasControl) surroundings.steered.received(peer, message)
            MessageType.MANAGE -> surroundings.phone.received(peer, ManageCommand.read(message.content))
            MessageType.MANAGE_STATE -> surroundings.pcs.stateChanged(peer, ManageState.read(message.content))
            MessageType.MANAGE_REPLY -> surroundings.pcs.replied(peer, ManageReply.read(message.content))
            MessageType.CLIPBOARD_ON -> surroundings.clipboard.answered(peer, Flag.read(message.content))
            MessageType.NOTICES_ON, MessageType.NOTICE, MessageType.NOTICE_GONE, MessageType.NOTICE_ACT, MessageType.NOTICE_DONE,
            MessageType.PLAYING_ON, MessageType.PLAYING, MessageType.PLAYING_ACT, MessageType.IMAGE_ASK ->
                if (hello.hasMirror) surroundings.mirror.received(peer, message)
            MessageType.CONTENT_ON -> if (hello.hasContent) surroundings.content.received(peer, LookMoment.read(message.content))
            MessageType.FILES_ON -> {
                val isOn = Flag.read(message.content)
                if (hello.hasFiles) awaitTold()
                handler.received(pcId, message)
                changeFilesOn { it.copy(there = isOn) }
            }
            MessageType.OFFER -> if (Offer.read(message.content).kind !in computerKinds) handler.received(pcId, message)
            MessageType.OFFER_STATE -> handler.received(pcId, message)
            else -> Unit
        }
    }

    private fun takeInput(message: Message) {
        val isEntry = message.type == MessageType.ENTER
        if (isEntry) surroundings.steered.entering(peer)
        surroundings.controlled.received(peer, message)
        if (isEntry) surroundings.steered.refresh()
    }

    private suspend fun sendWhole(message: Message) {
        outbox.send(message)
        outbox.awaitSent()
    }

    private suspend fun useData(data: Connection): Unit = coroutineScope {
        launch { peer.outgoing.serve({ surroundings.clipboard.mayGet(peer) && !surroundings.controlled.isBusy }) { data.send(it) } }
        if (hello.hasMirror) launch { surroundings.mirror.servePictures(peer, data::send) }
        while (true) take(data.read(dataTypes))
    }

    private fun take(message: Message) = when {
        message.type != MessageType.IMAGE -> surroundings.clipboard.received(peer, message)
        hello.hasMirror -> surroundings.mirror.received(peer, message)
        else -> Unit
    }

    private fun tellConnected() {
        if (hello.hasControl) surroundings.controlled.connected(peer)
        if (hello.hasControl) surroundings.steered.connected(peer)
        if (hello.hasManaging) surroundings.phone.connected(peer)
        if (hello.hasManaging && hello.kind == DeviceKind.PC) surroundings.pcs.connected(peer)
        surroundings.clipboard.connected(peer)
        if (hello.hasMirror) surroundings.mirror.connected(peer)
        if (hello.hasContent) surroundings.content.connected(peer)
    }

    private fun tellDisconnected() {
        surroundings.controlled.disconnected(peer)
        surroundings.steered.disconnected(peer)
        surroundings.phone.disconnected(peer)
        surroundings.pcs.disconnected(peer)
        surroundings.clipboard.disconnected(peer)
        surroundings.mirror.disconnected(peer)
        surroundings.content.disconnected(peer)
    }

    private suspend fun watch() {
        while (true) {
            val since = shortTimes.value.since
            val now = clock.milliseconds()
            val heard = maxOf(control.lastHeard, since ?: control.lastHeard)
            val untilSilence = heard + (if (since == null) times.silence else times.controlSilence) - now
            val untilAlive = control.lastSent + (if (since == null) times.alive else times.controlAlive) - now
            if (untilSilence <= 0) return stop(silence(now - heard, isLate = untilSilence <= -times.alive))
            if (untilAlive <= 0) outbox.offer(Message(MessageType.ALIVE))
            withTimeoutOrNull(minOf(untilSilence, untilAlive).coerceAtLeast(SHORTEST_WAIT)) { shortTimes.first { it.since != since } }
        }
    }

    private fun silence(length: Long, isLate: Boolean) = if (isLate) SilenceAfterSleepException(length) else SilenceException(length)

    private suspend fun tellFilesOn() {
        surroundings.ownFiles.collect { isOn ->
            outbox.send(Message(MessageType.FILES_ON, Flag.write(isOn)))
            changeFilesOn { it.copy(told = isOn) }
        }
    }

    private suspend fun awaitTold() {
        combine(filesOn, surroundings.ownFiles) { state, isOn -> state.told == isOn }.first { it }
    }

    @Synchronized
    private fun changeFilesOn(change: (FilesOn) -> FilesOn) {
        filesOn.value = change(filesOn.value)
    }

    private suspend fun keepFiles(openFiles: suspend (suspend (Connection) -> Unit) -> Unit) {
        while (true) {
            filesOn.first { it.both }
            var isTurnedOff = false
            try {
                openFiles { isTurnedOff = runFiles(it) }
            } catch (_: IOException) {
                isTurnedOff = false
            }
            if (!isTurnedOff) delay(times.filesRetry)
        }
    }

    private suspend fun runFiles(connection: Connection): Boolean {
        replaceFiles(connection)
        val outbox = Outbox(connection)
        try {
            return firstOf({ !filesOn.first { !it.both }.both }) {
                val writing = launch { outbox.run() }
                handler.serveFiles(pcId, FilesConnection(connection, outbox))
                writing.cancel()
                false
            }
        } finally {
            outbox.end()
        }
    }

    private companion object {
        const val SHORTEST_WAIT = 50L
        const val MAX_REPLIES = 64
        val types = MessageType.on(Purpose.SESSION)
        val dataTypes = MessageType.on(Purpose.DATA)
        val computerKinds = setOf(OfferKind.COPY, OfferKind.DRAG)
    }
}

package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.KnownPc
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.ShownName
import java.io.IOException
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class Transfers(
    scope: CoroutineScope,
    private val known: StateFlow<List<KnownPc>>,
    private val isOn: StateFlow<Boolean>,
    private val session: FilesSession,
    private val folder: ReceivingFolder,
    private val timer: Timer = SystemTimer
) {
    private class Pc(val mail: SessionMail, val sending: Job) {
        var isOn = false
        var isSharing = false
    }

    private val work = CoroutineScope(scope.coroutineContext + SupervisorJob(scope.coroutineContext[Job]) + Dispatchers.Default)
    private val lock = Any()
    private val pcs = HashMap<String, Pc>()
    private val links = HashMap<String, MutableStateFlow<FileLink?>>()
    private val exchanges = Exchanges()
    private val pcShelf = PcShelf()
    private val activity = ActivityWatch(timer)
    private val chosenNames = FreeNames(folder.maxNameBytes, folder::isTaken)
    private val changes = Channel<Unit>(Channel.CONFLATED)
    private val shown = MutableStateFlow(TransfersView())
    private val cleaning = work.launch { deleteForgotten() }

    val view: StateFlow<TransfersView> = shown.asStateFlow()

    init {
        work.launch { known.collect { endForbidden() } }
        work.launch { isOn.collect { if (!it) switchedOff() } }
        work.launch { keepShown() }
        work.launch { activity.nextChange.collectLatest(::awaitNextActivity) }
    }

    suspend fun awaitReceivers(): Set<String> =
        timer.within(RECEIVER_LIMIT) { shown.map { it.receivers }.first { it.isNotEmpty() } }.orEmpty()

    fun send(pcId: String, source: FileSource): SendResult = start(pcId, source).also { if (it != SendResult.STARTED) source.close() }

    private fun start(pcId: String, source: FileSource): SendResult = changing {
        if (!canSend(pcId)) return SendResult.UNAVAILABLE
        val isFull = exchanges.openWith(pcId).count { it is OutgoingFiles } >= Exchanges.MAX_OPEN
        if (isFull || source.count > FileList.MAX_ITEMS) return SendResult.TOO_MANY
        val outgoing = OutgoingFiles(exchanges.nextNumber(), pcId, ShownName.clean(source.name, MAX_NAME_LENGTH), source)
        exchanges.add(outgoing)
        outgoing.job = work.launch { prepare(outgoing, source) }
        SendResult.STARTED
    }

    fun pause(number: Int) = setPaused(number, true)

    fun resume(number: Int) = setPaused(number, false)

    fun cancel(number: Int): Unit = changing {
        when (val exchange = exchanges.find(number)) {
            is IncomingFiles -> end(exchange, if (exchange.isFromShelf) OfferStatus.FAILED else OfferStatus.CANCELLED)
            is OutgoingFiles -> cancelSending(exchange)
            null -> Unit
        }
    }

    fun hide(number: Int): Unit = changing {
        exchanges.find(number)?.let { if (!it.isOpen) it.isHidden = true }
    }

    fun fetch(shelfNumber: Int): Unit = changing {
        val entry = pcShelf.openNumbered(shelfNumber)
        if (entry != null && maySend(entry.pcId) && fetchOf(entry) == null) {
            entry.wasAllowed = true
            receive(entry.pcId, entry.offer)
        }
    }

    fun removeFromShelf(shelfNumber: Int): Unit = changing {
        pcShelf.openNumbered(shelfNumber)?.let(::endShelved)
    }

    fun started(pcId: String): Unit = changing {
        pcs.remove(pcId)?.sending?.cancel()
        val mail = SessionMail { session.send(pcId, it) }
        pcs[pcId] = Pc(mail, work.launch { mail.run() })
        for (exchange in exchanges.openWith(pcId)) {
            exchange.pause.setThere(false)
            if (exchange is IncomingFiles) exchange.isConfirmed = false
        }
        for (entry in pcShelf.openOf(pcId)) entry.isConfirmed = false
    }

    suspend fun received(pcId: String, message: Message) {
        val pc = changing {
            when (message.type) {
                MessageType.FILES_ON -> setPcOn(pcId, Flag.read(message.content))
                MessageType.OFFER -> if (isSharing(pcId)) offered(pcId, Offer.read(message.content))
                MessageType.OFFER_STATE -> if (isSharing(pcId)) stateArrived(pcId, OfferState.read(message.content))
                else -> Unit
            }
            pcs[pcId]
        }
        pc?.mail?.awaitRoom()
    }

    suspend fun serveFiles(pcId: String, channel: FilesChannel): Unit = withContext(Dispatchers.Default) {
        val answers = FileAnswers(
            channel,
            find = { id -> offerFor(pcId, id) },
            answeredGone = { id -> synchronized(lock) { exchanges.sent(pcId, id)?.answeredGone() } },
            rulesBroken = ::endBroken,
            progressed = { changes.trySend(Unit) }
        )
        val link = FileLink(channel, answers, timer)
        val current = changing {
            startSharing(pcId)
            linkOf(pcId).also { it.value = link }
        }
        try {
            link.run()
        } finally {
            current.compareAndSet(link, null)
            link.close()
            changes.trySend(Unit)
        }
    }

    fun ended(pcId: String): Unit = changing {
        pcs.remove(pcId)?.sending?.cancel()
    }

    private inline fun <T> changing(change: () -> T): T = try {
        synchronized(lock, change)
    } finally {
        changes.trySend(Unit)
    }

    private fun mayGet(pcId: String) = isOn.value && known.value.any { it.id == pcId && it.getsFiles }

    private fun maySend(pcId: String) = isOn.value && known.value.any { it.id == pcId && it.sendsFiles }

    private fun canSend(pcId: String) = pcs[pcId]?.isSharing == true && mayGet(pcId)

    private fun linkOf(pcId: String) = links.getOrPut(pcId) { MutableStateFlow(null) }

    private fun isConnected(pcId: String) = pcs[pcId]?.isSharing == true && linkOf(pcId).value != null

    private fun offerFor(pcId: String, id: String): OutgoingFiles? =
        synchronized(lock) { (exchanges.openWith(pcId, id) as? OutgoingFiles)?.takeIf { mayGet(pcId) } }

    private fun fetchOf(entry: ShelfEntry) = exchanges.openWith(entry.pcId, entry.offer.id)

    private fun isSharing(pcId: String): Boolean {
        startSharing(pcId)
        return pcs[pcId]?.isSharing == true
    }

    private fun startSharing(pcId: String) {
        val pc = pcs[pcId] ?: return
        if (!isOn.value || !pc.isOn || pc.isSharing) return
        pc.isSharing = true
        for (exchange in exchanges.openWith(pcId)) {
            if (exchange is OutgoingFiles && exchange.files != null) offer(exchange)
            if (exchange is IncomingFiles && exchange.pause.isHere) post(exchange, OfferStatus.PAUSED)
        }
        if (exchanges.unconfirmed(pcId).isNotEmpty() || pcShelf.unconfirmed(pcId).isNotEmpty()) work.launch { endUnconfirmed(pcId, pc) }
    }

    private suspend fun endUnconfirmed(pcId: String, pc: Pc) {
        timer.sleep(CONFIRM_LIMIT)
        changing {
            if (pcs[pcId] !== pc) return
            exchanges.unconfirmed(pcId).forEach { it.tryEnd(GONE) }
            pcShelf.unconfirmed(pcId).forEach { it.isOpen = false }
        }
    }

    private fun setPcOn(pcId: String, isPcOn: Boolean) {
        val pc = pcs[pcId] ?: return
        pc.isOn = isPcOn
        if (isPcOn) return startSharing(pcId)
        pc.isSharing = false
        endSilently(pcId)
    }

    private fun switchedOff(): Unit = changing {
        pcs.values.forEach { it.isSharing = false }
        (exchanges.open.map { it.pcId } + pcShelf.open.map { it.pcId }).toSet().forEach(::endSilently)
    }

    private fun endSilently(pcId: String) {
        exchanges.openWith(pcId).forEach { it.tryEnd(CANCELLED) }
        pcShelf.openOf(pcId).forEach { it.isOpen = false }
    }

    private fun endForbidden(): Unit = changing {
        for (exchange in exchanges.open) {
            when (exchange) {
                is OutgoingFiles -> if (!mayGet(exchange.pcId)) end(exchange, OfferStatus.GONE)
                is IncomingFiles -> if (!exchange.isFromShelf && !maySend(exchange.pcId)) end(exchange, OfferStatus.CANCELLED)
            }
        }
        for (entry in pcShelf.open) {
            if (maySend(entry.pcId)) entry.wasAllowed = true else if (entry.wasAllowed) endShelved(entry)
        }
    }

    private fun endBroken(outgoing: OutgoingFiles): Unit = changing {
        if (outgoing.tryEnd(TransferEnd(TransferState.FAILED, TransferProblem.RulesBroken))) post(outgoing, OfferStatus.GONE)
    }

    private fun cancelSending(outgoing: OutgoingFiles) {
        if (!outgoing.tryEnd(CANCELLED)) return
        post(outgoing, OfferStatus.CANCELLED)
        pcs[outgoing.pcId]?.takeIf { it.isSharing }?.let(outgoing::awaitResult)
    }

    private fun end(exchange: Exchange, told: OfferStatus) {
        if (exchange.tryEnd(CANCELLED)) post(exchange, told)
    }

    private fun endShelved(entry: ShelfEntry) {
        entry.isOpen = false
        fetchOf(entry)?.tryEnd(CANCELLED)
        post(entry.pcId, entry.offer.id, OfferStatus.CANCELLED)
    }

    private fun setPaused(number: Int, isPaused: Boolean): Unit = changing {
        val exchange = exchanges.find(number)
        if (exchange is IncomingFiles && exchange.isPublishing) return
        if (exchange != null && exchange.isOpen && exchange.pause.setHere(isPaused)) {
            if (exchange is IncomingFiles) exchange.isStorageFull = false
            post(exchange, if (isPaused) OfferStatus.PAUSED else OfferStatus.RUNNING)
        }
    }

    private suspend fun prepare(outgoing: OutgoingFiles, source: FileSource) {
        val files = SentFiles.of(source, timer.date())
        changing {
            if (!outgoing.isOpen) return
            outgoing.prepared(files)
            if (files.isEmpty) {
                outgoing.tryEnd(TransferEnd(TransferState.FAILED, TransferProblem.FilesMissing))
            } else if (pcs[outgoing.pcId]?.isSharing == true) {
                offer(outgoing)
            }
        }
    }

    private fun offer(outgoing: OutgoingFiles) {
        if (!mayGet(outgoing.pcId)) return
        pcs[outgoing.pcId]?.mail?.post(Message(MessageType.OFFER, outgoing.offer().write()))
        if (outgoing.pause.isHere) post(outgoing, OfferStatus.PAUSED)
    }

    private fun offered(pcId: String, offer: Offer) {
        when (offer.kind) {
            OfferKind.SEND -> sendOffered(pcId, offer)
            OfferKind.SHELF -> shelfOffered(pcId, offer)
            OfferKind.COPY, OfferKind.DRAG -> Unit
        }
    }

    private fun sendOffered(pcId: String, offer: Offer) {
        val earlier = exchanges.received(pcId, offer.id)
        val open = exchanges.openWith(pcId).count { it is IncomingFiles && !it.isFromShelf }
        when {
            earlier != null -> {
                earlier.isConfirmed = true
                post(earlier, earlier.status)
            }
            offer.again -> post(pcId, offer.id, OfferStatus.CANCELLED)
            !maySend(pcId) || open >= Exchanges.MAX_OPEN -> post(pcId, offer.id, OfferStatus.REFUSED)
            else -> {
                post(pcId, offer.id, OfferStatus.ACCEPTED)
                receive(pcId, offer)
            }
        }
    }

    private fun shelfOffered(pcId: String, offer: Offer) {
        val earlier = pcShelf.find(pcId, offer.id)
        if (earlier == null) {
            pcShelf.add(ShelfEntry(exchanges.nextNumber(), pcId, offer).apply { wasAllowed = maySend(pcId) })
        } else if (earlier.isOpen) {
            earlier.isConfirmed = true
            (fetchOf(earlier) as? IncomingFiles)?.isConfirmed = true
        } else {
            post(pcId, offer.id, OfferStatus.CANCELLED)
        }
    }

    private fun receive(pcId: String, offer: Offer) {
        val incoming = IncomingFiles(exchanges.nextNumber(), pcId, offer, offer.kind == OfferKind.SHELF)
        incoming.download = Download(
            offer.id, linkOf(pcId), folder, chosenNames, incoming.pause,
            mayPublish = { startPublishing(incoming) },
            progressed = { changes.trySend(Unit) },
            storageFull = { pauseForStorage(incoming) }
        )
        exchanges.add(incoming)
        incoming.job = work.launch {
            cleaning.join()
            val end = incoming.download.run()
            changing { if (incoming.finish(end)) finished(incoming) }
        }
    }

    private fun startPublishing(incoming: IncomingFiles): Boolean = changing {
        if (!incoming.startPublishing()) return false
        if (incoming.pause.setHere(false)) post(incoming, OfferStatus.RUNNING)
        true
    }

    private fun finished(incoming: IncomingFiles) {
        post(incoming, incoming.status)
        if (incoming.status == OfferStatus.CANCELLED) pcShelf.find(incoming.pcId, incoming.id)?.isOpen = false
    }

    private fun pauseForStorage(incoming: IncomingFiles): Unit = changing {
        incoming.isStorageFull = true
        if (incoming.isOpen && incoming.pause.setHere(true)) post(incoming, OfferStatus.PAUSED)
    }

    private fun stateArrived(pcId: String, state: OfferState) {
        val isEnd = state.status == OfferStatus.GONE || state.status == OfferStatus.CANCELLED
        if (isEnd) pcShelf.openOf(pcId).find { it.offer.id == state.id }?.isOpen = false
        val exchange = exchanges.openWith(pcId, state.id) ?: return lateResult(pcId, state)
        if (exchange is OutgoingFiles) exchange.isKnownThere = true
        when (state.status) {
            OfferStatus.PAUSED -> exchange.pause.setThere(true)
            OfferStatus.RUNNING -> exchange.pause.setThere(false)
            else -> when (exchange) {
                is OutgoingFiles -> answered(exchange, state.status)
                is IncomingFiles -> if (isEnd) exchange.tryEnd(if (state.status == OfferStatus.GONE) GONE else CANCELLED)
            }
        }
    }

    private fun lateResult(pcId: String, state: OfferState) {
        val result = when (state.status) {
            OfferStatus.DONE -> TransferEnd(TransferState.DONE)
            OfferStatus.FAILED -> TransferEnd(TransferState.FAILED)
            else -> return
        }
        exchanges.sent(pcId, state.id)?.resultArrived(pcs[pcId], result)
    }

    private fun answered(outgoing: OutgoingFiles, status: OfferStatus) {
        when (status) {
            OfferStatus.ACCEPTED -> outgoing.isAccepted = true
            OfferStatus.REFUSED -> outgoing.tryEnd(TransferEnd(TransferState.REFUSED))
            OfferStatus.DONE -> outgoing.tryEnd(TransferEnd(TransferState.DONE))
            OfferStatus.FAILED -> outgoing.tryEnd(TransferEnd(TransferState.FAILED))
            OfferStatus.CANCELLED -> outgoing.tryEnd(CANCELLED)
            OfferStatus.PAUSED, OfferStatus.RUNNING, OfferStatus.REPLACED, OfferStatus.GONE -> Unit
        }
    }

    private fun post(exchange: Exchange, status: OfferStatus) = post(exchange.pcId, exchange.id, status)

    private fun post(pcId: String, id: String, status: OfferStatus) {
        val pc = pcs[pcId] ?: return
        if (pc.isSharing) pc.mail.post(Message(MessageType.OFFER_STATE, OfferState(id, status).write()))
    }

    private suspend fun deleteForgotten() {
        try {
            folder.deleteForgotten()
        } catch (_: IOException) {
            return
        } catch (error: CancellationException) {
            throw error
        } catch (_: RuntimeException) {
            return
        }
    }

    private suspend fun keepShown() {
        for (change in changes) {
            shown.value = synchronized(lock) { currentView() }
            delay(SHOWING_INTERVAL)
        }
    }

    private suspend fun awaitNextActivity(next: Long?) {
        if (next == null) return
        timer.sleep(next - timer.now())
        changes.trySend(Unit)
    }

    private fun currentView(): TransfersView {
        val views = exchanges.shown.map { it.view(isConnected(it.pcId)) }
        val open = exchanges.open.map { it to it.view(isConnected(it.pcId)).state }
        val shelf = pcShelf.open.filter { maySend(it.pcId) }
            .map { ShelfView(it.number, it.pcId, it.offer.name, it.offer.count, fetchOf(it) != null) }
        return TransfersView(views, shelf, pcs.keys.filter(::canSend).toSet(), activity.activityOf(open))
    }

    private companion object {
        const val RECEIVER_LIMIT = 15_000L
        const val CONFIRM_LIMIT = 5_000L
        const val SHOWING_INTERVAL = 100L
        const val MAX_NAME_LENGTH = 255
        val GONE = TransferEnd(TransferState.FAILED, TransferProblem.Gone)
        val CANCELLED = TransferEnd(TransferState.CANCELLED)
    }
}

package io.github.hlgaukll.lazycontrol.files

import java.util.concurrent.atomic.AtomicLong
import kotlinx.coroutines.Job

internal sealed class Exchange(val number: Int, val pcId: String, val id: String, val name: String, val count: Int) {
    val pause = PauseSwitch()
    var job: Job? = null
    var isHidden = false
    var waitingSince: Long? = null

    var end: TransferEnd? = null
        protected set

    val isOpen: Boolean get() = end == null

    open fun tryEnd(end: TransferEnd): Boolean {
        if (!isOpen) return false
        this.end = end
        stop()
        return true
    }

    abstract fun view(isConnected: Boolean): TransferView

    protected open fun stop() {
        job?.cancel()
    }

    protected fun stateOf(isConnected: Boolean, running: TransferState): TransferState = when {
        pause.isPaused -> TransferState.PAUSED
        !isConnected -> TransferState.WAITING
        else -> running
    }
}

internal class OutgoingFiles(number: Int, pcId: String, name: String, private val source: FileSource) :
    Exchange(number, pcId, OfferId.random(), name, source.count) {
    private val served = AtomicLong()
    private var totalBytes = 0L
    private var leftOut = emptyList<String>()
    private var cancelledIn: Any? = null
    private var isFailedByCancel = false

    var isKnownThere = false
    var isAccepted = false

    @Volatile
    var files: SentFiles? = null
        private set

    fun prepared(prepared: SentFiles) {
        files = prepared
        totalBytes = prepared.totalSize
        leftOut = prepared.leftOut
    }

    fun served(length: Int) {
        served.addAndGet(length.toLong())
    }

    fun awaitResult(session: Any) {
        cancelledIn = session
    }

    fun answeredGone() {
        if (cancelledIn != null) isFailedByCancel = true
    }

    fun resultArrived(session: Any?, result: TransferEnd) {
        if (cancelledIn == null || cancelledIn !== session) return
        cancelledIn = null
        if (result.state == TransferState.DONE || !isFailedByCancel) end = result
    }

    fun offer() = Offer(id, OfferKind.SEND, count, name, isKnownThere)

    override fun view(isConnected: Boolean): TransferView {
        val state = end?.state ?: when {
            files == null -> TransferState.PREPARING
            else -> stateOf(isConnected, if (isAccepted) TransferState.RUNNING else TransferState.OFFERED)
        }
        val done = if (state == TransferState.DONE) totalBytes else minOf(served.get(), totalBytes)
        return TransferView(number, pcId, name, count, false, state, done, totalBytes, pause.isHere, false, end?.problem, leftOut)
    }

    override fun stop() {
        super.stop()
        files = null
        source.close()
    }
}

internal class IncomingFiles(number: Int, pcId: String, offer: Offer, val isFromShelf: Boolean) :
    Exchange(number, pcId, offer.id, offer.name, offer.count) {
    lateinit var download: Download
    var isConfirmed = true
    var isStorageFull = false

    var isPublishing = false
        private set

    val status: OfferStatus get() = when (end?.state) {
        null -> OfferStatus.ACCEPTED
        TransferState.DONE -> OfferStatus.DONE
        TransferState.FAILED -> if (end?.problem == TransferProblem.RulesBroken) OfferStatus.CANCELLED else OfferStatus.FAILED
        else -> if (isFromShelf) OfferStatus.FAILED else OfferStatus.CANCELLED
    }

    fun startPublishing(): Boolean {
        isPublishing = isOpen
        return isPublishing
    }

    override fun tryEnd(end: TransferEnd): Boolean = !isPublishing && super.tryEnd(end)

    fun finish(end: TransferEnd): Boolean {
        isPublishing = false
        return tryEnd(end)
    }

    override fun view(isConnected: Boolean): TransferView {
        val end = end
        val state = end?.state ?: if (isPublishing) TransferState.RUNNING else stateOf(isConnected, TransferState.RUNNING)
        val problem = if (end == null && isStorageFull) TransferProblem.StorageFull else end?.problem
        return TransferView(
            number, pcId, name, count, true, state, download.doneBytes, download.totalBytes, pause.isHere, isPublishing, problem,
            download.missing
        )
    }
}

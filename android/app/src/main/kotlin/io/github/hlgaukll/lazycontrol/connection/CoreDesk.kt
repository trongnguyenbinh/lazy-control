package io.github.hlgaukll.lazycontrol.connection

import io.github.hlgaukll.lazycontrol.files.FileSource
import io.github.hlgaukll.lazycontrol.files.SendResult
import io.github.hlgaukll.lazycontrol.files.TransferActivity
import io.github.hlgaukll.lazycontrol.files.TransferProblem
import io.github.hlgaukll.lazycontrol.files.TransferState
import io.github.hlgaukll.lazycontrol.files.TransferView
import io.github.hlgaukll.lazycontrol.files.Transfers
import io.github.hlgaukll.lazycontrol.files.TransfersView
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Deferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class CoreDesk(private val scope: CoroutineScope, private val created: Deferred<Transfers?>) : TransferDesk {
    private val calls = Dispatchers.IO.limitedParallelism(1)
    private val shown = MutableStateFlow(DeskView())

    override val view: StateFlow<DeskView> = shown.asStateFlow()

    init {
        scope.launch {
            created.await()?.view?.collect { shown.value = viewOf(it) }
        }
    }

    override suspend fun send(pcId: String, source: FileSource): SendOutcome = withContext(NonCancellable + calls) {
        val transfers = if (created.isCompleted) created.await() else null
        if (transfers == null) source.close()
        when (transfers?.send(pcId, source)) {
            SendResult.STARTED -> SendOutcome.STARTED
            SendResult.TOO_MANY -> SendOutcome.TOO_MANY
            SendResult.UNAVAILABLE, null -> SendOutcome.UNAVAILABLE
        }
    }

    override fun pause(number: Int) = withTransfers { it.pause(number) }

    override fun resume(number: Int) = withTransfers { it.resume(number) }

    override fun cancel(number: Int) = withTransfers { it.cancel(number) }

    override fun hide(number: Int) = withTransfers { it.hide(number) }

    override fun fetch(shelfNumber: Int) = withTransfers { it.fetch(shelfNumber) }

    override fun removeFromShelf(shelfNumber: Int) = withTransfers { it.removeFromShelf(shelfNumber) }

    private fun withTransfers(action: (Transfers) -> Unit) {
        scope.launch(calls) { created.await()?.let(action) }
    }

    private fun viewOf(core: TransfersView) = DeskView(
        core.transfers.map(::itemOf),
        core.shelf.map { ShelfItem(it.number, it.pcId, it.name, it.count, it.isFetching) },
        core.receivers,
        when (core.activity) {
            TransferActivity.NONE -> Work.NONE
            TransferActivity.PAUSED -> Work.PAUSED
            TransferActivity.WAITING -> Work.WAITING
            TransferActivity.WORKING -> Work.WORKING
        }
    )

    private fun itemOf(core: TransferView): TransferItem {
        val problem = core.problem
        return TransferItem(
            core.number, core.pcId, core.name, core.count, core.isIncoming, statusOf(core.state), core.doneBytes, core.totalBytes,
            core.isPausedHere, problem?.let(::troubleOf), (problem as? TransferProblem.NoSpace)?.missingBytes ?: 0, core.missing,
            core.isPublishing
        )
    }

    private fun statusOf(state: TransferState) = when (state) {
        TransferState.PREPARING -> TransferStatus.PREPARING
        TransferState.OFFERED -> TransferStatus.OFFERED
        TransferState.WAITING -> TransferStatus.WAITING
        TransferState.RUNNING -> TransferStatus.RUNNING
        TransferState.PAUSED -> TransferStatus.PAUSED
        TransferState.DONE -> TransferStatus.DONE
        TransferState.FAILED -> TransferStatus.FAILED
        TransferState.REFUSED -> TransferStatus.REFUSED
        TransferState.CANCELLED -> TransferStatus.CANCELLED
    }

    private fun troubleOf(problem: TransferProblem) = when (problem) {
        is TransferProblem.NoSpace -> Trouble.NO_SPACE
        TransferProblem.StorageFull -> Trouble.STORAGE_FULL
        TransferProblem.StorageUnavailable -> Trouble.STORAGE_UNAVAILABLE
        TransferProblem.Gone -> Trouble.GONE
        TransferProblem.RulesBroken -> Trouble.RULES_BROKEN
        TransferProblem.NoAnswer -> Trouble.NO_ANSWER
        TransferProblem.FilesMissing -> Trouble.FILES_MISSING
    }
}

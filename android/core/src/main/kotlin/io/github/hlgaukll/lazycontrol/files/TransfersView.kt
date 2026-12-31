package io.github.hlgaukll.lazycontrol.files

enum class TransferState { PREPARING, OFFERED, WAITING, RUNNING, PAUSED, DONE, FAILED, REFUSED, CANCELLED }

sealed interface TransferProblem {
    data class NoSpace(val missingBytes: Long) : TransferProblem

    data object StorageFull : TransferProblem

    data object StorageUnavailable : TransferProblem

    data object Gone : TransferProblem

    data object RulesBroken : TransferProblem

    data object NoAnswer : TransferProblem

    data object FilesMissing : TransferProblem
}

enum class TransferActivity { NONE, PAUSED, WAITING, WORKING }

enum class SendResult { STARTED, UNAVAILABLE, TOO_MANY }

data class TransferView(
    val number: Int,
    val pcId: String,
    val name: String,
    val count: Int,
    val isIncoming: Boolean,
    val state: TransferState,
    val doneBytes: Long,
    val totalBytes: Long,
    val isPausedHere: Boolean,
    val isPublishing: Boolean,
    val problem: TransferProblem?,
    val missing: List<String>
) {
    val isEnded: Boolean get() = state >= TransferState.DONE
}

data class ShelfView(val number: Int, val pcId: String, val name: String, val count: Int, val isFetching: Boolean)

data class TransfersView(
    val transfers: List<TransferView> = emptyList(),
    val shelf: List<ShelfView> = emptyList(),
    val receivers: Set<String> = emptySet(),
    val activity: TransferActivity = TransferActivity.NONE
)

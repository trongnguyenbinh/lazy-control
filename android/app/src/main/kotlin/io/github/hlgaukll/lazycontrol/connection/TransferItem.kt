package io.github.hlgaukll.lazycontrol.connection

enum class TransferStatus { PREPARING, OFFERED, WAITING, RUNNING, PAUSED, DONE, FAILED, REFUSED, CANCELLED }

enum class Trouble { NO_SPACE, STORAGE_FULL, STORAGE_UNAVAILABLE, GONE, RULES_BROKEN, NO_ANSWER, FILES_MISSING }

data class TransferItem(
    val number: Int,
    val pcId: String,
    val name: String,
    val count: Int,
    val isIncoming: Boolean,
    val status: TransferStatus,
    val doneBytes: Long = 0,
    val totalBytes: Long = 0,
    val isPausedHere: Boolean = false,
    val trouble: Trouble? = null,
    val neededBytes: Long = 0,
    val missing: List<String> = emptyList(),
    val isPublishing: Boolean = false
) {
    val isEnded: Boolean get() = status >= TransferStatus.DONE
    val canCancel: Boolean get() = !isEnded && !isPublishing
    val canPause: Boolean get() = canCancel && !isPausedHere
    val canResume: Boolean get() = canCancel && isPausedHere
    val progress: Float get() = if (totalBytes <= 0) 0f else (doneBytes.toDouble() / totalBytes).toFloat().coerceIn(0f, 1f)
}

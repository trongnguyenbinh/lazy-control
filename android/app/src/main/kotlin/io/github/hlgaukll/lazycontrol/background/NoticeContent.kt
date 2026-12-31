package io.github.hlgaukll.lazycontrol.background

import io.github.hlgaukll.lazycontrol.connection.TransferItem
import io.github.hlgaukll.lazycontrol.connection.TransferStatus

enum class NoticeKind { READY, WAITING, PAUSED, RUNNING }

data class NoticeContent(
    val kind: NoticeKind,
    val count: Int = 0,
    val doneBytes: Long = 0,
    val totalBytes: Long = 0,
    val canPause: Boolean = false,
    val canResume: Boolean = false,
    val canCancel: Boolean = true
) {
    val hasTransfers: Boolean get() = count > 0

    companion object {
        private val waiting = setOf(TransferStatus.WAITING, TransferStatus.OFFERED)

        fun of(transfers: List<TransferItem>): NoticeContent {
            val open = transfers.filter { !it.isEnded }
            val kind = when {
                open.isEmpty() -> NoticeKind.READY
                open.all { it.status == TransferStatus.PAUSED } -> NoticeKind.PAUSED
                open.all { it.status == TransferStatus.PAUSED || it.status in waiting } -> NoticeKind.WAITING
                else -> NoticeKind.RUNNING
            }
            val canPause = open.any { it.canPause }
            val canResume = !canPause && open.any { it.canResume }
            val canCancel = open.isEmpty() || open.any { it.canCancel }
            return NoticeContent(
                kind, open.size, open.sumOf { it.doneBytes }, open.sumOf { it.totalBytes }, canPause, canResume, canCancel
            )
        }
    }
}

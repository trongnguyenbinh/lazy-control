package io.github.hlgaukll.lazycontrol.pages.home

import androidx.annotation.StringRes
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.link.ManageReason
import io.github.hlgaukll.lazycontrol.link.PcCountdown
import io.github.hlgaukll.lazycontrol.manage.NoticeKind
import io.github.hlgaukll.lazycontrol.manage.PcAction
import io.github.hlgaukll.lazycontrol.manage.PcNotice

@StringRes
internal fun textOf(notice: PcNotice): Int = when (notice.kind) {
    NoticeKind.NOT_CONFIRMED -> R.string.manage_not_confirmed
    NoticeKind.CANCELLED -> R.string.manage_cancelled
    NoticeKind.ENDING -> if (notice.action == PcAction.RESTART) R.string.manage_restarting else R.string.manage_shutting_down
    NoticeKind.REFUSED, NoticeKind.FAILED -> textOf(notice.reason)
}

@StringRes
private fun textOf(reason: ManageReason?): Int = when (reason) {
    ManageReason.NOT_ALLOWED -> R.string.manage_refused
    ManageReason.BUSY -> R.string.manage_busy
    ManageReason.UNAVAILABLE -> R.string.manage_unavailable
    ManageReason.LOCKED -> R.string.manage_pc_locked
    ManageReason.STOPPED -> R.string.manage_stopped
    ManageReason.ERROR, null -> R.string.manage_failed
}

@StringRes
internal fun textOf(countdown: PcCountdown): Int = when (countdown) {
    PcCountdown.RESTART -> R.string.manage_countdown_restart
    PcCountdown.SHUT_DOWN -> R.string.manage_countdown_shut_down
}

@StringRes
internal fun missingRightOf(pc: PairedPc): Int = if (pc.isTooOldToManage) R.string.manage_pc_too_old else R.string.manage_not_allowed

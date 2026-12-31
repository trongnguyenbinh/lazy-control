package io.github.hlgaukll.lazycontrol.manage

import io.github.hlgaukll.lazycontrol.link.ManageReason
import io.github.hlgaukll.lazycontrol.link.PcCountdown
import io.github.hlgaukll.lazycontrol.link.PcState

enum class NoticeKind { NOT_CONFIRMED, REFUSED, FAILED, CANCELLED, ENDING }

data class PcNotice(val action: PcAction, val kind: NoticeKind, val reason: ManageReason? = null)

data class PcView(val state: PcState? = null, val ownCountdown: PcAction? = null, val notice: PcNotice? = null) {
    fun runningCountdown(): PcCountdown? = when (ownCountdown) {
        PcAction.RESTART -> PcCountdown.RESTART
        PcAction.SHUT_DOWN -> PcCountdown.SHUT_DOWN
        else -> state?.countdown
    }
}

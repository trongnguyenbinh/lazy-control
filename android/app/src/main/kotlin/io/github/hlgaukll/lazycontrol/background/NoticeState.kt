package io.github.hlgaukll.lazycontrol.background

import io.github.hlgaukll.lazycontrol.control.ControlView

internal data class NoticeState(
    val content: NoticeContent,
    val control: ControlView,
    val speed: Long = 0,
    val isAllowRefused: Boolean = false,
    val canSendClipboard: Boolean = false
) {
    val offersClipboard: Boolean get() = canSendClipboard && !content.hasTransfers && control.controller == null
}

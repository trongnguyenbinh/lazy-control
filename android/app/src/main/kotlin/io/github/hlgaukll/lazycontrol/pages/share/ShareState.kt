package io.github.hlgaukll.lazycontrol.pages.share

import io.github.hlgaukll.lazycontrol.clip.NotSent
import io.github.hlgaukll.lazycontrol.pages.Receiver

enum class SharePhase { READY, WAITING, NO_PC, REFUSED, SENT }

data class ShareState(
    val count: Int = 0,
    val refused: Int = 0,
    val isWithheld: Boolean = false,
    val names: List<String> = emptyList(),
    val receivers: List<Receiver> = emptyList(),
    val phase: SharePhase = SharePhase.READY,
    val sentTo: String = "",
    val characters: Int = 0,
    val reason: NotSent? = null
) {
    val isText: Boolean get() = characters > 0
    val isEmpty: Boolean get() = count == 0 && !isText
    val canSend: Boolean get() = !isEmpty && phase != SharePhase.SENT && reason != NotSent.TEXT_TOO_LARGE
}

interface ShareActions {
    fun send(pcId: String?)
}

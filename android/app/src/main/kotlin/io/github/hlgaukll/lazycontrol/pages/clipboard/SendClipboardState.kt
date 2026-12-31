package io.github.hlgaukll.lazycontrol.pages.clipboard

import io.github.hlgaukll.lazycontrol.clip.NotSent

enum class SendClipboardPhase { ASKING, WAITING, SENT, NOT_SENT }

data class SendClipboardState(
    val phase: SendClipboardPhase = SendClipboardPhase.ASKING,
    val reason: NotSent? = null,
    val sentTo: List<String> = emptyList()
) {
    companion object {
        fun refused(reason: NotSent) = SendClipboardState(SendClipboardPhase.NOT_SENT, reason)

        fun sentTo(names: List<String>) = if (names.isEmpty()) refused(NotSent.LOST) else SendClipboardState(SendClipboardPhase.SENT, sentTo = names)
    }
}

package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import io.github.hlgaukll.lazycontrol.clipboard.ContentFault

sealed interface ClipReading {
    class Read(val content: ClipboardContent) : ClipReading

    class Refused(val reason: NotSent) : ClipReading

    companion object {
        fun of(content: ClipboardContent): ClipReading {
            val tooLarge = if (content is ClipboardContent.Text) NotSent.TEXT_TOO_LARGE else NotSent.PICTURE_TOO_LARGE
            return when (content.fault) {
                null -> Read(content)
                ContentFault.EMPTY -> Refused(NotSent.NOTHING)
                ContentFault.TOO_LARGE -> Refused(tooLarge)
                ContentFault.NOT_A_PICTURE -> Refused(NotSent.NOT_READ)
            }
        }
    }
}

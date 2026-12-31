package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent

enum class ClipNote {
    TOO_LONG,
    REFUSED;

    companion object {
        private const val MAX_UNITS = 200_000

        fun of(content: ClipboardContent): ClipNote? = TOO_LONG.takeIf { content is ClipboardContent.Text && content.text.length > MAX_UNITS }
    }
}

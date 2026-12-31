package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent

fun interface ClipPlace {
    fun set(pcId: String, content: ClipboardContent): Boolean
}

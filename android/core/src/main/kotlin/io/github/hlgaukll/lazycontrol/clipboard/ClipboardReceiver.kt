package io.github.hlgaukll.lazycontrol.clipboard

fun interface ClipboardReceiver {
    fun received(pcId: String, content: ClipboardContent)
}

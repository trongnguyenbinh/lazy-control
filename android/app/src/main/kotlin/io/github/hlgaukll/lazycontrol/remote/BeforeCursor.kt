package io.github.hlgaukll.lazycontrol.remote

internal fun beforeCursor(text: CharSequence, selectionStart: Int, selectionEnd: Int, length: Int): String? {
    if (selectionStart != selectionEnd || length < 0 || selectionStart !in length..text.length) return null
    return text.substring(selectionStart - length, selectionStart)
}

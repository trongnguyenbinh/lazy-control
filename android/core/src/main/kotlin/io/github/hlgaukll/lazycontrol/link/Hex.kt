package io.github.hlgaukll.lazycontrol.link

internal object Hex {
    fun isLowerCase(text: String, length: Int): Boolean = text.length == length && text.all { it in '0'..'9' || it in 'a'..'f' }
}

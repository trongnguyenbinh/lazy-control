package io.github.hlgaukll.lazycontrol.link

internal object ShownName {
    const val MAX_DEVICE_LENGTH = 64
    private const val NO_NAME = "?"

    fun clean(name: String, maxLength: Int): String {
        val readable = name.filterIndexed { index, char -> !char.isISOControl() && !Unicode.isLoneSurrogate(name, index) }
        return Unicode.cut(readable, maxLength).ifEmpty { NO_NAME }
    }
}

package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.Unicode
import io.github.hlgaukll.lazycontrol.link.refuse

object WrittenText {
    internal const val MAX_LENGTH = 5_000
    private const val ALLOWED_CONTROLS = "\n\t"

    fun read(content: ByteArray): String {
        val text = Unicode.decode(content)
        if (text.length !in 1..MAX_LENGTH) refuse("The text to type has a length that is not allowed.")
        if (text.any { it.isISOControl() && it !in ALLOWED_CONTROLS }) refuse("The text to type has a control character.")
        return text
    }

    internal fun clean(text: String): String {
        val lines = text.replace("\r\n", "\n").replace('\r', '\n')
        return lines.filterIndexed { index, char -> (!char.isISOControl() || char in ALLOWED_CONTROLS) && !Unicode.isLoneSurrogate(lines, index) }
    }
}

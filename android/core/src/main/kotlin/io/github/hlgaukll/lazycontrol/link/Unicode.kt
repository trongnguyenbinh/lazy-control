package io.github.hlgaukll.lazycontrol.link

import java.nio.charset.CharacterCodingException

internal object Unicode {
    fun isWellFormed(text: String): Boolean = text.indices.none { isLoneSurrogate(text, it) }

    fun isLoneSurrogate(text: String, index: Int): Boolean {
        val char = text[index]
        return when {
            char.isHighSurrogate() -> text.getOrNull(index + 1)?.isLowSurrogate() != true
            char.isLowSurrogate() -> text.getOrNull(index - 1)?.isHighSurrogate() != true
            else -> false
        }
    }

    fun decode(content: ByteArray): String = try {
        content.decodeToString(throwOnInvalidSequence = true)
    } catch (_: CharacterCodingException) {
        refuse("The content is not UTF-8.")
    }

    fun cut(text: String, maxLength: Int): String {
        val start = text.take(maxLength)
        val splitsPair = start.length < text.length && start.lastOrNull()?.isHighSurrogate() == true
        return if (splitsPair) start.dropLast(1) else start
    }
}

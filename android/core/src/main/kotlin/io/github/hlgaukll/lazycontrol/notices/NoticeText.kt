package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.Unicode

internal object NoticeText {
    const val MAX_APP = 64
    const val MAX_APP_ID = 255
    const val MAX_LINE = 200
    const val MAX_TEXT = 1_000
    private const val LINE_FEED = '\n'
    private val BREAK = Regex("[\\r\\n\\t]+")
    private val LINE_END = Regex("\\r\\n?")

    fun line(text: String): String? = clean(text) { !it.isISOControl() }

    fun lines(text: String): String? = clean(text) { it == LINE_FEED || !it.isISOControl() }

    fun cutLine(text: String?): String? = text?.replace(BREAK, " ")?.trim()?.let(::line)?.let { Unicode.cut(it, MAX_LINE) }

    fun cutLines(text: String?): String? =
        text?.replace(LINE_END, "\n")?.replace('\t', ' ')?.trim()?.let(::lines)?.let { Unicode.cut(it, MAX_TEXT) }

    fun isReply(text: String): Boolean = text.length in 1..MAX_TEXT && text.none { it.isISOControl() && it != LINE_FEED }

    private fun clean(text: String, isKept: (Char) -> Boolean): String? =
        text.filterIndexed { index, char -> isKept(char) && !Unicode.isLoneSurrogate(text, index) }.ifEmpty { null }
}

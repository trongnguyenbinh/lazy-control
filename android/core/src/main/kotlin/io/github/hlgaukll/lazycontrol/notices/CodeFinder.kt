package io.github.hlgaukll.lazycontrol.notices

import java.text.Normalizer

class CodeFinder(words: List<String>) {
    private val word: Regex? = words.map { plain(it).trim() }.filter { it.isNotEmpty() }
        .flatMap { listOf(it, withoutMarks(it)) }.distinct()
        .takeIf { it.isNotEmpty() }?.joinToString("|", "(?<![\\p{L}\\p{M}])(?:", ")(?![\\p{L}\\p{M}])", transform = ::patternOf)?.toRegex()

    fun hasCode(text: String): Boolean {
        val plain = plain(text)
        return word?.containsMatchIn(plain) == true && (DIGITS.containsMatchIn(plain) || MIXED.containsMatchIn(plain))
    }

    private fun patternOf(word: String) = word.split(GAP).joinToString("[\\s\\p{Pd}]{0,3}") { Regex.escape(it) }

    private fun plain(text: String) = Normalizer.normalize(text.replace(INVISIBLE, ""), Normalizer.Form.NFKC).lowercase()
        .replace(DIGIT) { Character.digit(it.value.codePointAt(0), 10).toString() }

    private fun withoutMarks(text: String) = Normalizer.normalize(text, Normalizer.Form.NFD).replace(MARK, "").replace('\u0111', 'd')

    private companion object {
        val INVISIBLE = Regex("\\p{Cf}")
        val DIGIT = Regex("\\p{Nd}")
        val MARK = Regex("\\p{M}")
        val GAP = Regex("[\\s\\p{Pd}]+")
        val DIGITS = Regex("[0-9](?:[\\s\\p{Pd}\\p{M}._*]{0,3}[0-9]){3}")
        val MIXED = Regex("(?<![\\p{L}\\p{N}])(?=[a-z\\p{Pd}]{0,12}[0-9])(?:[a-z0-9]\\p{Pd}?){4}")
    }
}

package io.github.hlgaukll.lazycontrol.steering

import java.text.BreakIterator
import java.util.Locale

internal object Characters {
    private const val LETTER = "a"

    fun endsOf(text: String): List<Int> {
        val characters = BreakIterator.getCharacterInstance(Locale.ROOT)
        characters.setText(text)
        characters.first()
        return generateSequence { characters.next().takeIf { it != BreakIterator.DONE } }.toList()
    }

    fun joinsBefore(text: String): Boolean = endsOf(LETTER + text).first() > LETTER.length

    fun withoutLast(text: String): String = text.take(endsOf(text).dropLast(1).lastOrNull() ?: 0)
}

package io.github.hlgaukll.lazycontrol.control

import java.text.Normalizer

internal class Letter(val base: Char, val mark: Mark, private val isUpper: Boolean, val keys: List<TypedKey>) {
    val isVowel: Boolean get() = base in VOWELS

    fun with(mark: Mark, key: TypedKey? = null) = Letter(base, mark, isUpper, keys + listOfNotNull(key))

    fun bare() = Letter(base, Mark.NONE, isUpper, keys.take(1))

    fun isHorned(base: Char): Boolean = this.base == base && mark == Mark.HORN

    fun show(tone: Tone): Char {
        if (mark == Mark.STROKE) return if (isUpper) UPPER_STROKE else LOWER_STROKE
        val letter = if (isUpper) base.uppercaseChar() else base
        return Normalizer.normalize("$letter${mark.combining}${tone.combining}", Normalizer.Form.NFC).single()
    }

    companion object {
        private const val VOWELS = "aeiouy"
        private const val LOWER_STROKE = '\u0111'
        private const val UPPER_STROKE = '\u0110'

        fun of(key: TypedKey) = Letter(key.char.lowercaseChar(), Mark.NONE, key.char.isUpperCase(), listOf(key))
    }
}

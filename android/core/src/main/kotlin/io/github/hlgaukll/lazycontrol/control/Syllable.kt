package io.github.hlgaukll.lazycontrol.control

internal class Syllable(private val letters: List<Letter>, private val tone: Tone = Tone.NONE) {
    private val start = startOfVowels()
    private val end = (start until letters.size).firstOrNull { !letters[it].isVowel } ?: letters.size
    private val first = baseOf(0, start)
    private val last = baseOf(end, letters.size)

    val withoutLast: List<Letter>
        get() = if (hasOpenPair) letters.dropLast(2) + letters[start].bare() else letters.dropLast(1)

    val vowels: IntRange get() = start until end

    private val isBreveAlone: Boolean
        get() = end - start == 1 && letters[start].mark == Mark.BREVE

    private val hasOpenPair: Boolean
        get() = end == letters.size && end - start == 2 && letters[start].isHorned('u') && letters[start + 1].isHorned('o')

    val isPossible: Boolean
        get() = when {
            first == LONELY_Q -> letters.size == 1 || letters.size == 2 && letters[1].base == 'u' && letters[1].mark == Mark.NONE
            first !in firstConsonants -> false
            start == letters.size -> true
            last == BARE_K && !isBreveAlone -> false
            last in stops && tone !in tonesOfStops -> false
            else -> last in lastConsonants && vowelGroups.any(::fits)
        }

    val tonePlace: Int?
        get() {
            val size = end - start
            val marked = vowels.lastOrNull { letters[it].mark != Mark.NONE }
            return when {
                size == 0 -> null
                marked != null -> marked
                size == 1 || size == 2 && last.isEmpty() -> start
                else -> start + 1
            }
        }

    fun show(): String = letters.withIndex().joinToString("") { (index, letter) ->
        val shown = if (index == start && hasOpenPair) letter.with(Mark.NONE) else letter
        shown.show(if (index == tonePlace) tone else Tone.NONE).toString()
    }

    private fun startOfVowels(): Int {
        val index = letters.indexOfFirst { it.isVowel }
        if (index < 0) return letters.size
        val isConsonant = index == 1 && letters.getOrNull(2)?.isVowel == true && letters[1].mark == Mark.NONE && baseOf(0, 2) in vowelsAsConsonants
        return if (isConsonant) 2 else index
    }

    private fun baseOf(from: Int, to: Int) = letters.subList(from, to).joinToString("") { it.base.toString() }

    private fun fits(group: List<Pair<Char, Mark>>): Boolean {
        val size = end - start
        if (size > group.size || last.isNotEmpty() && (size < group.size || group !in closedGroups)) return false
        return vowels.all { index ->
            val (base, mark) = group[index - start]
            letters[index].base == base && (letters[index].mark == mark || letters[index].mark == Mark.NONE)
        }
    }

    private companion object {
        const val LONELY_Q = "q"
        const val BARE_K = "k"
        val vowelsAsConsonants = setOf("qu", "gi")
        val firstConsonants = " b c ch d g gh gi h k kh kr l m n ng ngh nh p ph qu r s t th tr v x".split(' ').toSet()
        val lastConsonants = " c ch k m n ng nh p t".split(' ').toSet()
        val stops = setOf("c", "ch", "k", "p", "t")
        val tonesOfStops = setOf(Tone.NONE, Tone.ACUTE, Tone.DOT)
        val marks = mapOf('^' to Mark.CIRCUMFLEX, '(' to Mark.BREVE, '+' to Mark.HORN)
        val vowelGroups = (
            "a a( a^ e e^ i o o^ o+ u u+ y " +
                "ai ao au ay a^u a^y eo e^u ia ie^ iu oa oa( oe oi oo o^i o+i ua ua^ ue^ ui uo^ uo+ uy u+a u+i u+o+ u+u ye^ " +
                "ie^u ye^u oai oao oau oay oeo ua^y ue^u uo^i uya uye^ uyu u+o+i u+o+u"
            ).split(' ').map(::groupOf)
        val closedGroups = "a a( a^ e e^ i o o^ o+ u u+ y ie^ oa oa( oe oo ua^ ue^ uo^ u+o+ uy ye^ uye^".split(' ').map(::groupOf).toSet()

        fun groupOf(text: String): List<Pair<Char, Mark>> = text.indices.filter { text[it] !in marks }.map { index ->
            text[index] to (marks[text.getOrNull(index + 1)] ?: Mark.NONE)
        }
    }
}

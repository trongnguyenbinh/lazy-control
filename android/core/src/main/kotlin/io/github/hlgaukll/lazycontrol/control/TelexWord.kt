package io.github.hlgaukll.lazycontrol.control

internal class TelexWord {
    private var letters = emptyList<Letter>()
    private var tone = Tone.NONE
    private var toneKeys = emptyList<TypedKey>()
    private var shown = ""
    private var tonePlace: Int? = null
    private var plainLength = 0
    private var keyCount = 0

    val isEmpty: Boolean get() = letters.isEmpty() && plainLength == 0

    fun type(char: Char): WordChange {
        if (plainLength > 0) {
            plainLength++
            return plain(char)
        }
        val key = TypedKey(keyCount++, char)
        val before = shown
        val after = if (keyCount > MAX_KEYS) append(key) else undo(key) ?: change(key) ?: append(key)
        return changeOf(before, after, key)
    }

    fun removeLast() {
        if (plainLength > 0) {
            plainLength--
            return
        }
        if (letters.isEmpty()) return
        val syllable = Syllable(letters, tone)
        letters = if (shown == syllable.show()) syllable.withoutLast else letters.dropLast(1)
        if (tonePlace == letters.size) {
            tone = Tone.NONE
            toneKeys = emptyList()
            tonePlace = null
        }
        shown = shown.dropLast(1)
    }

    private fun undo(key: TypedKey): String? {
        val wanted = key.char.lowercaseChar()
        val vowels = Syllable(letters).vowels
        val marked = when (wanted) {
            in CIRCUMFLEX_KEYS -> listOfNotNull(vowels.lastOrNull { letters[it].base == wanted }).filter { letters[it].mark == Mark.CIRCUMFLEX }
            HOOK_KEY -> if (pairOf(vowels).any { letters[it].mark != Mark.HORN }) emptyList() else vowels.filter { letters[it].mark in hookMarks }
            STROKE_KEY -> listOf(0).filter { letters.firstOrNull()?.mark == Mark.STROKE }
            else -> emptyList()
        }
        if (marked.isNotEmpty()) letters = marking(marked) { it.with(Mark.NONE) }
        else if (tone != Tone.NONE && wanted == tone.key) tone = Tone.NONE
        else return null
        return becomePlain(show() + key.char)
    }

    private fun change(key: TypedKey): String? {
        val wanted = key.char.lowercaseChar()
        val vowels = Syllable(letters).vowels
        val newTone = Tone.entries.find { it.key == wanted }
        if (newTone != null) {
            if (vowels.isEmpty() || newTone == tone || !Syllable(letters, newTone).isPossible) return null
            tone = newTone
            toneKeys = toneKeys + key
            return keep(letters)
        }
        val changed = when (wanted) {
            in CIRCUMFLEX_KEYS -> vowels.lastOrNull { letters[it].base == wanted }?.let { at -> listOf(marking(listOf(at)) { it.with(Mark.CIRCUMFLEX, key) }) }
            HOOK_KEY -> hooked(vowels, key)
            STROKE_KEY -> if (letters.firstOrNull()?.base == STROKE_KEY) listOf(marking(listOf(0)) { it.with(Mark.STROKE, key) }) else null
            else -> null
        }
        return changed?.find { Syllable(it, tone).isPossible }?.let(::keep)
    }

    private fun hooked(vowels: IntRange, key: TypedKey): List<List<Letter>> {
        val pair = pairOf(vowels)
        if (pair.isNotEmpty()) {
            return listOf(marking(pair) { it.with(Mark.HORN, key.takeIf { _ -> it === letters[pair.first()] }) })
        }
        return vowels.reversed().mapNotNull { at ->
            hookOf[letters[at].base]?.let { mark -> marking(listOf(at)) { it.with(mark, key) } }
        }
    }

    private fun pairOf(vowels: IntRange): List<Int> =
        vowels.find { letters[it].base == 'u' && it + 1 in vowels && letters[it + 1].base == 'o' }?.let { listOf(it, it + 1) }.orEmpty()

    private fun append(key: TypedKey): String {
        val longer = letters + Letter.of(key)
        if (keyCount <= MAX_KEYS && Syllable(longer, tone).isPossible) return keep(longer)
        val keys = (letters.flatMap { it.keys } + toneKeys + key).sortedBy { it.order }
        return becomePlain(keys.joinToString("") { it.char.toString() })
    }

    private fun marking(places: List<Int>, change: (Letter) -> Letter) =
        letters.mapIndexed { index, letter -> if (index in places) change(letter) else letter }

    private fun keep(changed: List<Letter>): String {
        letters = changed
        shown = show()
        return shown
    }

    private fun show(): String {
        val syllable = Syllable(letters, tone)
        tonePlace = syllable.tonePlace.takeIf { tone != Tone.NONE }
        return syllable.show()
    }

    private fun becomePlain(text: String): String {
        letters = emptyList()
        toneKeys = emptyList()
        tone = Tone.NONE
        tonePlace = null
        shown = ""
        plainLength = text.length
        return text
    }

    private fun changeOf(before: String, after: String, key: TypedKey): WordChange {
        val same = before.commonPrefixWith(after).length
        return WordChange(before, before.length - same, after.substring(same), key.char.toString())
    }

    private fun plain(char: Char) = char.toString().let { WordChange("", 0, it, it) }

    private companion object {
        const val CIRCUMFLEX_KEYS = "aeo"
        const val HOOK_KEY = 'w'
        const val STROKE_KEY = 'd'
        const val MAX_KEYS = 64
        val hookOf = mapOf('a' to Mark.BREVE, 'o' to Mark.HORN, 'u' to Mark.HORN)
        val hookMarks = setOf(Mark.BREVE, Mark.HORN)
    }
}

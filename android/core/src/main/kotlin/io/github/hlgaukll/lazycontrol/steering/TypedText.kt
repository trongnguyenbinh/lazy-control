package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.WrittenText
import java.text.Normalizer

internal class Correction(val backspaces: Int, val text: String) {
    val isEmpty: Boolean get() = backspaces == 0 && text.isEmpty()
}

internal class TypedText {
    private var shown = ""
    private var finished = 0
    private var gone = ""
    private var gonePlaces = emptyList<Int>()
    private var handedOn = ""
    private var returned = ""
    private var isReturning = false
    private var sent = ""
    private var kept: String? = null
    private var replacement: String? = null

    val current: String get() = shown
    val hasSent: Boolean get() = sent.isNotEmpty()
    val isReplaced: Boolean get() = replacement != null
    val hasGone: Boolean get() = handedOn.isNotEmpty() || isReturning
    var mustCut = false
        private set

    fun changed(text: String, finished: Int): Boolean {
        val isNew = text != kept
        if (isNew) kept = null
        shown = text
        this.finished = finished.coerceIn(0, text.length)
        return isNew
    }

    fun next(isWhole: Boolean): Correction {
        if (isReturning || kept != null && !isWhole) return Correction(0, "")
        val full = clean(shown)
        keepGone(goneLength(full))
        val all = full.substring(gone.length)
        val ready = if (isWhole) all else readyPart(full)
        val shared = sharedLength(sent, all)
        val joined = if (shared == 0 && Characters.joinsBefore(sent)) 1 else 0
        val backspaces = Characters.endsOf(sent.substring(shared)).size - joined
        val text = if (ready.length > shared) ready.substring(shared) else ""
        sent = sent.take(shared) + text
        val isWordOver = text.isNotEmpty() && sent == all && !sent.last().isLetterOrDigit()
        mustCut = sent.length > MAX_CORRECTABLE || sent.length >= ENOUGH && isWordOver
        return Correction(backspaces, text)
    }

    fun cut() {
        gone += sent
        gonePlaces += handedOn.length until handedOn.length + sent.length
        handedOn += sent
        sent = ""
        mustCut = false
        kept = shown
    }

    fun giveBack(text: String) {
        cut()
        isReturning = true
        if (handedOn.endsWith(text)) {
            handedOn = handedOn.dropLast(text.length)
            keepGone(gonePlaces.count { it < handedOn.length })
        } else if (text.endsWith(handedOn)) {
            returned += text.dropLast(handedOn.length)
            handedOn = ""
            keepGone(0)
        } else {
            returned += text
        }
    }

    fun rest(text: String): String? {
        val replaced = replacement
        replacement = null
        if (replaced != null) return replaced.also(::takeAsField)
        if (!hasGone) return null
        val full = clean(text)
        val rest = returned + full.substring(goneLength(full))
        forgetGone()
        takeAsField(rest)
        return rest.takeIf { it != text }
    }

    fun dropSent() {
        replacement = null
        rest(shown)
    }

    fun appended(text: String): Char? = if (text.length == shown.length + 1 && text.startsWith(shown)) text.last() else null

    fun isEnter(text: String): Boolean = appended(text) == LINE_FEED

    fun refuseChange() {
        replacement = shown
    }

    fun clear() {
        shown = ""
        finished = 0
        forgetGone()
        sent = ""
        kept = null
        replacement = null
        mustCut = false
    }

    fun takeAsField(text: String) {
        shown = text
        finished = 0
        kept = text
    }

    private fun keepGone(length: Int) {
        gone = gone.take(length)
        gonePlaces = gonePlaces.take(length)
    }

    private fun forgetGone() {
        keepGone(0)
        handedOn = ""
        returned = ""
        isReturning = false
    }

    private fun readyPart(full: String): String {
        val start = clean(shown.take(finished))
        return full.take(sharedLength(start, full)).drop(gone.length)
    }

    private fun goneLength(full: String): Int = if (full.startsWith(gone)) gone.length else sharedLength(gone, full)

    private fun sharedLength(one: String, other: String): Int {
        if (other.startsWith(one) && (one.length == other.length || one.length in Characters.endsOf(other))) return one.length
        val shared = one.commonPrefixWith(other).length
        val ends = Characters.endsOf(other).toSet()
        return Characters.endsOf(one).lastOrNull { it <= shared && it in ends } ?: 0
    }

    private fun clean(text: String): String = Normalizer.normalize(WrittenText.clean(text), Normalizer.Form.NFC)

    private companion object {
        const val LINE_FEED = '\n'
        const val ENOUGH = 150
        const val MAX_CORRECTABLE = 200
    }
}

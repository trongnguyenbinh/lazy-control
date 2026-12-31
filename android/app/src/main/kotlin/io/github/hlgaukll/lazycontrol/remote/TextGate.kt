package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.Field
import io.github.hlgaukll.lazycontrol.control.KeyPress
import io.github.hlgaukll.lazycontrol.control.TextPlayer
import io.github.hlgaukll.lazycontrol.control.WordChange

class TextGate(
    private val post: (() -> Unit) -> Unit,
    private val milliseconds: () -> Long,
    private val wordLost: () -> Unit
) : TextPlayer {
    private var stage: TextStage? = null
    private var field: Field? = null
    private var input = 0
    private var isSlow = false

    override fun commit(text: String) = pass { it.commit(text) }

    override fun replace(change: WordChange) = pass { stage ->
        if (stands(change.word, stage)) {
            stage.deleteBefore(change.removed)
            stage.commit(change.text)
        } else {
            stage.commit(change.typed)
            wordLost()
        }
    }

    override fun press(key: KeyPress) = pass { it.press(key) }

    override fun performAction() = pass { it.performAction() }

    fun open(stage: TextStage) {
        this.stage = stage
    }

    fun close() {
        stage = null
        field = null
        nextInput()
    }

    fun inputChanged(field: Field?, isRestart: Boolean) {
        val isSame = isRestart && field == this.field
        this.field = field
        if (!isSame) nextInput()
    }

    private fun nextInput() {
        input++
        isSlow = false
    }

    private fun stands(word: String, stage: TextStage): Boolean {
        if (isSlow) return false
        val start = milliseconds()
        val before = stage.textBeforeCursor(word.length)
        isSlow = milliseconds() - start >= SLOW_ANSWER
        return before == word
    }

    private fun pass(act: (TextStage) -> Unit) {
        val meant = input
        post { if (meant == input) stage?.let(act) }
    }

    private companion object {
        const val SLOW_ANSWER = 500L
    }
}

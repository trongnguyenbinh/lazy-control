package io.github.hlgaukll.lazycontrol.control

internal class FieldTyper(private val player: TextPlayer) {
    private var word = TelexWord()
    private var field: Field? = null
    private var isTelex = false

    fun useTelex(isOn: Boolean) {
        isTelex = isOn
        forget()
    }

    fun fieldChanged(field: Field?, isRestart: Boolean) {
        val isSame = isRestart && field != null && field == this.field
        this.field = field
        if (!isSame) forget()
    }

    fun forget() {
        word = TelexWord()
    }

    fun play(step: TypingStep) {
        when (step) {
            is TypingStep.Stroke -> field?.let { play(step.stroke, it) }
            is TypingStep.Text -> if (field != null) commitAlone(step.text)
            TypingStep.Break, TypingStep.Pause -> forget()
        }
    }

    private fun play(stroke: Keystroke, field: Field) {
        val character = stroke.character
        when {
            field.kind == FieldKind.KEYS_ONLY -> pressAlone(stroke)
            character != null && isComposed(character, field) && !stroke.isRepeat -> compose(character)
            character != null -> commitAlone(character.toString())
            stroke.isBackspace && !word.isEmpty -> removeLast(stroke)
            stroke.isEnter && field.hasAction -> performAction(stroke)
            else -> pressAlone(stroke)
        }
    }

    private fun isComposed(character: Char, field: Field) = isTelex && field.kind == FieldKind.TEXT && character.lowercaseChar() in 'a'..'z'

    private fun compose(character: Char) {
        val change = word.type(character)
        if (change.removed > 0) player.replace(change) else commit(change.text)
    }

    private fun commitAlone(text: String) {
        forget()
        commit(text)
    }

    private fun commit(text: String) {
        if (text.isNotEmpty()) player.commit(text)
    }

    private fun removeLast(stroke: Keystroke) {
        player.press(stroke.asPress())
        word.removeLast()
    }

    private fun performAction(stroke: Keystroke) {
        if (!stroke.isRepeat) player.performAction()
        forget()
    }

    private fun pressAlone(stroke: Keystroke) {
        player.press(stroke.asPress())
        forget()
    }
}

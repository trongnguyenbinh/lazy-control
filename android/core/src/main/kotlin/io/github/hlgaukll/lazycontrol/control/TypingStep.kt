package io.github.hlgaukll.lazycontrol.control

internal sealed interface TypingStep {
    class Stroke(val stroke: Keystroke) : TypingStep

    class Text(val text: String) : TypingStep

    data object Break : TypingStep

    data object Pause : TypingStep
}

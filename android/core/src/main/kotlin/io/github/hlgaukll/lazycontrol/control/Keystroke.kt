package io.github.hlgaukll.lazycontrol.control

internal class Keystroke(val usage: Int, private val key: Key, private val press: KeyPress, val isRepeat: Boolean = false) {
    private val hasCommand = press.hasCtrl || press.hasAlt

    val character: Char?
        get() = when {
            hasCommand -> null
            key.isLetter && press.hasShift != press.hasCapsLock -> key.shifted
            key.isLetter -> key.plain
            press.hasShift -> key.shifted
            else -> key.plain
        }
    val isBackspace: Boolean get() = key.code == Key.BACKSPACE && !hasCommand
    val isEnter: Boolean get() = (key.code == Key.ENTER || key.code == Key.KEYPAD_ENTER) && !hasCommand && !press.hasShift

    fun repeated() = Keystroke(usage, key, press, isRepeat = true)

    fun asPress(): KeyPress = press
}

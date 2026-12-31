package io.github.hlgaukll.lazycontrol.control

internal class KeyboardPlayer(private val planner: GesturePlanner, private val repeat: KeyRepeat, private val canType: () -> Boolean) {
    private var modifiers = 0
    private var keys = emptySet<Int>()
    private var isCapsLocked = false

    fun play(report: InputReport.Keyboard) {
        val current = if (TOO_MANY_KEYS in report.keys) keys else report.keys
        val pressed = current - keys
        val isWindowsPressed = report.modifiers and WINDOWS != 0 && modifiers and WINDOWS == 0
        keys = current
        modifiers = report.modifiers
        repeat.keep(current)
        if (pressed.isNotEmpty() || isWindowsPressed) repeat.stop()
        if (isWindowsPressed) planner.act(DeviceAction.HOME)
        pressed.forEach(::press)
    }

    private fun press(usage: Int) {
        when {
            usage == ESCAPE -> planner.act(DeviceAction.BACK)
            usage == CAPS_LOCK -> isCapsLocked = !isCapsLocked
            modifiers and WINDOWS != 0 -> Unit
            usage == TAB && modifiers and ALT != 0 -> planner.act(DeviceAction.RECENT_APPS)
            canType() -> type(usage)
        }
    }

    private fun type(usage: Int) {
        val key = Key.of(usage) ?: return
        val press = KeyPress(key.code, modifiers and SHIFT != 0, modifiers and CTRL != 0, modifiers and ALT != 0, isCapsLocked)
        val stroke = Keystroke(usage, key, press)
        if (planner.type(TypingStep.Stroke(stroke))) repeat.start(stroke)
    }

    private companion object {
        const val CTRL = 0x11
        const val SHIFT = 0x22
        const val ALT = 0x44
        const val WINDOWS = 0x88
        const val TOO_MANY_KEYS = 0x01
        const val ESCAPE = 0x29
        const val TAB = 0x2B
        const val CAPS_LOCK = 0x39
    }
}

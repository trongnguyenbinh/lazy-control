package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.InputReport
import io.github.hlgaukll.lazycontrol.control.WrittenText
import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Unicode

internal class RemoteInput(private val clock: Clock, private val line: ControlLine) : PadOutput {
    private var buttons = 0
    private var typedAt: Long? = null
    private var isFieldOpen = true
    private var isRepeatOver = false
    private var isSecret = false
    private var aside = ""

    var enters = 0
        private set

    val pad = Touchpad(this)
    val keys = HeldKeys(line::report)
    val typed = TypedText()
    val isFieldBehind: Boolean get() = typed.isReplaced || typed.hasGone && !line.isWaiting
    val nextAt: Long?
        get() = listOfNotNull(
            pad.releaseAt,
            typedAt?.takeIf { typed.hasSent }?.plus(TYPING_LIMIT),
            line.lastInputAt.plus(LATCH_LIMIT).takeIf { keys.latches.isNotEmpty() },
            line.lastInputAt.plus(IDLE_LIMIT).takeIf { line.controlledId != null && !isHolding }
        ).minOrNull()
    private val isHolding: Boolean get() = buttons != 0 || keys.isHolding

    fun touchDown(id: Long, spot: Spot) {
        pad.down(id, spot, clock.milliseconds())
        if (!line.canBegin) pad.forget()
    }

    override fun move(x: Int, y: Int) {
        if (begin()) line.move(buttons, x, y, 0, 0)
    }

    fun keyStarted() {
        isRepeatOver = false
    }

    fun goesOn(isRepeat: Boolean): Boolean {
        if (!isRepeat) keyStarted()
        return !isRepeatOver
    }

    override fun scroll(wheel: Int, pan: Int) {
        if (!begin()) return
        finishText()
        line.move(buttons, 0, 0, wheel, pan)
    }

    override fun press(button: MouseButton) {
        if (buttons and button.bit != 0 || !begin()) return
        finishText()
        buttons = buttons or button.bit
        line.report(InputReport.Mouse(buttons, 0, 0, 0, 0))
    }

    override fun release(button: MouseButton) {
        if (buttons and button.bit == 0) return
        buttons = buttons and button.bit.inv()
        line.touch()
        line.report(InputReport.Mouse(buttons, 0, 0, 0, 0))
    }

    fun press(key: PcKey) {
        if (!begin()) return
        finishText()
        if (key == PcKey.ENTER && line.canWrite) enters++
        keys.press(key.usage)
    }

    fun release(key: PcKey) {
        line.touch()
        keys.release(key.usage)
    }

    fun latch(modifier: KeyModifier) {
        val canGo = if (modifier in keys.latches) begin() else line.canBegin
        if (!canGo) return
        line.touch()
        finishText()
        keys.latch(modifier)
    }

    fun send(shortcut: Shortcut) {
        if (!begin()) return
        finishText()
        if (shortcut.key == null) return keys.tapAlone(shortcut.modifier)
        keys.press(shortcut.key.usage, shortcut.modifier.bit)
        keys.release(shortcut.key.usage)
    }

    fun tap(key: MediaKey) {
        if (!begin()) return
        finishText()
        line.report(InputReport.Media(key.usage))
        line.report(InputReport.Media(0))
    }

    fun typed(text: String, finished: Int) {
        if (!isFieldOpen) return
        val usage = if (keys.hasCommand) typed.appended(text)?.let(::usageOf) else null
        if (usage != null) {
            typed.refuseChange()
            if (!begin()) return
            keys.press(usage)
            keys.release(usage)
        } else if (typed.isEnter(text)) {
            typed.refuseChange()
            enter()
        } else if (typed.changed(text, finished)) {
            typedAt = clock.milliseconds()
            if (line.isActive) line.touch()
            write(isWhole = false)
        }
    }

    fun enter() {
        press(PcKey.ENTER)
        release(PcKey.ENTER)
    }

    fun finishText() {
        if (isFieldOpen) write(isWhole = true)
        typed.cut()
    }

    fun openField() {
        isFieldOpen = true
    }

    fun closeField() {
        isFieldOpen = false
        typed.cut()
        dropSent()
        if (isSecret) typed.clear()
    }

    fun setSecret(isOn: Boolean) {
        if (isOn == isSecret) return
        if (isOn) {
            finishText()
            typed.dropSent()
            aside = typed.current
            typed.clear()
        } else {
            typed.clear()
            typed.takeAsField(aside)
            aside = ""
        }
        isSecret = isOn
    }

    fun forgetText() {
        typed.clear()
        aside = ""
    }

    fun takeReturned() {
        val text = line.takeReturned()
        if (text.isEmpty()) return
        if (isSecret) aside = text + aside else typed.giveBack(text)
    }

    fun dropSent() {
        if (!isFieldOpen && !line.isWaiting) typed.dropSent()
    }

    fun refresh() {
        val now = clock.milliseconds()
        pad.releaseDue(now)
        typedAt?.let {
            if (now < it + TYPING_LIMIT) return@let
            typedAt = null
            if (typed.hasSent) typed.cut()
        }
        if (keys.latches.isNotEmpty() && now >= line.lastInputAt + LATCH_LIMIT) keys.releaseLatches()
        if (line.controlledId != null && !isHolding && now >= line.lastInputAt + IDLE_LIMIT) line.leave(isIdle = true)
    }

    fun lineEnded(end: LineEnd) {
        buttons = 0
        keys.forget()
        isRepeatOver = true
        if (end != LineEnd.IDLE) pad.forget()
        if (end != LineEnd.NOT_BEGUN) typed.cut()
    }

    private fun begin(): Boolean {
        if (!line.begin()) {
            pad.forget()
            keys.forget()
            isRepeatOver = true
            return false
        }
        return true
    }

    private fun write(isWhole: Boolean) {
        if (!line.canWrite) return
        val correction = typed.next(isWhole)
        if (correction.isEmpty || !begin()) return
        keys.releaseAll()
        repeat(correction.backspaces) { line.backspace(isSecret) }
        val text = Unicode.cut(correction.text, WrittenText.MAX_LENGTH)
        if (text.isNotEmpty()) line.write(text, isSecret)
        line.notice = if (text.length < correction.text.length) SteeringNotice.TOO_LONG else null
        if (typed.mustCut) typed.cut()
    }

    private fun usageOf(char: Char): Int? = when (char) {
        in 'a'..'z' -> FIRST_LETTER + (char - 'a')
        in 'A'..'Z' -> FIRST_LETTER + (char - 'A')
        in '1'..'9' -> FIRST_DIGIT + (char - '1')
        '0' -> LAST_DIGIT
        else -> null
    }

    private companion object {
        const val FIRST_LETTER = 0x04
        const val FIRST_DIGIT = 0x1E
        const val LAST_DIGIT = 0x27
        const val IDLE_LIMIT = 10_000L
        const val LATCH_LIMIT = 30_000L
        const val TYPING_LIMIT = 30_000L
    }
}

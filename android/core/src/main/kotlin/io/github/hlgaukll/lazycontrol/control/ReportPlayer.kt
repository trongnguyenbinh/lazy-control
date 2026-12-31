package io.github.hlgaukll.lazycontrol.control

internal class ReportPlayer(private val pointer: Pointer, private val planner: GesturePlanner, private val keyboard: KeyboardPlayer) {
    private var buttons = 0
    private var usage = 0

    fun play(report: InputReport): Pointer.Push? {
        when (report) {
            is InputReport.Mouse -> return playMouse(report)
            is InputReport.Keyboard -> keyboard.play(report)
            is InputReport.Media -> playMedia(report)
        }
        return null
    }

    private fun playMouse(report: InputReport.Mouse): Pointer.Push? {
        val pressed = report.buttons and buttons.inv()
        val released = buttons and report.buttons.inv()
        buttons = report.buttons
        if (released and LEFT != 0) planner.release(pointer.position)
        if (pressed and LEFT != 0) planner.press(pointer.position)
        if (pressed and RIGHT != 0) planner.pressLong(pointer.position)
        if (pressed and BACK != 0) planner.act(DeviceAction.BACK)
        val push = pointer.move(report.x, report.y)
        if (report.x != 0 || report.y != 0) planner.moveTo(pointer.position)
        if (report.wheel != 0 || report.pan != 0) planner.scroll(report.wheel, report.pan, pointer.position)
        return push.takeIf { buttons == 0 }
    }

    private fun playMedia(report: InputReport.Media) {
        val isPressed = report.usage != usage
        usage = report.usage
        if (isPressed) mediaActions[usage]?.let(planner::act)
    }

    private companion object {
        const val LEFT = 0x01
        const val RIGHT = 0x02
        const val BACK = 0x08
        val mediaActions = mapOf(
            0xE9 to DeviceAction.VOLUME_UP, 0xEA to DeviceAction.VOLUME_DOWN, 0xE2 to DeviceAction.MUTE, 0xCD to DeviceAction.PLAY_OR_PAUSE,
            0xB7 to DeviceAction.STOP, 0xB5 to DeviceAction.NEXT, 0xB6 to DeviceAction.PREVIOUS
        )
    }
}

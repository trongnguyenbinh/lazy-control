package io.github.hlgaukll.lazycontrol.storage

data class PadChoice(val speed: Int = 100, val isReversed: Boolean = false) {
    companion object {
        val speeds = 25..400
    }
}

data class NoticeChoices(
    val hasCheckedApps: Boolean = false,
    val hiddenApps: Map<String, String> = emptyMap(),
    val hidesTextWhileLocked: Boolean = true,
    val followsDoNotDisturb: Boolean = true,
    val showsPlayers: Boolean = false
) {
    override fun toString() = "NoticeChoices"
}

data class Choices(
    val isFilesOn: Boolean = false,
    val isStayingConnected: Boolean = false,
    val hasToldNoNotices: Boolean = false,
    val isControlStopped: Boolean = false,
    val isTelexOn: Boolean? = null,
    val pads: Map<String, PadChoice> = emptyMap(),
    val notices: NoticeChoices = NoticeChoices()
)

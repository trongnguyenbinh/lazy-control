package io.github.hlgaukll.lazycontrol.pages.remote

import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.steering.SteeringAnswer
import io.github.hlgaukll.lazycontrol.steering.SteeringNotice
import io.github.hlgaukll.lazycontrol.steering.SteeringView
import io.github.hlgaukll.lazycontrol.storage.PadChoice

enum class RemoteTab(@param:StringRes val title: Int, @param:DrawableRes val icon: Int) {
    TOUCHPAD(R.string.remote_touchpad, R.drawable.ic_touchpad),
    KEYBOARD(R.string.remote_keyboard, R.drawable.ic_keyboard),
    PRESENTATION(R.string.remote_presentation, R.drawable.ic_presentation)
}

data class RemoteNote(@param:StringRes val text: Int, val isProblem: Boolean = true)

data class RemoteState(
    val pcs: List<PairedPc> = emptyList(),
    val view: SteeringView = SteeringView(),
    val pads: Map<String, PadChoice> = emptyMap(),
    val chosenId: String? = null,
    val tab: RemoteTab = RemoteTab.TOUCHPAD,
    val isOpen: Boolean = false,
    val isPassword: Boolean = false,
    val sendsLettersAtOnce: Boolean = false,
    val isGoogleSlides: Boolean = false,
    val startedAt: Long? = null
) {
    val chosen: PairedPc?
        get() = pcs.find { it.id == chosenId } ?: pcs.find { view.answers[it.id] == SteeringAnswer.READY } ?: pcs.find { it.isConnected } ?: pcs.firstOrNull()
    val pad: PadChoice get() = chosen?.let { pads[it.id] } ?: PadChoice()
    val note: RemoteNote
        get() {
            val pc = chosen ?: return RemoteNote(R.string.remote_none)
            if (pc.mustPairAgain) return RemoteNote(R.string.status_pair_again)
            if (!pc.isConnected) return RemoteNote(R.string.status_offline)
            if (pc.isTooOldForControl) return RemoteNote(R.string.status_older)
            return when (view.answers[pc.id]) {
                null, SteeringAnswer.WAITING -> RemoteNote(R.string.remote_waiting, isProblem = false)
                SteeringAnswer.MISSING -> RemoteNote(R.string.remote_pc_too_old)
                SteeringAnswer.OFF -> RemoteNote(R.string.remote_off)
                SteeringAnswer.LOCKED -> RemoteNote(R.string.remote_locked)
                SteeringAnswer.READY -> noteWhileReady(pc)
            }
        }

    private fun noteWhileReady(pc: PairedPc): RemoteNote = when {
        view.isBlocked -> RemoteNote(R.string.remote_blocked)
        view.notice == SteeringNotice.REFUSED -> RemoteNote(R.string.remote_refused)
        view.notice == SteeringNotice.TAKEN_BACK -> RemoteNote(R.string.remote_taken_back)
        view.notice == SteeringNotice.TOO_LONG -> RemoteNote(R.string.remote_too_long)
        isOpen && tab == RemoteTab.KEYBOARD && !view.takesText -> RemoteNote(R.string.remote_no_typing)
        view.controlledId == pc.id -> RemoteNote(R.string.remote_controls, isProblem = false)
        else -> RemoteNote(R.string.remote_ready, isProblem = false)
    }
}

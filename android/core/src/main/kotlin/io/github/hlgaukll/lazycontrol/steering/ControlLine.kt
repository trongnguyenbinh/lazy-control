package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.ControlState
import io.github.hlgaukll.lazycontrol.control.InputReport
import io.github.hlgaukll.lazycontrol.control.Readiness
import io.github.hlgaukll.lazycontrol.link.Clock

internal enum class LineEnd { REFUSED, ENDED, IDLE, NOT_BEGUN }

internal class ControlLine(private val clock: Clock, private val isDeviceBusy: () -> Boolean, private val ended: (LineEnd) -> Unit) {
    private class Pc(val peer: SteeredPeer, val connectedAt: Long) {
        val outgoing = OutgoingInput()
        var state: ControlState? = null
        var repliesToIgnore = 0
        var isMissing = false

        val answer: SteeringAnswer
            get() = when (state?.readiness) {
                Readiness.READY -> SteeringAnswer.READY
                Readiness.LOCKED -> SteeringAnswer.LOCKED
                Readiness.OFF -> SteeringAnswer.OFF
                null -> if (isMissing) SteeringAnswer.MISSING else SteeringAnswer.WAITING
            }
    }

    private class Control(val pc: Pc, val enteredAt: Long) {
        var isAccepted = false
        var isBlocked = false
    }

    private val pcs = LinkedHashMap<SteeredPeer, Pc>()
    private val enteredAt = HashMap<String, Long>()
    private var control: Control? = null
    private var isLinkOpen = true
    private var returned = ""

    var targetId: String? = null
        private set
    var lastInputAt = 0L
        private set
    var notice: SteeringNotice? = null
    val answers: Map<String, SteeringAnswer> get() = pcs.values.associate { it.peer.id to it.answer }
    val isActive: Boolean get() = control != null
    val isWaiting: Boolean get() = control?.isAccepted == false
    val controlledId: String? get() = control?.takeIf { it.isAccepted }?.pc?.peer?.id
    val isBlocked: Boolean get() = control?.isBlocked == true
    val takesText: Boolean get() = target?.state?.run { readiness == Readiness.READY && typing } == true
    val canWrite: Boolean get() = canBegin && takesText && !isBlocked
    val canBegin: Boolean get() = isActive || canEnter()
    val nextAt: Long?
        get() = (pcs.values.filter { it.answer == SteeringAnswer.WAITING }.map { it.connectedAt + STATE_LIMIT } +
            listOfNotNull(control?.takeIf { !it.isAccepted }?.let { it.enteredAt + REPLY_LIMIT })).minOrNull()
    private val target: Pc? get() = pcs.values.find { it.peer.id == targetId }

    fun aim(pcId: String?) {
        if (pcId == targetId) return
        leave()
        targetId = pcId
        notice = null
    }

    fun linkChanged(isOpen: Boolean) {
        if (!isOpen) leave()
        isLinkOpen = isOpen
    }

    fun connected(peer: SteeredPeer) {
        pcs[peer] = Pc(peer, clock.milliseconds())
    }

    fun disconnected(peer: SteeredPeer) {
        val pc = pcs.remove(peer) ?: return
        pc.outgoing.drop()
        returned += pc.outgoing.takeReturned()
        if (control?.pc === pc) end() else forgetUnused(peer)
    }

    fun outgoingOf(peer: SteeredPeer): OutgoingInput? = pcs[peer]?.outgoing

    fun touch() {
        lastInputAt = clock.milliseconds()
    }

    fun begin(): Boolean {
        if (!canBegin) return false
        touch()
        if (control != null) return true
        val pc = target ?: return false
        val now = clock.milliseconds()
        enteredAt[pc.peer.id] = now
        control = Control(pc, now)
        notice = null
        pc.outgoing.enter()
        pc.peer.setSteering(true)
        return true
    }

    fun report(report: InputReport) {
        control?.pc?.outgoing?.report(report)
    }

    fun move(buttons: Int, x: Int, y: Int, wheel: Int, pan: Int) {
        control?.pc?.outgoing?.move(buttons, x, y, wheel, pan)
    }

    fun write(text: String, isSecret: Boolean) {
        control?.pc?.outgoing?.write(text, isSecret)
    }

    fun backspace(isSecret: Boolean) {
        control?.pc?.outgoing?.backspace(isSecret)
    }

    fun takeReturned(): String {
        val text = returned + pcs.values.joinToString("") { it.outgoing.takeReturned() }
        returned = ""
        return text
    }

    fun leave(isIdle: Boolean = false) {
        val control = control ?: return ended(LineEnd.NOT_BEGUN)
        val outgoing = control.pc.outgoing
        if (control.isAccepted) {
            outgoing.leave()
        } else if (outgoing.cancelEntry()) {
            control.pc.repliesToIgnore++
            outgoing.leave()
        }
        end(isIdle)
    }

    fun giveWay(peer: SteeredPeer) {
        val control = control ?: return forgetUnused(peer)
        if (control.pc.peer !== peer || control.isAccepted) return
        if (control.pc.outgoing.cancelEntry()) control.pc.repliesToIgnore++
        end()
    }

    fun stateChanged(peer: SteeredPeer, state: ControlState) {
        val pc = pcs[peer] ?: return
        pc.state = state
        if (state.readiness != Readiness.READY) takenBack(peer)
    }

    fun replied(peer: SteeredPeer, isAccepted: Boolean) {
        val pc = pcs[peer] ?: return
        if (pc.repliesToIgnore > 0) {
            pc.repliesToIgnore--
            return
        }
        val control = control?.takeIf { it.pc === pc && !it.isAccepted } ?: return
        if (isAccepted && clock.milliseconds() < control.enteredAt + REPLY_LIMIT) {
            control.isAccepted = true
            pc.outgoing.open()
        } else {
            pc.outgoing.cancelEntry()
            if (isAccepted) pc.outgoing.leave()
            end()
            notice = SteeringNotice.REFUSED
        }
    }

    fun takenBack(peer: SteeredPeer) {
        val control = control?.takeIf { it.pc.peer === peer } ?: return forgetUnused(peer)
        notice = if (control.isAccepted) SteeringNotice.TAKEN_BACK else SteeringNotice.REFUSED
        if (!control.isAccepted) return leave()
        control.pc.outgoing.drop()
        end()
    }

    fun blocked(peer: SteeredPeer, isBlocked: Boolean): Boolean {
        val control = control?.takeIf { it.pc.peer === peer && it.isAccepted } ?: return false
        control.isBlocked = isBlocked
        if (isBlocked) control.pc.outgoing.withholdText()
        return isBlocked
    }

    fun refresh() {
        val now = clock.milliseconds()
        for (pc in pcs.values) if (pc.state == null && now >= pc.connectedAt + STATE_LIMIT) pc.isMissing = true
        if (isDeviceBusy()) return leave()
        val control = control ?: return
        if (control.isAccepted || now < control.enteredAt + REPLY_LIMIT) return
        leave()
        notice = SteeringNotice.REFUSED
    }

    private fun forgetUnused(peer: SteeredPeer) {
        if (control == null && peer.id == targetId) ended(LineEnd.NOT_BEGUN)
    }

    private fun canEnter(): Boolean {
        val pc = target ?: return false
        val last = enteredAt[pc.peer.id]
        val isPauseOver = last == null || clock.milliseconds() >= last + ENTER_PAUSE
        return isLinkOpen && pc.answer == SteeringAnswer.READY && isPauseOver && !isDeviceBusy()
    }

    private fun end(isIdle: Boolean = false) {
        val control = control ?: return
        this.control = null
        control.pc.peer.setSteering(false)
        ended(if (isIdle) LineEnd.IDLE else if (control.isAccepted) LineEnd.ENDED else LineEnd.REFUSED)
    }

    private companion object {
        const val REPLY_LIMIT = 800L
        const val ENTER_PAUSE = 2_000L
        const val STATE_LIMIT = 5_000L
    }
}

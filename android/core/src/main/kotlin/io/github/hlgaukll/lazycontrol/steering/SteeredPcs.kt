package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.ControlState
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.DueTime
import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.withTimeoutOrNull

class SteeredPcs(private val clock: Clock, private val controlled: ControlledDevice) {
    private val line: ControlLine = ControlLine(clock, { controlled.isBusy }) { input.lineEnded(it) }
    private val input = RemoteInput(clock, line)
    private val shown = MutableStateFlow(SteeringView())
    private val enterKeys = MutableStateFlow(0)
    private val cuts = MutableStateFlow(0)
    private val changes = MutableStateFlow(0)
    private val due = DueTime(clock)
    private var usedId: String? = null

    val view: StateFlow<SteeringView> = shown.asStateFlow()
    val fieldCuts: StateFlow<Int> = cuts.asStateFlow()
    val enters: StateFlow<Int> = enterKeys.asStateFlow()
    val fieldText: String @Synchronized get() = input.typed.current

    fun aim(pcId: String?) = change {
        if (pcId != line.targetId) usedId = null
        line.aim(pcId)
    }

    fun setPad(speed: Double, isReversed: Boolean) = change {
        input.pad.speed = speed
        input.pad.isReversed = isReversed
    }

    fun touchDown(id: Long, x: Double, y: Double) = use { input.touchDown(id, Spot(x, y)) }

    fun touchMoved(spots: Map<Long, Spot>, at: Long) = change { input.pad.moved(spots, at) }

    fun touchUp(id: Long) = change { input.pad.up(id, clock.milliseconds()) }

    fun touchCancelled() = change { input.pad.cancel() }

    fun movePointer(x: Int, y: Int) = use { input.move(x, y) }

    fun keyStarted() = change { input.keyStarted() }

    fun stepPointer(x: Int, y: Int, isRepeat: Boolean) = use { if (input.goesOn(isRepeat)) input.move(x, y) }

    fun scroll(wheel: Int, pan: Int) = use { input.scroll(wheel, pan) }

    fun press(button: MouseButton) = use { input.press(button) }

    fun release(button: MouseButton) = change { input.release(button) }

    fun click(button: MouseButton) = use {
        input.press(button)
        input.release(button)
    }

    fun press(key: PcKey) = use { input.press(key) }

    fun release(key: PcKey) = change { input.release(key) }

    fun tap(key: PcKey, isRepeat: Boolean = false) = use {
        if (!input.goesOn(isRepeat)) return@use
        input.press(key)
        input.release(key)
    }

    fun tap(key: MediaKey) = use { input.tap(key) }

    fun latch(modifier: KeyModifier) = use { input.latch(modifier) }

    fun send(shortcut: Shortcut) = use { input.send(shortcut) }

    fun typed(text: String, finished: Int) = change {
        if (text != input.typed.current) usedId = line.targetId
        input.typed(text, finished)
    }

    fun enter() = use { input.enter() }

    fun sendText() = use { input.finishText() }

    fun closeText() = change {
        input.finishText()
        input.closeField()
    }

    fun openText() = change { input.openField() }

    fun hideText() = change { input.closeField() }

    fun forgetText() = change { input.forgetText() }

    fun setSecret(isOn: Boolean) {
        change { input.setSecret(isOn) }
        cuts.update { it + 1 }
    }

    fun releaseLatches() = change { input.keys.releaseLatches() }

    @Synchronized
    fun fieldRest(text: String): String? = if (input.isFieldBehind) input.typed.rest(text) else null

    internal fun connected(peer: SteeredPeer) = change { line.connected(peer) }

    internal fun disconnected(peer: SteeredPeer) = change { line.disconnected(peer) }

    internal fun entering(peer: SteeredPeer) = change { line.giveWay(peer) }

    internal fun linkChanged(isOpen: Boolean) = change { line.linkChanged(isOpen) }

    internal fun received(peer: SteeredPeer, message: Message) = change {
        when (message.type) {
            MessageType.CONTROL_STATE -> line.stateChanged(peer, ControlState.read(message.content))
            MessageType.ENTER_REPLY -> line.replied(peer, Flag.read(message.content))
            MessageType.TAKE_BACK -> line.takenBack(peer)
            MessageType.BLOCKED -> if (line.blocked(peer, Flag.read(message.content))) input.typed.cut()
            else -> Unit
        }
    }

    internal fun refresh() = change {
        line.refresh()
        input.refresh()
    }

    internal suspend fun run(): Unit = due.run(::refresh)

    @Synchronized
    internal fun next(peer: SteeredPeer): OutgoingInput.Step? {
        val outgoing = line.outgoingOf(peer) ?: return null
        val step = outgoing.next(clock.milliseconds())
        if (outgoing.hasReturned) change { }
        return step
    }

    internal suspend fun serve(peer: SteeredPeer, send: suspend (Message) -> Unit) {
        while (true) {
            val seen = changes.value
            val step = next(peer)
            val message = step?.message
            val at = step?.at
            when {
                message != null -> {
                    send(message)
                    changes.update { it + 1 }
                }
                at != null -> withTimeoutOrNull(at - clock.milliseconds()) { changes.first { it != seen } }
                else -> changes.first { it != seen }
            }
        }
    }

    internal suspend fun awaitTaken(peer: SteeredPeer) {
        changes.first { isTaken(peer) }
    }

    @Synchronized
    private fun isTaken(peer: SteeredPeer) = line.outgoingOf(peer)?.isEmpty != false

    private fun use(act: () -> Unit) = change {
        usedId = line.targetId
        act()
    }

    @Synchronized
    private fun change(change: () -> Unit) {
        change.invoke()
        input.takeReturned()
        input.dropSent()
        due.set(listOfNotNull(line.nextAt, input.nextAt).minOrNull())
        shown.value = SteeringView(line.answers, line.controlledId, usedId, line.takesText, line.isBlocked, line.notice, input.keys.latches)
        if (input.isFieldBehind) cuts.update { it + 1 }
        changes.update { it + 1 }
        enterKeys.value = input.enters
    }
}

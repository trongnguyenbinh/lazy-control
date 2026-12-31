package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest

class ControlledDevice(player: GesturePlayer, private val clock: Clock, text: TextPlayer? = null) {
    private class Control(val peer: ControlPeer, val edge: ScreenEdge?, val pointer: Pointer, val reports: ReportPlayer) {
        val push = EdgePush()
    }

    private val typer = text?.let(::FieldTyper)
    private val repeat = KeyRepeat(clock)
    private val planner = GesturePlanner(player, clock, ::tellBlocked, ::type)
    private val told = LinkedHashMap<ControlPeer, ControlState?>()
    private val shown = MutableStateFlow(ControlView())
    private val shownPointer = MutableStateFlow<Point?>(null)
    private var control: Control? = null
    private var screen: Screen? = null
    private var lastPointer: Pointer? = null
    private var isLocked = false
    private var isStopped = false
    private var isLinkOpen = true
    private var isTypingPossible = false

    val view: StateFlow<ControlView> = shown.asStateFlow()
    val pointer: StateFlow<Point?> = shownPointer.asStateFlow()

    internal val isBusy: Boolean
        @Synchronized get() = control != null || planner.isInjecting

    @Synchronized
    fun serviceStarted(screen: Screen) {
        planner.forget()
        turnTo(screen)
        update()
    }

    @Synchronized
    fun serviceStopped() {
        screen = null
        isTypingPossible = false
        typer?.fieldChanged(null, isRestart = false)
        planner.forget()
        update()
    }

    @Synchronized
    fun screenChanged(screen: Screen) {
        if (this.screen != null && this.screen != screen) turnTo(screen)
    }

    @Synchronized
    fun lockChanged(isLocked: Boolean) {
        this.isLocked = isLocked
        update()
    }

    @Synchronized
    fun typingChanged(isPossible: Boolean) {
        isTypingPossible = isPossible && typer != null
        if (!isTypingPossible) repeat.stop()
        update()
    }

    @Synchronized
    fun telexChanged(isOn: Boolean) {
        typer?.useTelex(isOn)
    }

    @Synchronized
    fun fieldChanged(field: Field?, isRestart: Boolean = false) {
        typer?.fieldChanged(field, isRestart)
    }

    @Synchronized
    fun wordLost() {
        typer?.forget()
    }

    @Synchronized
    fun stop() {
        isStopped = true
        update()
    }

    @Synchronized
    fun allowAgain(): Boolean {
        if (isBusy) return false
        isStopped = false
        update()
        return true
    }

    @Synchronized
    fun played(id: Long, result: GestureResult) = planner.played(id, result)

    @Synchronized
    internal fun linkChanged(isOpen: Boolean) {
        isLinkOpen = isOpen
        update()
    }

    @Synchronized
    internal fun connected(peer: ControlPeer) {
        told[peer] = null
        update()
    }

    @Synchronized
    internal fun disconnected(peer: ControlPeer) {
        told.remove(peer)
        if (control?.peer === peer) endControl()
    }

    @Synchronized
    internal fun received(peer: ControlPeer, message: Message) {
        when (message.type) {
            MessageType.ENTER -> enter(peer, Entry.read(message.content))
            MessageType.LEAVE -> if (control?.peer === peer) endControl()
            MessageType.REPORT -> control?.takeIf { it.peer === peer }?.let { play(it, InputReport.read(message.content)) }
            MessageType.WRITE -> control?.takeIf { it.peer === peer }?.let { write(it, WrittenText.read(message.content)) }
            else -> Unit
        }
    }

    internal suspend fun repeatKeys(): Unit = repeat.nextAt.collectLatest { at ->
        while (at != null && clock.milliseconds() < at) delay(at - clock.milliseconds())
        if (at != null) repeatDue()
    }

    @Synchronized
    internal fun repeatDue() {
        val stroke = repeat.takeDue() ?: return
        if (planner.isIdle) planner.type(TypingStep.Stroke(stroke))
    }

    @Synchronized
    internal fun refresh() = update()

    private fun enter(peer: ControlPeer, entry: Entry) {
        val screen = screen
        val pointer = lastPointer
        val isFree = control == null || control?.peer === peer
        if (screen == null || pointer == null || !isFree || peer !in told || readinessFor(peer) != Readiness.READY) {
            peer.post(Message(MessageType.ENTER_REPLY, Flag.write(false)))
            return update()
        }
        if (control != null) stopInput()
        planner.begin(screen)
        pointer.enter(entry)
        control = Control(peer, entry.edge, pointer, ReportPlayer(pointer, planner, KeyboardPlayer(planner, repeat) { isTypingPossible }))
        peer.post(Message(MessageType.ENTER_REPLY, Flag.write(true)))
        peer.setControl(true)
        show()
    }

    private fun play(control: Control, report: InputReport) {
        if (readinessFor(control.peer) != Readiness.READY) return update()
        val push = control.reports.play(report)
        if (planner.isOverfull) return takeBack(control)
        shownPointer.value = control.pointer.position
        if (push != null && push.edge == control.edge && control.push.feed(push.edge, push.overshoot, clock.milliseconds())) {
            control.peer.post(Message(MessageType.EDGE, EdgePosition.write(push.fraction)))
        }
    }

    private fun write(control: Control, text: String) {
        if (readinessFor(control.peer) != Readiness.READY) return update()
        if (isTypingPossible) planner.type(TypingStep.Text(text))
        if (planner.isOverfull) takeBack(control)
    }

    private fun type(step: TypingStep) {
        if (step == TypingStep.Pause) repeat.stop()
        typer?.play(step)
    }

    private fun tellBlocked(isBlocked: Boolean) {
        control?.peer?.post(Message(MessageType.BLOCKED, Flag.write(isBlocked)))
    }

    private fun stopInput() {
        repeat.stop()
        planner.end()
        typer?.forget()
    }

    private fun update() {
        val current = told.keys.associateWith(::readinessFor)
        control?.let { if (current[it.peer] != Readiness.READY) takeBack(it) }
        for ((peer, readiness) in current) {
            val state = ControlState(readiness, typing = isTypingPossible && readiness != Readiness.OFF)
            if (told[peer] != state) peer.post(Message(MessageType.CONTROL_STATE, state.write()))
            told[peer] = state
        }
        show()
    }

    private fun readinessFor(peer: ControlPeer): Readiness = when {
        !peer.isAllowed || isStopped || !isLinkOpen || screen == null -> Readiness.OFF
        isLocked -> Readiness.LOCKED
        else -> Readiness.READY
    }

    private fun takeBack(control: Control) {
        control.peer.post(Message(MessageType.TAKE_BACK))
        endControl()
    }

    private fun endControl() {
        stopInput()
        control?.peer?.setControl(false)
        control = null
        show()
    }

    private fun turnTo(screen: Screen) {
        this.screen = screen
        lastPointer = lastPointer?.apply { turnTo(screen) } ?: Pointer(screen)
        if (control != null) planner.turnTo(screen)
        show()
    }

    private fun show() {
        shownPointer.value = control?.pointer?.position
        shown.value = ControlView(control?.peer?.let { Controller(it.id, it.name) }, isStopped)
    }
}

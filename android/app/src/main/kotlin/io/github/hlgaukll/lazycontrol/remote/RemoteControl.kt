package io.github.hlgaukll.lazycontrol.remote

import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.control.ControlView
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.control.Field
import io.github.hlgaukll.lazycontrol.control.Screen
import io.github.hlgaukll.lazycontrol.link.Clock
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class RemoteControl(scope: CoroutineScope, private val preferences: Preferences, telex: StateFlow<Boolean>) {
    private val main = Handler(Looper.getMainLooper())
    private val gate: GestureGate = GestureGate({ work -> main.post(work) }) { id, result -> device.played(id, result) }
    private val texts: TextGate = TextGate({ work -> main.post(work) }, SystemClock::elapsedRealtime) { device.wordLost() }
    private val service = MutableStateFlow(false)

    val device: ControlledDevice = ControlledDevice(gate, Clock(SystemClock::elapsedRealtime), texts)
    val view: StateFlow<ControlView> = device.view
    val isServiceOn: StateFlow<Boolean> = service.asStateFlow()
    val cancelling: StateFlow<Set<Long>> = gate.cancelling
    val isControlled: StateFlow<Boolean> = view.map { it.controller != null }.stateIn(scope, SharingStarted.Eagerly, false)

    init {
        if (preferences.choices.value.isControlStopped) device.stop()
        scope.launch { telex.collect(device::telexChanged) }
    }

    fun open(stage: Stage, screen: Screen, isLocked: Boolean) {
        gate.open(stage)
        device.lockChanged(isLocked)
        device.serviceStarted(screen)
        service.value = true
    }

    fun openTyping(stage: TextStage) {
        texts.open(stage)
        device.typingChanged(true)
        stage.tellField()
    }

    fun inputChanged(field: Field?, isRestart: Boolean) = synchronized(device) {
        texts.inputChanged(field, isRestart)
        device.fieldChanged(field, isRestart)
    }

    fun close() {
        service.value = false
        device.serviceStopped()
        gate.close()
        texts.close()
    }

    fun stop() {
        device.stop()
        preferences.setControlStopped(true)
    }

    fun breakOff() = device.stop()

    fun allowAgain(): Boolean = device.allowAgain().also { if (it) preferences.setControlStopped(false) }
}

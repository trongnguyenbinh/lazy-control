package io.github.hlgaukll.lazycontrol.pages.clipboard

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import io.github.hlgaukll.lazycontrol.clip.ClipReading
import io.github.hlgaukll.lazycontrol.clip.ClipSending
import io.github.hlgaukll.lazycontrol.clip.ClipSource
import io.github.hlgaukll.lazycontrol.clip.NotSent
import io.github.hlgaukll.lazycontrol.control.ControlView
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

class SendClipboardModel(
    private val sending: ClipSending,
    private val source: ClipSource,
    private val control: StateFlow<ControlView>,
    scope: CoroutineScope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
) : ViewModel(scope) {
    private val shown = MutableStateFlow(SendClipboardState())
    private var isRequested = false
    private var running: Job? = null

    val state: StateFlow<SendClipboardState> = shown.asStateFlow()

    private val isControlled: Boolean get() = control.value.controller != null

    init {
        viewModelScope.launch { control.collect { if (it.controller != null && (isRequested || running?.isActive == true)) withhold() } }
    }

    fun request() {
        if (isControlled) return withhold()
        running?.cancel()
        isRequested = true
        shown.value = SendClipboardState(SendClipboardPhase.WAITING)
    }

    fun windowFocused() {
        if (!isRequested) return
        if (isControlled) return withhold()
        isRequested = false
        running = viewModelScope.launch { shown.value = send() }
    }

    private fun withhold() {
        isRequested = false
        running?.cancel()
        shown.value = SendClipboardState.refused(NotSent.CONTROLLED)
    }

    private suspend fun send(): SendClipboardState {
        sending.refusal()?.let { return SendClipboardState.refused(it) }
        if (isControlled) return SendClipboardState.refused(NotSent.CONTROLLED)
        val content = when (val reading = source.read()) {
            is ClipReading.Refused -> return SendClipboardState.refused(reading.reason)
            is ClipReading.Read -> reading.content
        }
        val reach = sending.reach()
        if (reach.receivers.isEmpty()) return SendClipboardState.refused(reach.reason)
        return SendClipboardState.sentTo(sending.send(reach.receivers, content))
    }
}

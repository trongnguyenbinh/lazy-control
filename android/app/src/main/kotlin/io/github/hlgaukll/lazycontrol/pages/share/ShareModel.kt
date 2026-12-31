package io.github.hlgaukll.lazycontrol.pages.share

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import io.github.hlgaukll.lazycontrol.Sending
import io.github.hlgaukll.lazycontrol.clip.ClipSending
import io.github.hlgaukll.lazycontrol.clip.NotSent
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.connection.TransferDesk
import io.github.hlgaukll.lazycontrol.pages.Receiver
import io.github.hlgaukll.lazycontrol.pages.receiversOf
import io.github.hlgaukll.lazycontrol.share.SharedContent
import java.io.IOException
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

class ShareModel(private var content: SharedContent, link: PhoneLink, desk: TransferDesk, private val sending: Sending, private val clips: ClipSending) :
    ViewModel(), ShareActions {
    private val own = MutableStateFlow(stateOf(content))
    private val fileReceivers: Flow<List<Receiver>> = combine(link.paired, desk.view) { pcs, view -> receiversOf(view.receivers, pcs) }
    private val textReceivers: Flow<List<Receiver>> =
        link.paired.map { pcs -> pcs.filter { it.takesClipboard }.map { Receiver(it.id, it.name) } }

    val state: StateFlow<ShareState> = combine(own, fileReceivers, textReceivers) { shown, forFiles, forText ->
        shown.copy(receivers = if (shown.isText) forText else forFiles)
    }
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(), own.value)

    init {
        showNames(content)
    }

    fun take(next: SharedContent) {
        content = next
        own.value = stateOf(next)
        showNames(next)
    }

    override fun send(pcId: String?) {
        if (own.value.phase == SharePhase.WAITING || own.value.phase == SharePhase.SENT) return
        val shared = content
        update(shared) { it.copy(phase = SharePhase.WAITING, reason = null) }
        viewModelScope.launch { if (shared.text == null) sendFiles(shared, pcId) else sendText(shared, shared.text, pcId) }
    }

    private suspend fun sendFiles(files: SharedContent, pcId: String?) {
        val found = withTimeoutOrNull(WAITING_LIMIT) { fileReceivers.first { pcs -> pcs.any { pcId == null || it.id == pcId } } }
        when {
            found == null -> update(files) { it.copy(phase = SharePhase.NO_PC) }
            pcId == null && found.size > 1 -> update(files) { it.copy(phase = SharePhase.READY) }
            else -> sendTo(files, found.first { pcId == null || it.id == pcId })
        }
    }

    private suspend fun sendText(shared: SharedContent, text: ClipboardContent.Text, pcId: String?) {
        val reach = clips.reach(pcId)
        if (reach.receivers.isEmpty()) return refuse(shared, reach.reason)
        if (reach.receivers.size > 1) return update(shared) { it.copy(phase = SharePhase.READY) }
        val name = clips.send(reach.receivers, text).firstOrNull() ?: return refuse(shared, NotSent.LOST)
        update(shared) { it.copy(phase = SharePhase.SENT, sentTo = name) }
    }

    private fun refuse(shared: SharedContent, reason: NotSent) = update(shared) { it.copy(phase = SharePhase.REFUSED, reason = reason) }

    private fun showNames(files: SharedContent) {
        viewModelScope.launch {
            val names = namesOf(files)
            update(files) { it.copy(names = names) }
        }
    }

    private fun update(files: SharedContent, change: (ShareState) -> ShareState) {
        if (files === content) own.update(change)
    }

    private fun stateOf(shared: SharedContent): ShareState {
        val state = ShareState(shared.addresses.size, shared.refused, shared.isWithheld, characters = shared.text?.text?.length ?: 0)
        return if (shared.text?.fault == null) state else state.copy(phase = SharePhase.REFUSED, reason = NotSent.TEXT_TOO_LARGE)
    }

    private suspend fun namesOf(files: SharedContent): List<String> = try {
        sending.namesOf(files.addresses.take(MAX_NAMES))
    } catch (_: IOException) {
        emptyList()
    }

    private suspend fun sendTo(files: SharedContent, receiver: Receiver) {
        val isSent = sending.files(receiver.id, files.addresses)
        update(files) { it.copy(phase = if (isSent) SharePhase.SENT else SharePhase.READY, sentTo = receiver.name) }
    }

    private companion object {
        const val MAX_NAMES = 3
        const val WAITING_LIMIT = 15_000L
    }
}

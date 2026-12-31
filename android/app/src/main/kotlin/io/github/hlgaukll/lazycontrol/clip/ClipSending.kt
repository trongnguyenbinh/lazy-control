package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.withTimeoutOrNull

class ClipSending(scope: CoroutineScope, private val link: PhoneLink, private val clipboard: SharedClipboard) {
    val isAllowed: StateFlow<Boolean> =
        link.paired.map { pcs -> pcs.any { it.getsClipboard } }.stateIn(scope, SharingStarted.Eagerly, false)

    suspend fun refusal(): NotSent? {
        val pcs = withTimeoutOrNull(WAITING_LIMIT) { link.loadedPcs.first() } ?: return NotSent.NOT_CONNECTED
        return if (pcs.any { it.getsClipboard }) null else NotSent.NOT_ALLOWED
    }

    suspend fun reach(pcId: String? = null): ClipReach =
        ClipReach.within(WAITING_LIMIT, link.loadedPcs.map { pcs -> pcs.filter { pcId == null || it.id == pcId } })

    suspend fun send(receivers: List<PairedPc>, content: ClipboardContent): List<String> {
        val sent = clipboard.send(receivers.map { it.id }.toSet(), content)
        return receivers.filter { it.id in sent }.map { it.name }
    }

    private companion object {
        const val WAITING_LIMIT = 15_000L
    }
}

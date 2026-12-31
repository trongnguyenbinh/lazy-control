package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardAnswer
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.onEach
import kotlinx.coroutines.withTimeoutOrNull

class ClipReach private constructor(val receivers: List<PairedPc>, val reason: NotSent, private val isSettled: Boolean) {
    companion object {
        fun of(pcs: List<PairedPc>): ClipReach {
            val allowed = pcs.filter { it.getsClipboard }
            val answers = allowed.map { it.session?.clipboard }
            val receivers = allowed.filter { it.takesClipboard }
            val reason = when {
                allowed.isEmpty() -> NotSent.NOT_ALLOWED
                ClipboardAnswer.REFUSES in answers -> NotSent.PC_REFUSES
                ClipboardAnswer.MISSING in answers -> NotSent.PC_TOO_OLD
                else -> NotSent.NOT_CONNECTED
            }
            val isSettled = ClipboardAnswer.WAITING !in answers && (receivers.isNotEmpty() || null !in answers)
            return ClipReach(receivers, reason, isSettled)
        }

        suspend fun within(limit: Long, pcs: Flow<List<PairedPc>>): ClipReach {
            var last = ClipReach(emptyList(), NotSent.NOT_CONNECTED, false)
            return withTimeoutOrNull(limit) { pcs.map(::of).onEach { last = it }.first { it.isSettled } } ?: last
        }
    }
}

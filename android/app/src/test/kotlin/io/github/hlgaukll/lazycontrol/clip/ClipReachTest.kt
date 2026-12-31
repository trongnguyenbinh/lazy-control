package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardAnswer
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.flow.flowOf
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class ClipReachTest {
    private fun pc(id: String, answer: ClipboardAnswer?, getsClipboard: Boolean = true) =
        PairedPc(id, id, session = answer?.let { PcSession(4, false, it) }, getsClipboard = getsClipboard)

    private fun result(vararg pcs: PairedPc, limit: Long = 50): Pair<List<String>, NotSent> = runBlocking {
        val held = flow {
            emit(pcs.toList())
            awaitCancellation()
        }
        ClipReach.within(limit, held).run { receivers.map { it.id } to reason }
    }

    @Test
    fun `every allowed PC that takes it gets it`() {
        val pcs = arrayOf(
            pc("a", ClipboardAnswer.TAKES), pc("b", ClipboardAnswer.TAKES), pc("c", ClipboardAnswer.TAKES, getsClipboard = false),
            pc("d", ClipboardAnswer.REFUSES), pc("e", null)
        )
        assertEquals(listOf("a", "b"), result(*pcs, limit = 5_000).first)
    }

    @Test
    fun `the reason why nobody gets it`() {
        assertEquals(NotSent.NOT_ALLOWED, result(limit = 5_000).second)
        assertEquals(NotSent.NOT_ALLOWED, result(pc("a", ClipboardAnswer.TAKES, getsClipboard = false), limit = 5_000).second)
        assertEquals(NotSent.PC_REFUSES, result(pc("a", ClipboardAnswer.REFUSES), pc("b", ClipboardAnswer.MISSING), limit = 5_000).second)
        assertEquals(NotSent.PC_TOO_OLD, result(pc("a", ClipboardAnswer.MISSING), limit = 5_000).second)
        assertEquals(NotSent.NOT_CONNECTED, result(pc("a", null)).second)
        assertEquals(NotSent.NOT_CONNECTED, result(pc("a", ClipboardAnswer.WAITING)).second)
        assertEquals(NotSent.PC_REFUSES, result(pc("a", null), pc("b", ClipboardAnswer.REFUSES)).second)
    }

    @Test
    fun `a PC that connects in time is waited for, and pairs that never load count as not connected`() = runBlocking<Unit> {
        val pcs = flow {
            emit(listOf(pc("a", null)))
            delay(50)
            emit(listOf(pc("a", ClipboardAnswer.WAITING)))
            delay(50)
            emit(listOf(pc("a", ClipboardAnswer.TAKES)))
        }
        assertEquals(listOf("a"), ClipReach.within(5_000, pcs).receivers.map { it.id })
        val never = flow<List<PairedPc>> { awaitCancellation() }
        assertEquals(NotSent.NOT_CONNECTED, ClipReach.within(50, never).reason)
        assertEquals(NotSent.NOT_ALLOWED, ClipReach.within(50, flowOf(emptyList())).reason)
    }

    @Test
    fun `a connected PC that has not answered yet is waited for, an offline one is not`() = runBlocking<Unit> {
        val pcs = flow {
            emit(listOf(pc("a", ClipboardAnswer.TAKES), pc("b", ClipboardAnswer.WAITING), pc("c", null)))
            delay(50)
            emit(listOf(pc("a", ClipboardAnswer.TAKES), pc("b", ClipboardAnswer.TAKES), pc("c", null)))
            awaitCancellation()
        }
        assertEquals(listOf("a", "b"), withTimeout(4_000) { ClipReach.within(5_000, pcs) }.receivers.map { it.id })
        assertEquals(listOf("a"), result(pc("a", ClipboardAnswer.TAKES), pc("b", ClipboardAnswer.WAITING)).first)
        val notAllowed = pc("b", ClipboardAnswer.WAITING, getsClipboard = false)
        assertEquals(listOf("a"), withTimeout(4_000) { ClipReach.within(5_000, flow { emit(listOf(pc("a", ClipboardAnswer.TAKES), notAllowed)); awaitCancellation() }) }.receivers.map { it.id })
    }
}

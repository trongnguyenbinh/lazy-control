package io.github.hlgaukll.lazycontrol.pages.remote

import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import io.github.hlgaukll.lazycontrol.steering.SteeringAnswer
import io.github.hlgaukll.lazycontrol.steering.SteeringNotice
import io.github.hlgaukll.lazycontrol.steering.SteeringView
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test

class RemoteStateTest {
    private val offline = PairedPc("a", "A")
    private val waiting = PairedPc("b", "B", session = PcSession(4, false))
    private val ready = PairedPc("c", "C", session = PcSession(4, false))
    private val answers = mapOf("b" to SteeringAnswer.OFF, "c" to SteeringAnswer.READY)
    private val state = RemoteState(listOf(offline, waiting, ready), SteeringView(answers, takesText = true), isOpen = true)

    private fun note(state: RemoteState) = state.note.text

    @Test
    fun `the first PC that is ready is chosen, then a connected one, then any, until the user chooses`() {
        assertEquals("c", state.chosen?.id)
        assertEquals("b", state.copy(view = SteeringView()).chosen?.id)
        assertEquals("a", state.copy(pcs = listOf(offline)).chosen?.id)
        assertNull(state.copy(pcs = emptyList()).chosen)
        assertEquals("a", state.copy(chosenId = "a").chosen?.id)
        assertEquals("c", state.copy(chosenId = "gone").chosen?.id)
    }

    @Test
    fun `the page says why control is not possible`() {
        fun answered(answer: SteeringAnswer?) = note(state.copy(view = SteeringView(answer?.let { mapOf("c" to it) }.orEmpty(), takesText = true), chosenId = "c"))
        assertEquals(R.string.remote_none, note(state.copy(pcs = emptyList())))
        assertEquals(R.string.status_offline, note(state.copy(chosenId = "a")))
        assertEquals(R.string.remote_waiting, answered(null))
        assertEquals(R.string.remote_waiting, answered(SteeringAnswer.WAITING))
        assertEquals(R.string.remote_pc_too_old, answered(SteeringAnswer.MISSING))
        assertEquals(R.string.remote_off, answered(SteeringAnswer.OFF))
        assertEquals(R.string.remote_locked, answered(SteeringAnswer.LOCKED))
        assertEquals(R.string.remote_ready, answered(SteeringAnswer.READY))
        assertEquals(R.string.status_pair_again, note(state.copy(pcs = listOf(offline.copy(mustPairAgain = true)))))
        val old = ready.copy(session = PcSession(3, false))
        assertEquals(R.string.status_older, note(state.copy(pcs = listOf(old), view = SteeringView())))
    }

    @Test
    fun `the page says what happened during control`() {
        fun with(view: SteeringView) = note(state.copy(view = view.copy(answers = answers)))
        assertEquals(R.string.remote_controls, with(SteeringView(controlledId = "c", takesText = true)))
        assertEquals(R.string.remote_blocked, with(SteeringView(controlledId = "c", isBlocked = true, notice = SteeringNotice.TOO_LONG)))
        assertEquals(R.string.remote_refused, with(SteeringView(notice = SteeringNotice.REFUSED)))
        assertEquals(R.string.remote_taken_back, with(SteeringView(notice = SteeringNotice.TAKEN_BACK)))
        assertEquals(R.string.remote_too_long, with(SteeringView(controlledId = "c", notice = SteeringNotice.TOO_LONG)))
    }

    @Test
    fun `a PC that cannot type says so on the keyboard only`() {
        val silent = state.copy(view = SteeringView(answers))
        assertEquals(R.string.remote_ready, note(silent))
        assertEquals(R.string.remote_no_typing, note(silent.copy(tab = RemoteTab.KEYBOARD)))
        assertEquals(R.string.remote_ready, note(silent.copy(tab = RemoteTab.KEYBOARD, isOpen = false)))
    }
}

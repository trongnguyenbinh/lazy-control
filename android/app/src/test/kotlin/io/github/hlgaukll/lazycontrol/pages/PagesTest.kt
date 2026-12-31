package io.github.hlgaukll.lazycontrol.pages

import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import io.github.hlgaukll.lazycontrol.connection.PcStatus
import io.github.hlgaukll.lazycontrol.connection.TransferItem
import io.github.hlgaukll.lazycontrol.connection.TransferStatus
import io.github.hlgaukll.lazycontrol.connection.Trouble
import io.github.hlgaukll.lazycontrol.pages.connect.NewPcs
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test

class PagesTest {
    private val pc = PairedPc("a", "PC")
    private fun item(status: TransferStatus, trouble: Trouble? = null, number: Int = 1) = TransferItem(number, "a", "n", 1, true, status, trouble = trouble)

    @Test
    fun `the state of a PC`() {
        fun status(version: Int, hasFilesOn: Boolean, isOnHere: Boolean = true) = pc.copy(session = PcSession(version, hasFilesOn)).status(isOnHere)
        assertEquals(PcStatus.OFFLINE, pc.status(true))
        assertEquals(PcStatus.PAIR_AGAIN, pc.copy(mustPairAgain = true).status(true))
        assertEquals(PcStatus.NO_FILES, status(1, false))
        assertEquals(PcStatus.FILES_OFF, status(4, false))
        assertEquals(PcStatus.CONNECTED, status(4, false, isOnHere = false))
        assertEquals(PcStatus.OLDER, status(3, true))
        assertEquals(PcStatus.NEWER, status(5, true))
        assertEquals(PcStatus.CONNECTED, status(4, true))
    }

    @Test
    fun `a failure without a reason points to the other device`() {
        assertEquals(R.string.problem_see_other, troubleOf(item(TransferStatus.FAILED)))
        assertEquals(R.string.problem_no_space, troubleOf(item(TransferStatus.FAILED, Trouble.NO_SPACE)))
        assertNull(troubleOf(item(TransferStatus.DONE)))
    }

    @Test
    fun `pause and resume belong to this side`() {
        val paused = item(TransferStatus.PAUSED)
        assertEquals(listOf(true, false), listOf(paused.canPause, paused.canResume))
        assertEquals(listOf(false, true), paused.copy(isPausedHere = true).let { listOf(it.canPause, it.canResume) })
        assertEquals(listOf(false, false), item(TransferStatus.DONE).let { listOf(it.canPause, it.canResume) })
        assertEquals(0f, paused.progress)
    }

    @Test
    fun `while files are being saved nothing can be pressed`() {
        val saving = item(TransferStatus.RUNNING).copy(isPublishing = true)
        assertEquals(listOf(false, false, false), listOf(saving.canPause, saving.canResume, saving.canCancel))
        assertEquals(false, saving.copy(isPausedHere = true).canResume)
        assertEquals(R.string.state_publishing, textOf(saving))
        assertEquals(R.string.state_running, textOf(item(TransferStatus.RUNNING)))
        assertEquals(listOf(true, false), listOf(item(TransferStatus.RUNNING).canCancel, item(TransferStatus.DONE).canCancel))
    }

    @Test
    fun `the newest transfer comes first and a removed PC has no name`() {
        val rows = rowsOf(listOf(item(TransferStatus.DONE), item(TransferStatus.DONE, number = 2).copy(pcId = "gone")), listOf(pc))
        assertEquals(listOf(2 to "?", 1 to "PC"), rows.map { it.item.number to it.pcName })
        assertEquals(listOf(Receiver("a", "PC")), receiversOf(setOf("a", "gone"), listOf(pc)))
    }

    @Test
    fun `names of left out files are shortened and a missing name is marked`() {
        assertEquals(MissingNames("a, ?", 0), MissingNames.of(listOf("a", "")))
        assertEquals(MissingNames("1, 2, 3, 4, 5", 2), MissingNames.of(listOf("1", "2", "3", "4", "5", "6", "7")))
    }

    @Test
    fun `only a PC that was paired now is new`() {
        val pcs = NewPcs()
        assertNull(pcs.next(emptySet(), false))
        assertNull(pcs.next(setOf("a"), false))
        assertEquals("b", pcs.next(setOf("a", "b"), true))
        assertNull(pcs.next(setOf("a", "b"), true))
        assertNull(pcs.next(setOf("b"), true))
    }
}

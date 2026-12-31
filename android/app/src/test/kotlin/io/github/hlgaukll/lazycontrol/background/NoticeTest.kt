package io.github.hlgaukll.lazycontrol.background

import io.github.hlgaukll.lazycontrol.connection.TransferItem
import io.github.hlgaukll.lazycontrol.connection.TransferStatus
import io.github.hlgaukll.lazycontrol.control.ControlView
import io.github.hlgaukll.lazycontrol.control.Controller
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class NoticeTest {
    private fun item(status: TransferStatus, number: Int = 1, done: Long = 0, total: Long = 0, isPausedHere: Boolean = false) =
        TransferItem(number, "a", "n", 1, true, status, done, total, isPausedHere)

    @Test
    fun `ended transfers do not count`() {
        assertEquals(NoticeContent(NoticeKind.READY), NoticeContent.of(listOf(item(TransferStatus.DONE, done = 5, total = 5))))
    }

    @Test
    fun `running transfers are added up`() {
        val items = listOf(item(TransferStatus.RUNNING, 1, 10, 100), item(TransferStatus.PAUSED, 2, 5, 50, true), item(TransferStatus.DONE, 3, 7, 7))
        assertEquals(NoticeContent(NoticeKind.RUNNING, 2, 15, 150, canPause = true), NoticeContent.of(items))
    }

    @Test
    fun `resume is there when everything is paused here`() {
        assertEquals(NoticeContent(NoticeKind.PAUSED, 1, canResume = true), NoticeContent.of(listOf(item(TransferStatus.PAUSED, isPausedHere = true))))
        assertEquals(NoticeContent(NoticeKind.PAUSED, 1, canPause = true), NoticeContent.of(listOf(item(TransferStatus.PAUSED))))
    }

    @Test
    fun `the notification has no buttons while everything is being saved`() {
        val saving = item(TransferStatus.RUNNING).copy(isPublishing = true)
        assertEquals(NoticeContent(NoticeKind.RUNNING, 1, canCancel = false), NoticeContent.of(listOf(saving)))
        assertEquals(NoticeContent(NoticeKind.RUNNING, 2, canPause = true), NoticeContent.of(listOf(saving, item(TransferStatus.RUNNING, 2))))
    }

    @Test
    fun `waiting is said when nothing runs`() {
        assertEquals(NoticeKind.WAITING, NoticeContent.of(listOf(item(TransferStatus.WAITING), item(TransferStatus.PAUSED, 2))).kind)
    }

    @Test
    fun `speed counts only what moved in the last seconds`() {
        val meter = SpeedMeter()
        fun at(time: Long, done: Long) = meter.measure(time, listOf(item(TransferStatus.RUNNING, done = done)))
        assertEquals(0, at(0, 1_000_000))
        assertEquals(1000, at(1000, 1_001_000))
        assertEquals(1000, at(5000, 1_005_000))
        assertEquals(0, at(20_000, 1_005_000))
        assertEquals(0, meter.measure(21_000, listOf(item(TransferStatus.RUNNING, 9, 800_000))))
    }

    @Test
    fun `the clipboard is offered while nothing else is open`() {
        val ready = NoticeState(NoticeContent.of(emptyList()), ControlView(), canSendClipboard = true)
        assertEquals(true, ready.offersClipboard)
        assertEquals(false, ready.copy(canSendClipboard = false).offersClipboard)
        assertEquals(false, ready.copy(content = NoticeContent.of(listOf(item(TransferStatus.WAITING)))).offersClipboard)
        assertEquals(false, ready.copy(control = ControlView(controller = Controller("a", "PC"))).offersClipboard)
    }
}

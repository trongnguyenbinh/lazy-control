package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.FakeMirrorPeer
import io.github.hlgaukll.lazycontrol.link.KnownPc
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.link.TestClock
import io.github.hlgaukll.lazycontrol.pictures.HeldPictures
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.async
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.yield
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class NoticeViewerTest {
    private val id = "a".repeat(64)
    private val clock = TestClock()
    private val echoes = EchoMemory(clock)
    private val pictures = HeldPictures(clock)
    private val viewer = NoticeViewer(clock, echoes, pictures)
    private val shows = MirrorRights(showsNotices = true)
    private val peer = FakeMirrorPeer(id, mirrorRights = shows)

    private fun notice(id: Int, isQuiet: Boolean = false, time: Long = id.toLong(), icon: PictureName? = null) =
        Notice(id, "Mail", "mail", "Title $id", "Text", time, isQuiet, false, icon)

    private fun shown(): PcNotices? {
        clock.now += 250
        viewer.refresh()
        return viewer.view.value[id]
    }

    private fun ids() = shown()?.notices?.map { it.notice.id }

    private fun start() {
        viewer.connected(peer)
        viewer.gone(peer, 0)
    }

    private fun known(rights: MirrorRights) = listOf(KnownPc(id, "Desk", mirror = rights))

    @Test
    fun `the PC hears whether its notifications are shown, at the start and at each change`() {
        peer.mirrorRights = MirrorRights()
        viewer.connected(peer)
        viewer.received(peer, notice(1))
        assertEquals(null, shown())
        assertEquals(listOf(0), peer.flags(MessageType.NOTICES_ON))
        peer.mirrorRights = shows
        viewer.refresh(known(shows))
        assertEquals(listOf(0, 1), peer.flags(MessageType.NOTICES_ON))
        viewer.received(peer, notice(1))
        assertEquals(listOf(1), ids())
        viewer.refresh(known(MirrorRights()))
        assertEquals(null, shown())
        assertEquals(listOf(0, 1, 0), peer.flags(MessageType.NOTICES_ON))
    }

    @Test
    fun `notifications come, change and go, the newest first`() {
        start()
        listOf(1, 2, 3).forEach { viewer.received(peer, notice(it)) }
        viewer.received(peer, notice(2, time = 9))
        assertEquals(listOf(2, 3, 1), ids())
        viewer.gone(peer, 3)
        viewer.gone(peer, 77)
        assertEquals(listOf(2, 1), ids())
        viewer.gone(peer, 0)
        assertEquals(emptyList<Int>(), ids())
        (1..51).forEach { viewer.received(peer, notice(it)) }
        assertEquals((51 downTo 2).toList(), ids())
    }

    @Test
    fun `after the session the list stays but is not current, and the next session replaces it`() {
        start()
        viewer.received(peer, notice(1))
        viewer.received(peer, notice(2))
        viewer.disconnected(peer)
        assertEquals(listOf(false, 2), viewer.view.value.getValue(id).let { listOf(it.isCurrent, it.notices.size) })
        viewer.dismiss(id, 1)
        assertTrue(peer.texts(MessageType.NOTICE_ACT).isEmpty())
        val again = FakeMirrorPeer(id, mirrorRights = shows)
        viewer.connected(again)
        assertFalse(viewer.view.value.getValue(id).isCurrent)
        viewer.received(again, notice(1))
        assertEquals(listOf(1), ids())
        viewer.disconnected(again)
        viewer.refresh(emptyList())
        assertEquals(null, shown())
    }

    @Test
    fun `at most 3 together and 10 in a minute are announced`() {
        start()
        val announced = mutableListOf<Int>()
        for (number in 1..60) {
            viewer.received(peer, notice(number))
            if (shown()!!.notices.first().isAnnounced) announced += number
            clock.now += 750
        }
        assertEquals(listOf(1, 2, 3, 7, 8, 9, 13, 14, 15, 19), announced)
        clock.now += 60_000
        viewer.received(peer, notice(61, isQuiet = true))
        assertFalse(shown()!!.notices.first().isAnnounced)
    }

    @Test
    fun `the shown list changes at most four times in a second`() {
        start()
        clock.now += 250
        viewer.received(peer, notice(1))
        viewer.received(peer, notice(2))
        assertEquals(1, viewer.view.value.getValue(id).notices.size)
        clock.now += 250
        viewer.received(peer, notice(3))
        assertEquals(3, viewer.view.value.getValue(id).notices.size)
    }

    @Test
    fun `more than 300 messages in 10 s end the interest until the user turns it on again`() = runBlocking<Unit> {
        start()
        val flood = async { viewer.floods.first() }
        yield()
        repeat(299) { viewer.received(peer, notice(it + 1)) }
        assertEquals(listOf(1), peer.flags(MessageType.NOTICES_ON))
        repeat(5) { viewer.received(peer, notice(it + 1)) }
        assertEquals(id, flood.await())
        assertEquals(listOf(1, 0), peer.flags(MessageType.NOTICES_ON))
        assertEquals(listOf(true, 0), shown()!!.let { listOf(it.isStopped, it.notices.size) })
        viewer.refresh(known(shows))
        assertEquals(listOf(1, 0), peer.flags(MessageType.NOTICES_ON))
        viewer.refresh(known(MirrorRights()))
        assertTrue(shown()!!.isStopped)
        viewer.refresh(known(shows))
        assertEquals(listOf(1, 0, 1), peer.flags(MessageType.NOTICES_ON))
        assertFalse(shown()!!.isStopped)
    }

    @Test
    fun `a removed PC that was stopped leaves nothing behind`() {
        start()
        repeat(301) { viewer.received(peer, notice(it + 1)) }
        assertTrue(shown()!!.isStopped)
        viewer.refresh(emptyList())
        assertEquals(null, shown())
        viewer.disconnected(peer)
        assertEquals(null, shown())
    }

    @Test
    fun `a source that keeps to its limits is never stopped`() {
        start()
        repeat(250) { viewer.received(peer, notice(it + 1)) }
        repeat(20) {
            clock.now += 10_000
            repeat(100) { viewer.received(peer, notice(it + 1)) }
        }
        assertEquals(listOf(1), peer.flags(MessageType.NOTICES_ON))
    }

    @Test
    fun `a dismissed one is hidden and stays away once it is gone`() {
        start()
        viewer.received(peer, notice(1))
        viewer.dismiss(id, 1)
        viewer.dismiss(id, 1)
        assertEquals(listOf("""{"request":1,"id":1,"action":"dismiss"}"""), peer.texts(MessageType.NOTICE_ACT))
        assertEquals(emptyList<Int>(), ids())
        viewer.answered(peer, NoticeDone(1, NoticeResult.DONE))
        viewer.gone(peer, 1)
        clock.now += 6_000
        assertEquals(emptyList<Int>(), ids())
    }

    @Test
    fun `a dismissed one comes back when it was refused or nothing happened`() {
        start()
        (1..4).forEach {
            viewer.received(peer, notice(it))
            viewer.dismiss(id, it)
        }
        viewer.answered(peer, NoticeDone(1, NoticeResult.NOT_ALLOWED))
        viewer.answered(peer, NoticeDone(2, NoticeResult.NOT_POSSIBLE))
        viewer.answered(peer, NoticeDone(3, NoticeResult.DONE))
        assertEquals(mapOf(1 to ActProblem.NOT_ALLOWED, 2 to ActProblem.NOT_POSSIBLE), shown()!!.notices.associate { it.notice.id to it.problem })
        clock.now += 5_000
        assertEquals(
            mapOf(1 to ActProblem.NOT_ALLOWED, 2 to ActProblem.NOT_POSSIBLE, 3 to ActProblem.NOT_CONFIRMED, 4 to ActProblem.NOT_CONFIRMED),
            shown()!!.notices.associate { it.notice.id to it.problem }
        )
    }

    @Test
    fun `what arrived is remembered against echoes, and its icon is asked for once`() {
        val icon = PictureName("0".repeat(32))
        pictures.connected(peer)
        start()
        viewer.received(peer, notice(1, icon = icon))
        viewer.received(peer, notice(2, icon = icon))
        assertEquals(clock.now + 60_000, echoes.heldUntil(id, "Title 1", "Text"))
        assertEquals(null, echoes.heldUntil("other", "Title 1", "Text"))
        assertEquals(1, peer.posted.count { it.type == MessageType.IMAGE_ASK })
    }
}

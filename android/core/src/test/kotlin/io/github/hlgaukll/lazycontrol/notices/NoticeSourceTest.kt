package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.FakeMirrorPeer
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.link.TestClock
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class NoticeSourceTest {
    private val clock = TestClock()
    private val acts = mutableListOf<String>()
    private var isPossible = true
    private val actor = object : NoticeActor {
        override fun dismiss(key: String): Boolean {
            acts += "dismiss $key"
            return isPossible
        }

        override fun reply(key: String, text: String): Boolean {
            acts += "reply $key $text"
            return isPossible
        }
    }
    private val echoes = EchoMemory(clock)
    private val source = NoticeSource(clock, actor, listOf("code"), echoes)
    private val peer = FakeMirrorPeer(mirrorRights = MirrorRights(getsNotices = true))

    private fun notice(
        key: String, text: String? = "Hello", title: String? = "Lan", appId: String = "com.example.chat", isSilent: Boolean = false,
        alertsOnce: Boolean = false, canReply: Boolean = false, icon: SmallPicture? = null, otherTexts: List<String> = emptyList()
    ) = LocalNotice(key, "Chat", appId, title, text, 1_000, isSilent, alertsOnce, canReply, icon, otherTexts)

    private fun next(): String? {
        val message = source.next(peer).message ?: return null
        return when (message.type) {
            MessageType.NOTICE -> Notice.read(message.content).let { "${it.id} ${it.title} ${it.text}${if (it.isQuiet) " quiet" else ""}${if (it.canReply) " reply" else ""}" }
            MessageType.NOTICE_GONE -> "gone ${NoticeGone.read(message.content)}"
            MessageType.NOTICE_DONE -> NoticeDone.read(message.content).let { "done ${it.request} ${it.result}" }
            else -> "${message.type}"
        }
    }

    private fun all() = generateSequence { next() }.toList()

    private fun start() {
        source.connected(peer)
        source.accessGiven(emptyList())
        source.turned(peer, true)
        assertEquals(listOf("gone 0"), all())
    }

    private fun act(request: Int, id: Int, action: String = "dismiss", text: String? = null) =
        source.received(peer, NoticeAct(request, id, action, text))

    @Test
    fun `nothing goes out before the viewer asks and the user allows it`() {
        source.connected(peer)
        source.accessGiven(listOf(notice("a")))
        assertEquals(emptyList<String>(), all())
        peer.mirrorRights = MirrorRights()
        source.turned(peer, true)
        assertEquals(listOf("gone 0"), all())
        peer.mirrorRights = MirrorRights(getsNotices = true)
        source.refresh(setOf("desk"))
        assertEquals(listOf("gone 0", "1 Lan Hello quiet"), all())
        source.turned(peer, false)
        source.posted(notice("b"))
        assertEquals(emptyList<String>(), all())
    }

    @Test
    fun `a permission or an access that ends takes everything back`() {
        start()
        source.posted(notice("a"))
        assertEquals(listOf("1 Lan Hello"), all())
        peer.mirrorRights = MirrorRights()
        assertEquals(listOf("gone 0"), all())
        peer.mirrorRights = MirrorRights(getsNotices = true)
        clock.now += 1_000
        assertEquals(listOf("gone 0", "1 Lan Hello quiet"), all())
        source.accessLost()
        assertEquals(listOf("gone 0"), all())
        source.posted(notice("late"))
        assertEquals(emptyList<String>(), all())
        source.accessGiven(listOf(notice("a")))
        assertEquals(listOf("gone 0", "2 Lan Hello quiet"), all())
    }

    @Test
    fun `what waits to be written goes only while it is still allowed, and all comes again later`() {
        fun mayGo() = source.mayGo(peer, "com.example.chat")
        start()
        source.posted(notice("a"))
        assertEquals("com.example.chat", source.next(peer).appId)
        assertTrue(mayGo())
        peer.mirrorRights = MirrorRights()
        assertFalse(mayGo())
        peer.mirrorRights = MirrorRights(getsNotices = true)
        clock.now += 1_000
        val gone = source.next(peer)
        assertEquals(listOf(MessageType.NOTICE_GONE, null), listOf(gone.message?.type, gone.appId))
        assertEquals(listOf("1 Lan Hello quiet"), all())
        source.setHidden(setOf("com.example.chat"))
        assertFalse(mayGo())
        source.setHidden(emptySet())
        assertTrue(mayGo())
        source.turned(peer, false)
        assertFalse(mayGo())
        source.turned(peer, true)
        source.accessLost()
        assertFalse(mayGo())
        source.disconnected(peer)
        assertFalse(mayGo())
    }

    @Test
    fun `a change keeps the number, goes out once a second and only as the newest state`() {
        start()
        source.posted(notice("a", "1"))
        assertEquals(listOf("1 Lan 1"), all())
        source.posted(notice("a", "2"))
        source.posted(notice("a", "3", alertsOnce = true))
        val step = source.next(peer)
        assertNull(step.message)
        assertEquals(101_000L, step.at)
        clock.now += 1_000
        assertEquals(listOf("1 Lan 3"), all())
        source.posted(notice("a", "4", alertsOnce = true))
        clock.now += 1_000
        assertEquals(listOf("1 Lan 4 quiet"), all())
        source.posted(notice("a", "5"))
        source.removed("a")
        assertEquals(listOf("gone 1"), all())
        source.posted(notice("a", "6"))
        assertEquals(listOf("2 Lan 6"), all())
    }

    @Test
    fun `at most 10 messages go out in a second and what was removed meanwhile never does`() {
        start()
        clock.now += 1_000
        repeat(15) { source.posted(notice("$it", "$it")) }
        assertEquals((1..10).map { "$it Lan ${it - 1}" }, all())
        assertEquals(102_000L, source.next(peer).at)
        source.removed("12")
        clock.now += 1_000
        assertEquals(listOf("11 Lan 10", "12 Lan 11", "14 Lan 13", "15 Lan 14"), all())
    }

    @Test
    fun `the viewer has at most 50, and the oldest goes first`() {
        start()
        val seen = mutableListOf<String>()
        repeat(51) { source.posted(notice("$it")) }
        repeat(6) {
            clock.now += 1_000
            seen += all()
        }
        assertEquals("2 Lan Hello", seen.first())
        assertEquals(50, seen.size)
        source.posted(notice("new"))
        clock.now += 1_000
        assertEquals(listOf("gone 2", "52 Lan Hello"), all())
    }

    @Test
    fun `a new session gets everything, and what it had before is quiet`() {
        start()
        source.posted(notice("a"))
        assertEquals(listOf("1 Lan Hello"), all())
        source.disconnected(peer)
        source.posted(notice("b"))
        source.connected(peer)
        assertEquals(emptyList<String>(), all())
        source.turned(peer, true)
        assertEquals(listOf("gone 0", "1 Lan Hello quiet", "2 Lan Hello"), all())
    }

    @Test
    fun `silent ones and Do not disturb are quiet`() {
        start()
        source.posted(notice("a", isSilent = true))
        assertEquals(listOf("1 Lan Hello quiet"), all())
        source.setQuietTime(true)
        source.posted(notice("b"))
        assertEquals(listOf("2 Lan Hello quiet"), all())
        source.setQuietTime(false)
        source.posted(notice("c"))
        assertEquals(listOf("3 Lan Hello"), all())
    }

    @Test
    fun `a hidden app sends nothing, and hiding takes back what is there`() {
        start()
        source.posted(notice("a"))
        source.posted(notice("b", appId = "com.example.mail"))
        assertEquals(2, all().size)
        source.setHidden(setOf("com.example.chat"))
        assertEquals(listOf("gone 1"), all())
        source.posted(notice("c"))
        assertEquals(emptyList<String>(), all())
    }

    @Test
    fun `of a one-time code only the name of the app goes out`() {
        start()
        peer.mirrorRights = MirrorRights(getsNotices = true, repliesToNotices = true)
        source.posted(notice("a", "Your code is 482913", canReply = true))
        source.posted(notice("b", "482913", title = "Your code"))
        source.posted(notice("c", "x".repeat(1_200) + " code 482913"))
        source.posted(notice("d", otherTexts = listOf("Work", "Your code is 482913")))
        assertEquals(listOf("1 null null", "2 null null", "3 null null", "4 null null"), all())
    }

    @Test
    fun `texts are cut without splitting a pair and cleaned`() {
        start()
        source.posted(notice("a", "\uD83D\uDE00".repeat(600) + "a", title = "a\nb\u0007 "))
        val sent = Notice.read(source.next(peer).message!!.content)
        assertEquals("a b", sent.title)
        assertEquals("\uD83D\uDE00".repeat(500), sent.text)
        source.posted(notice("b", "a" + "\uD83D\uDE00".repeat(600)))
        assertEquals(999, Notice.read(source.next(peer).message!!.content).text?.length)
        source.posted(notice("c", " ", title = ""))
        assertEquals("3 null null", next())
    }

    @Test
    fun `what this viewer sent in the last minute does not go back to it`() {
        start()
        val other = FakeMirrorPeer("other", mirrorRights = MirrorRights(getsNotices = true))
        source.connected(other)
        source.turned(other, true)
        source.next(other)
        echoes.add("desk", "Lan", "Hello ")
        clock.now += 60_000
        source.posted(notice("a"))
        assertEquals(emptyList<String>(), all())
        assertEquals(MessageType.NOTICE, source.next(other).message?.type)
        assertEquals(160_001L, source.next(peer).at)
        clock.now += 1
        assertEquals(listOf("1 Lan Hello quiet"), all())
        source.posted(notice("b"))
        assertEquals(listOf("2 Lan Hello"), all())
        echoes.add("desk", "Lan", "Hello")
        source.refresh(setOf("desk"))
        assertEquals(emptyList<String>(), all())
        echoes.add("desk", null, null)
        source.posted(notice("c", null, null))
        assertEquals(listOf("3 null null"), all())
    }

    @Test
    fun `the viewer dismisses only what it was shown`() {
        start()
        source.posted(notice("a"))
        act(1, 1)
        assertEquals(listOf("done 1 NOT_POSSIBLE", "1 Lan Hello"), all())
        act(2, 1)
        assertEquals(listOf("dismiss a"), acts)
        source.removed("a")
        assertEquals(listOf("done 2 DONE", "gone 1"), all())
        act(3, 1)
        act(4, 1, "archive")
        assertEquals(listOf("done 3 NOT_POSSIBLE", "done 4 NOT_POSSIBLE"), all())
        source.posted(notice("b"))
        assertEquals(1, all().size)
        isPossible = false
        act(5, 2)
        peer.mirrorRights = MirrorRights()
        act(6, 2)
        assertEquals(listOf("done 5 NOT_POSSIBLE", "done 6 NOT_ALLOWED", "gone 0"), all())
        assertEquals(listOf("dismiss a", "dismiss b"), acts)
    }

    @Test
    fun `a reply needs its own permission and a notification that takes one`() {
        start()
        source.posted(notice("a", canReply = true))
        source.posted(notice("b"))
        assertEquals(listOf("1 Lan Hello", "2 Lan Hello"), all())
        act(1, 1, "reply", "Yes")
        assertEquals(listOf("done 1 NOT_ALLOWED"), all())
        peer.mirrorRights = MirrorRights(getsNotices = true, repliesToNotices = true)
        source.refresh(setOf("desk"))
        clock.now += 1_000
        assertEquals(listOf("1 Lan Hello quiet reply"), all())
        act(2, 1, "reply", "Yes")
        act(3, 2, "reply", "Yes")
        assertEquals(listOf("done 2 DONE", "done 3 NOT_POSSIBLE"), all())
        assertEquals(listOf("reply a Yes"), acts)
    }

    @Test
    fun `at most 10 actions are carried out in a second, and a flood of them stays bounded`() {
        start()
        source.posted(notice("a"))
        all()
        repeat(500) { act(it + 1, 1) }
        assertEquals(10, acts.size)
        val done = all()
        assertEquals(64, done.size)
        assertEquals("done 11 NOT_POSSIBLE", done[10])
    }

    @Test
    fun `an icon is given only after it was named in this session and while the permission holds`() {
        val icon = SmallPicture.of(SAMPLE_PNG.hexToByteArray())!!
        start()
        source.posted(notice("a", icon = icon))
        assertNull(source.iconFor(peer, icon.name))
        all()
        assertNotNull(source.iconFor(peer, icon.name))
        peer.mirrorRights = MirrorRights()
        assertNull(source.iconFor(peer, icon.name))
        peer.mirrorRights = MirrorRights(getsNotices = true)
        source.disconnected(peer)
        source.connected(peer)
        source.turned(peer, true)
        assertNull(source.iconFor(peer, icon.name))
    }

    @Test
    fun `without an answer for 5 s the app of the viewer counts as old`() {
        source.connected(peer)
        assertEquals(mapOf("desk" to ViewerAnswer.WAITING), source.answers.value)
        clock.now += 5_000
        source.refresh(setOf("desk"))
        assertEquals(ViewerAnswer.MISSING, source.answers.value["desk"])
        source.turned(peer, false)
        assertEquals(ViewerAnswer.REFUSES, source.answers.value["desk"])
        source.turned(peer, true)
        assertEquals(ViewerAnswer.TAKES, source.answers.value["desk"])
        source.disconnected(peer)
        assertTrue(source.answers.value.isEmpty())
    }

    private companion object {
        const val SAMPLE_PNG = "89504e470d0a1a0a0000000d4948445200000004000000040802000000269309290000001049444154789c6390cf7f0d470cc4710058321791093cac750000000049454e44ae426082"
    }
}

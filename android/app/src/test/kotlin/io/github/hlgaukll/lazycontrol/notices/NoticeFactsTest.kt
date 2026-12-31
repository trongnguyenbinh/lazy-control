package io.github.hlgaukll.lazycontrol.notices

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class NoticeFactsTest {
    @Test
    fun `a usual notification may leave, also one that cancels itself or alerts once`() {
        assertTrue(NoticeFacts().mayLeave)
        assertTrue(NoticeFacts(flags = 0x18, visibility = 1, category = "msg", template = "android.app.Notification\$MessagingStyle").mayLeave)
    }

    @Test
    fun `what belongs to this device stays`() {
        val kept = listOf(
            NoticeFacts(isOwn = true), NoticeFacts(isOfOtherUser = true), NoticeFacts(hasProgress = true), NoticeFacts(hasPlayer = true),
            NoticeFacts(flags = 0x2), NoticeFacts(flags = 0x40), NoticeFacts(flags = 0x100), NoticeFacts(flags = 0x200), NoticeFacts(flags = 0x218),
            NoticeFacts(visibility = -1), NoticeFacts(category = "call"), NoticeFacts(category = "transport"), NoticeFacts(category = "progress"),
            NoticeFacts(category = "service"), NoticeFacts(template = "android.app.Notification\$MediaStyle"),
            NoticeFacts(template = "android.app.Notification\$DecoratedMediaCustomViewStyle"), NoticeFacts(template = "android.app.Notification\$CallStyle")
        )
        kept.forEach { assertFalse(it.mayLeave, "$it") }
    }

    @Test
    fun `one that the channel or the system hides on the lock screen stays`() {
        assertFalse(NoticeFacts(rankVisibility = -1).mayLeave)
        assertFalse(NoticeFacts(channelVisibility = -1).mayLeave)
        assertFalse(NoticeFacts(visibility = 1, rankVisibility = -1, channelVisibility = 1).mayLeave)
        for (other in listOf(-1000, 0, 1)) assertTrue(NoticeFacts(rankVisibility = other, channelVisibility = other).mayLeave, "$other")
    }

    @Test
    fun `the text is the short one, else the long one, else the lines`() {
        assertEquals("short", NoticeFacts.textOf("short", "long", listOf("a")))
        assertEquals("long", NoticeFacts.textOf(" ", "long", listOf("a")))
        assertEquals("a\nb", NoticeFacts.textOf(null, null, listOf("a", null, "b")))
        assertEquals(null, NoticeFacts.textOf(null, "", emptyList()))
    }

    @Test
    fun `a cover fits into the square and keeps its shape`() {
        assertEquals(128 to 64, fittingSize(1000, 500, 128))
        assertEquals(1 to 128, fittingSize(1, 5000, 128))
        assertEquals(100 to 20, fittingSize(100, 20, 128))
    }
}

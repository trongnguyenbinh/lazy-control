package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.pictures.PictureName
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Test

class PostingPlanTest {
    private val plan = PostingPlan()
    private val icon = PictureName("0".repeat(32))

    private fun shown(id: Int, text: String = "Text", isAnnounced: Boolean = true, app: String = "Mail") =
        ShownNotice(Notice(id, app, "mail", "Title", text, id.toLong(), !isAnnounced, false, icon), isAnnounced)

    private fun pc(vararg notices: ShownNotice, isCurrent: Boolean = true) =
        mapOf("a" to PcNotices("DESK", isCurrent, false, notices.toList().reversed()))

    private fun steps(pcs: Map<String, PcNotices>, isCovered: Boolean = false, mayPost: Boolean = true, icons: Map<String, Set<PictureName>> = emptyMap()): List<String> {
        val wanted = plan.wanted(pcs, PostingRules(mayPost, isLocked = isCovered), icons)
        return generateSequence { plan.next(wanted)?.also(plan::done) }.map { step ->
            when (step) {
                is PostingPlan.Step.Cancel -> "cancel ${step.key}"
                is PostingPlan.Step.Post -> "${if (step.isLoud) "loud" else "quiet"} ${step.posting.key}"
            }
        }.toList()
    }

    @Test
    fun `each is posted once with one summary, and only an announced one is heard`() {
        val pcs = pc(shown(1), shown(2, isAnnounced = false))
        assertEquals(listOf("loud a/1", "quiet a/2", "quiet a/summary"), steps(pcs))
        assertEquals(emptyList<String>(), steps(pcs))
        assertEquals(listOf("loud a/1"), steps(pc(shown(1, "New"), shown(2, isAnnounced = false))))
        assertEquals(listOf("quiet a/1"), steps(pc(shown(1, "Newer", isAnnounced = false), shown(2, isAnnounced = false))))
        assertEquals(listOf("cancel a/2", "quiet a/summary"), steps(pc(shown(1, "Newer", isAnnounced = false))))
        assertEquals(listOf("cancel a/1", "cancel a/summary"), steps(pc()))
    }

    @Test
    fun `an icon that arrives later changes the notification without a sound`() {
        steps(pc(shown(1)))
        assertEquals(listOf("quiet a/1"), steps(pc(shown(1)), icons = mapOf("a" to setOf(icon))))
    }

    @Test
    fun `while locked there is one without title and text, and later all come back without a sound`() {
        steps(pc(shown(1)))
        assertEquals(listOf("cancel a/1", "cancel a/summary", "quiet a/cover"), steps(pc(shown(1)), isCovered = true))
        assertEquals(listOf("quiet a/cover"), steps(pc(shown(1), shown(2, app = "Chat")), isCovered = true))
        val cover = plan.wanted(pc(shown(1), shown(2, app = "Chat"), shown(3)), PostingRules(isLocked = true), emptyMap()).single()
        assertEquals(Posting.Cover("a", "DESK", 3, listOf("Mail", "Chat")), cover)
        assertFalse(listOf("Mail", "Title", "Text").any { it in cover.toString() })
        assertEquals(listOf("cancel a/cover", "quiet a/1", "quiet a/2", "quiet a/summary"), steps(pc(shown(1), shown(2, app = "Chat"))))
    }

    @Test
    fun `one that was swiped away stays away until it changes`() {
        steps(pc(shown(1), shown(2)))
        plan.swiped("a/1")
        steps(pc(shown(1), shown(2)), isCovered = true)
        assertEquals(listOf("cancel a/cover", "quiet a/2", "quiet a/summary"), steps(pc(shown(1), shown(2))))
        assertEquals(listOf("loud a/1"), steps(pc(shown(1, "New"), shown(2))))
    }

    @Test
    fun `while posting is not allowed all go, and later nothing sounds or comes back a second time`() {
        steps(pc(shown(1), shown(2)))
        plan.swiped("a/1")
        assertEquals(listOf("cancel a/1", "cancel a/2", "cancel a/summary"), steps(pc(shown(1), shown(2)), mayPost = false))
        assertEquals(listOf("quiet a/2", "loud a/3", "quiet a/summary"), steps(pc(shown(1), shown(2), shown(3))))
        steps(pc(shown(1), shown(2), shown(3), shown(4)), isCovered = true, mayPost = false)
        assertEquals(listOf("quiet a/4", "quiet a/summary"), steps(pc(shown(1), shown(2), shown(3), shown(4))).takeLast(2))
    }

    @Test
    fun `the text stays off the lock screen for good while the user hides it`() {
        fun isSecret(rules: PostingRules) = plan.wanted(pc(shown(1)), rules, emptyMap()).filterIsInstance<Posting.Text>().single().isSecret
        assertEquals(true, isSecret(PostingRules()))
        assertEquals(false, isSecret(PostingRules(hidesText = false)))
        assertEquals(false, isSecret(PostingRules(hidesText = false, isLocked = true)))
    }

    @Test
    fun `at most the 20 newest are posted, and an older one makes no sound when it moves up`() {
        val all = (1..25).map { shown(it) }
        assertEquals((6..25).map { "loud a/$it" } + "quiet a/summary", steps(pc(*all.toTypedArray())))
        assertEquals(listOf("cancel a/25", "quiet a/5", "quiet a/summary"), steps(pc(*all.dropLast(1).toTypedArray())))
    }

    @Test
    fun `all go when the session ends`() {
        steps(pc(shown(1)))
        assertEquals(listOf("cancel a/1", "cancel a/summary"), steps(pc(shown(1), isCurrent = false)))
        assertEquals(emptyList<String>(), steps(pc(shown(1), isCurrent = false), isCovered = true))
    }
}

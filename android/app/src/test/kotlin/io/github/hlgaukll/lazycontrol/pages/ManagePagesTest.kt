package io.github.hlgaukll.lazycontrol.pages

import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.clip.NotSent
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardAnswer
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import io.github.hlgaukll.lazycontrol.link.ManageReason
import io.github.hlgaukll.lazycontrol.manage.NoticeKind
import io.github.hlgaukll.lazycontrol.manage.PcAction
import io.github.hlgaukll.lazycontrol.manage.PcNotice
import io.github.hlgaukll.lazycontrol.pages.clipboard.SendClipboardPhase
import io.github.hlgaukll.lazycontrol.pages.clipboard.SendClipboardState
import io.github.hlgaukll.lazycontrol.pages.home.missingRightOf
import io.github.hlgaukll.lazycontrol.pages.home.textOf
import io.github.hlgaukll.lazycontrol.pages.share.SharePhase
import io.github.hlgaukll.lazycontrol.pages.share.ShareState
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class ManagePagesTest {
    @Test
    fun `an old PC needs an update, another one its settings`() {
        fun text(version: Int, answer: ClipboardAnswer) = missingRightOf(PairedPc("a", "PC", session = PcSession(version, false, answer)))
        assertEquals(R.string.manage_pc_too_old, text(2, ClipboardAnswer.WAITING))
        assertEquals(R.string.manage_pc_too_old, text(4, ClipboardAnswer.MISSING))
        assertEquals(R.string.manage_not_allowed, text(4, ClipboardAnswer.REFUSES))
        assertEquals(R.string.manage_not_allowed, text(4, ClipboardAnswer.WAITING))
    }

    @Test
    fun `each end of a command has its text`() {
        assertEquals(R.string.manage_not_confirmed, textOf(PcNotice(PcAction.LOCK, NoticeKind.NOT_CONFIRMED)))
        assertEquals(R.string.manage_restarting, textOf(PcNotice(PcAction.RESTART, NoticeKind.ENDING)))
        assertEquals(R.string.manage_shutting_down, textOf(PcNotice(PcAction.SHUT_DOWN, NoticeKind.ENDING)))
        assertEquals(R.string.manage_stopped, textOf(PcNotice(PcAction.RESTART, NoticeKind.FAILED, ManageReason.STOPPED)))
        assertEquals(R.string.manage_busy, textOf(PcNotice(PcAction.RESTART, NoticeKind.REFUSED, ManageReason.BUSY)))
    }

    @Test
    fun `nothing written means not sent`() {
        assertEquals(SendClipboardState(SendClipboardPhase.NOT_SENT, NotSent.LOST), SendClipboardState.sentTo(emptyList()))
        assertEquals(SendClipboardPhase.SENT, SendClipboardState.sentTo(listOf("PC")).phase)
    }

    @Test
    fun `a shared text can be sent again unless it is too large`() {
        val text = ShareState(characters = 5)
        assertEquals(listOf(true, false, true), listOf(text.isText, text.isEmpty, text.canSend))
        assertEquals(true, text.copy(phase = SharePhase.REFUSED, reason = NotSent.PC_REFUSES).canSend)
        assertEquals(false, text.copy(phase = SharePhase.REFUSED, reason = NotSent.TEXT_TOO_LARGE).canSend)
        assertEquals(false, text.copy(phase = SharePhase.SENT).canSend)
        assertEquals(listOf(true, false), ShareState().let { listOf(it.isEmpty, it.canSend) })
        assertEquals(true, ShareState(count = 1).canSend)
    }
}

package io.github.hlgaukll.lazycontrol.pages.notices

import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.clip.FakePhoneLink
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.notices.InstalledApp
import io.github.hlgaukll.lazycontrol.notices.PostingApps
import io.github.hlgaukll.lazycontrol.notices.ViewerAnswer
import io.github.hlgaukll.lazycontrol.storage.Choices
import io.github.hlgaukll.lazycontrol.storage.ChoicesFile
import io.github.hlgaukll.lazycontrol.storage.NoticeChoices
import io.github.hlgaukll.lazycontrol.storage.SafeFile
import io.github.hlgaukll.lazycontrol.storage.Settings
import java.io.File
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir

class MirrorPagesTest {
    @TempDir
    lateinit var folder: File

    private val ready = MirrorState(isAccessGiven = true, hasCheckedApps = true)

    private fun pc(rights: MirrorRights = MirrorRights(getsNotices = true), version: Int? = 4, answer: ViewerAnswer = ViewerAnswer.TAKES) =
        PairedPc("a", "PC", session = version?.let { PcSession(it, false, notices = answer) }, mirror = rights)

    @Test
    fun `the page names the first thing that is missing`() {
        assertEquals(MirrorStatus.OFF, ready.statusOf(pc(MirrorRights(showsNotices = true))))
        assertEquals(MirrorStatus.NOT_SUPPORTED, MirrorState(isSupported = false).statusOf(pc()))
        assertEquals(MirrorStatus.NO_ACCESS, MirrorState(hasCheckedApps = true).statusOf(pc()))
        assertEquals(MirrorStatus.APPS_UNCHECKED, MirrorState(isAccessGiven = true).statusOf(pc()))
        assertEquals(MirrorStatus.OFFLINE, ready.statusOf(pc(version = null)))
        assertEquals(MirrorStatus.PC_TOO_OLD, ready.statusOf(pc(version = 3)))
        assertEquals(MirrorStatus.PC_TOO_OLD, ready.statusOf(pc(answer = ViewerAnswer.MISSING)))
        assertEquals(MirrorStatus.PC_REFUSES, ready.statusOf(pc(answer = ViewerAnswer.REFUSES)))
        assertEquals(MirrorStatus.READY, ready.statusOf(pc(MirrorRights(controlsPlayer = true), answer = ViewerAnswer.REFUSES)))
        assertEquals(MirrorStatus.READY, ready.statusOf(pc()))
    }

    @Test
    fun `replying ends with getting and cannot be on alone`() {
        val both = MirrorRights(getsNotices = true, repliesToNotices = true)
        assertEquals(both, MirrorRight.REPLIES.change(MirrorRights(getsNotices = true), true))
        assertEquals(MirrorRights(), MirrorRight.GETS.change(both, false))
        assertEquals(MirrorRights(getsNotices = true), MirrorRight.GETS.change(MirrorRights(), true))
        assertEquals(MirrorRights(), MirrorRight.REPLIES.change(MirrorRights(), true))
        assertEquals(both.copy(showsNotices = true, controlsPlayer = true), MirrorRight.PLAYER.change(MirrorRight.SHOWS.change(both, true), true))
    }

    @Test
    fun `the apps are sorted by name, and a hidden one that is gone stays in the list`() {
        val rows = AppRow.of(listOf(InstalledApp("z", "zebra"), InstalledApp("b", "Bank"), InstalledApp("m", "Mail")), mapOf("b" to "Bank", "x" to "Old"))
        assertEquals(listOf(AppRow("b", "Bank", false), AppRow("m", "Mail", true), AppRow("x", "Old", false), AppRow("z", "zebra", true)), rows)
    }

    @Test
    fun `the names of apps are in no text about an object`() {
        val app = InstalledApp("com.example.bank", "Bank")
        val notices = NoticeChoices(hiddenApps = mapOf(app.id to app.name))
        val rows = AppRow.of(listOf(app), notices.hiddenApps)
        for (it in listOf(app, notices, Choices(notices = notices), NoticesState(choices = notices), rows)) {
            assertFalse("bank" in it.toString().lowercase(), it.javaClass.simpleName)
        }
    }

    @Test
    fun `an app without an icon is listed once it has posted`() {
        val seen = PostingApps()
        seen.add("com.example.push")
        seen.add("com.example.push")
        seen.add("com.example.mail")
        assertEquals(setOf("com.example.push", "com.example.mail"), seen.ids)
    }

    @Test
    fun `confirming the apps gives the permission that was asked for`() = runBlocking {
        val scope = CoroutineScope(coroutineContext + Job())
        try {
            val link = FakePhoneLink()
            link.paired.value = listOf(pc(MirrorRights()))
            val messages = Messages()
            val preferences = Preferences(scope, Settings(ChoicesFile(SafeFile(File(folder, "settings.json")))), messages)
            val model = MirrorModel(scope, link, preferences, MutableStateFlow(false), true, { true }, messages)
            assertEquals(false, model.state.first { it.pcs.isNotEmpty() }.hasCheckedApps)
            model.confirmApps("a", MirrorRight.GETS)
            val state = withTimeout(5_000) { model.state.first { it.hasCheckedApps && it.pcs.single().mirror.getsNotices } }
            assertEquals(listOf(MirrorRights(getsNotices = true), true), listOf(state.pcs.single().mirror, state.isAccessGiven))
        } finally {
            scope.cancel()
        }
    }
}

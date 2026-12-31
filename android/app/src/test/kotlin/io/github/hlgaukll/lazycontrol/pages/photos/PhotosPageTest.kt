package io.github.hlgaukll.lazycontrol.pages.photos

import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.clip.FakePhoneLink
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.look.ContentAccess
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import io.github.hlgaukll.lazycontrol.look.PhotoAccess
import io.github.hlgaukll.lazycontrol.storage.ChoicesFile
import io.github.hlgaukll.lazycontrol.storage.SafeFile
import io.github.hlgaukll.lazycontrol.storage.Settings
import java.io.File
import java.io.IOException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.job
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir

class PhotosPageTest {
    @TempDir
    lateinit var folder: File

    private val allowed = ContentRights(seesPhotos = true)
    private val given = PhotosState(isBuilt = true, access = PhotoAccess.ALL, canShowNotice = true)

    private fun pc(rights: ContentRights = allowed, version: Int? = 4) =
        PairedPc("a", "PC", session = version?.let { PcSession(it, false) }, content = rights)

    @Test
    fun `the page names the first thing that is missing`() {
        assertEquals(PhotosStatus.OFF, given.statusOf(pc(ContentRights())))
        assertEquals(PhotosStatus.OFF, given.statusOf(pc(ContentRights(isStopped = true))))
        assertEquals(PhotosStatus.STOPPED, given.statusOf(pc(allowed.copy(isStopped = true))))
        assertEquals(PhotosStatus.STOPPED, given.copy(stopped = setOf("a")).statusOf(pc()))
        assertEquals(PhotosStatus.NO_ACCESS, given.copy(access = PhotoAccess.NONE, canShowNotice = false).statusOf(pc()))
        assertEquals(PhotosStatus.NO_NOTICE, given.copy(canShowNotice = false).statusOf(pc()))
        assertEquals(PhotosStatus.OFFLINE, given.statusOf(pc(version = null)))
        assertEquals(PhotosStatus.PC_TOO_OLD, given.statusOf(pc(version = 3)))
        assertEquals(PhotosStatus.NOT_BUILT, given.copy(isBuilt = false).statusOf(pc()))
        assertEquals(PhotosStatus.SOME, given.copy(access = PhotoAccess.SOME).statusOf(pc()))
        assertEquals(PhotosStatus.READY, given.statusOf(pc()))
    }

    private class Fixture(folder: File, scope: CoroutineScope, rights: ContentRights) {
        var access = ContentAccess(PhotoAccess.ALL, canShowNotice = true, isLocked = false, wasUnlocked = true)
        val messages = Messages()
        val link = FakePhoneLink().apply { paired.value = listOf(PairedPc("a", "PC", content = rights)) }
        private val content = PhoneContent(Clock { 0 }, hasPhotos = false, { access }) { }
        val preferences = Preferences(scope, Settings(ChoicesFile(SafeFile(File(folder, "settings.json")))), messages)
        val model = PhotosModel(scope, link, preferences, content, { access }, MutableStateFlow(false), messages)

        suspend fun shown(isWanted: (PhotosState) -> Boolean) = withTimeout(5_000) { model.state.first(isWanted) }

        suspend fun rights(wanted: ContentRights) = shown { it.pcs.singleOrNull()?.content == wanted }
    }

    private fun run(rights: ContentRights = ContentRights(), use: suspend Fixture.() -> Unit) = runBlocking {
        val scope = CoroutineScope(Dispatchers.Default + Job())
        try {
            Fixture(folder, scope, rights).use()
        } finally {
            scope.coroutineContext.job.cancelAndJoin()
        }
    }

    @Test
    fun `allowing sets what was chosen in the dialog, and files only when they were chosen`() = run {
        model.allow("a", whileLocked = false, getsFiles = false)
        assertEquals(false, rights(ContentRights(seesPhotos = true)).pcs.single().getsFiles)
        model.allow("a", whileLocked = true, getsFiles = true)
        rights(ContentRights(seesPhotos = true, whileLocked = true))
        shown { it.pcs.single().getsFiles }
        withTimeout(5_000) { preferences.choices.first { it.isFilesOn } }
    }

    @Test
    fun `allowing files too leaves the other direction as it is`() = run {
        link.paired.update { pcs -> pcs.map { it.copy(sendsFiles = true) } }
        link.allow("a", sendsFiles = false)
        model.allow("a", whileLocked = false, getsFiles = true)
        assertEquals(false, shown { state -> state.pcs.any { it.getsFiles } }.pcs.single().sendsFiles)
    }

    @Test
    fun `turning off also takes back what holds while the phone is locked`() = run(ContentRights(seesPhotos = true, whileLocked = true)) {
        model.setWhileLocked("a", false)
        rights(ContentRights(seesPhotos = true))
        model.setWhileLocked("a", true)
        rights(ContentRights(seesPhotos = true, whileLocked = true))
        model.forbid("a")
        rights(ContentRights())
        model.setWhileLocked("a", true)
        model.allow("a", whileLocked = false, getsFiles = false)
        rights(ContentRights(seesPhotos = true))
    }

    @Test
    fun `a stop is stored and holds until it is allowed again`() = run(ContentRights(seesPhotos = true)) {
        model.stop("a")
        assertEquals(setOf("a"), rights(ContentRights(seesPhotos = true, isStopped = true)).stopped)
        model.allowAgain("a")
        rights(ContentRights(seesPhotos = true))
        shown { it.stopped.isEmpty() }
    }

    @Test
    fun `allowing after a stop and turning off lifts the stop`() = run(ContentRights(seesPhotos = true)) {
        model.stop("a")
        model.forbid("a")
        assertEquals(setOf("a"), rights(ContentRights(isStopped = true)).stopped)
        model.allow("a", whileLocked = false, getsFiles = false)
        rights(ContentRights(seesPhotos = true))
        shown { it.stopped.isEmpty() }
    }

    @Test
    fun `a stop that cannot be stored still holds, and the user is told`() = run(ContentRights(seesPhotos = true)) {
        link.failure = IOException("full")
        model.stop("a")
        withTimeout(5_000) { messages.all.first() }
        assertEquals(PhotosStatus.STOPPED, shown { it.stopped.isNotEmpty() }.run { statusOf(pcs.single()) })
        model.allowAgain("a")
        withTimeout(5_000) { messages.all.first() }
        assertEquals(setOf("a"), model.state.value.stopped)
    }

    @Test
    fun `what Android allows is read again when the page asks`() = run {
        shown { it.access == PhotoAccess.ALL && it.canShowNotice }
        access = ContentAccess()
        model.check()
        shown { it.access == PhotoAccess.NONE && !it.canShowNotice }
    }
}

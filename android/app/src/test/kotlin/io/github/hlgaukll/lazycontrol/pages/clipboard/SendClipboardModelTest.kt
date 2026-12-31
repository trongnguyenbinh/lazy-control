package io.github.hlgaukll.lazycontrol.pages.clipboard

import io.github.hlgaukll.lazycontrol.clip.ClipReading
import io.github.hlgaukll.lazycontrol.clip.ClipSending
import io.github.hlgaukll.lazycontrol.clip.FakePhoneLink
import io.github.hlgaukll.lazycontrol.clip.NotSent
import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.control.ControlView
import io.github.hlgaukll.lazycontrol.control.Controller
import io.github.hlgaukll.lazycontrol.link.Clock
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import kotlinx.coroutines.yield
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(20)
class SendClipboardModelTest {
    private val link = FakePhoneLink()
    private val control = MutableStateFlow(ControlView())
    private val controlled = ControlView(Controller("a", "PC"))
    private val allowed = listOf(PairedPc("a", "PC", getsClipboard = true))
    private var reads = 0

    private fun with(sendingLink: FakePhoneLink = link, test: suspend (SendClipboardModel) -> Unit) = runBlocking {
        val scope = CoroutineScope(coroutineContext + Job())
        try {
            val sending = ClipSending(scope, sendingLink, SharedClipboard(Clock { 0 }) { _, _ -> })
            test(SendClipboardModel(sending, { read() }, control, scope))
        } finally {
            scope.cancel()
        }
    }

    private fun read(): ClipReading {
        reads++
        return ClipReading.Refused(NotSent.NOTHING)
    }

    private suspend fun settle() = repeat(20) { yield() }

    private suspend fun SendClipboardModel.ended() = withTimeout(5_000) { state.first { it.phase == SendClipboardPhase.NOT_SENT } }.reason

    @Test
    fun `it reads once, after the request and with the focus`() = with { model ->
        link.pcs.value = allowed
        model.windowFocused()
        settle()
        assertEquals(0, reads)
        model.request()
        settle()
        assertEquals(0, reads)
        assertEquals(SendClipboardPhase.WAITING, model.state.value.phase)
        model.windowFocused()
        assertEquals(NotSent.NOTHING, model.ended())
        model.windowFocused()
        settle()
        assertEquals(1, reads)
    }

    @Test
    fun `without a PC that may get it nothing is read`() = with { model ->
        link.pcs.value = listOf(PairedPc("a", "PC"))
        model.request()
        model.windowFocused()
        assertEquals(NotSent.NOT_ALLOWED, model.ended())
        assertEquals(0, reads)
    }

    @Test
    fun `control that is there already, or begins before the focus, reads nothing`() = with { model ->
        link.pcs.value = allowed
        model.request()
        control.value = controlled
        model.windowFocused()
        assertEquals(NotSent.CONTROLLED, model.ended())
        model.request()
        control.value = ControlView()
        model.windowFocused()
        settle()
        assertEquals(NotSent.CONTROLLED, model.state.value.reason)
        assertEquals(0, reads)
    }

    @Test
    fun `control that begins while the PCs load reads nothing`() {
        val late = FakePhoneLink(onLoaded = { control.value = controlled })
        with(late) { model ->
            model.request()
            model.windowFocused()
            settle()
            late.pcs.value = allowed
            assertEquals(NotSent.CONTROLLED, model.ended())
            settle()
            assertEquals(0, reads)
        }
    }
}

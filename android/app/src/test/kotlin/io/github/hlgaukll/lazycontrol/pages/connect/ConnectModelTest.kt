package io.github.hlgaukll.lazycontrol.pages.connect

import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.clip.FakePhoneLink
import io.github.hlgaukll.lazycontrol.connection.NearbyPc
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.storage.ChoicesFile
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
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout
import org.junit.jupiter.api.io.TempDir

@Timeout(20)
class ConnectModelTest {
    @TempDir
    lateinit var folder: File

    private val link = FakePhoneLink()
    private val hasNetwork = MutableStateFlow(true)
    private val addresses = MutableStateFlow(emptyList<String>())

    private fun with(test: suspend (ConnectModel) -> Unit) = runBlocking {
        val scope = CoroutineScope(coroutineContext + Job())
        try {
            val messages = Messages()
            val preferences = Preferences(scope, Settings(ChoicesFile(SafeFile(File(folder, "settings.json")))), messages)
            test(ConnectModel(scope, link, preferences, hasNetwork, addresses, messages))
        } finally {
            scope.cancel()
        }
    }

    private suspend fun ConnectModel.shown(isExpected: (ConnectState) -> Boolean) =
        withTimeout(5_000) { state.first { it.readiness != Readiness.STOPPED && isExpected(it) } }

    @Test
    fun `the cable is offered until a paired PC is heard`() = with { model ->
        link.paired.value = listOf(PairedPc("a", "PC"))
        assertEquals(true, model.shown { it.paired.size == 1 }.offersCable)
        link.nearby.value = listOf(NearbyPc("a", "PC"))
        val heard = model.shown { !it.offersCable }
        assertEquals(emptyList<NearbyPc>(), heard.nearby)
        link.nearby.value = emptyList()
        model.shown { it.offersCable }
    }

    @Test
    fun `the cable is not offered when another PC is heard`() = with { model ->
        link.nearby.value = listOf(NearbyPc("b", "Other"))
        assertEquals(false, model.shown { it.nearby.size == 1 }.offersCable)
    }

    @Test
    fun `two taps before the page is drawn again do not give back what the first one took`() = with { model ->
        link.paired.value = listOf(PairedPc("a", "PC", getsFiles = true, getsClipboard = true))
        model.allow("a", getsFiles = false)
        model.allow("a", sendsFiles = true)
        model.allowClipboard("a", getsClipboard = false)
        model.allowClipboard("a", sendsClipboard = true)
        val pc = model.shown { state -> state.paired.any { it.sendsClipboard } }.paired.single()
        assertEquals(PairedPc("a", "PC", sendsFiles = true, sendsClipboard = true), pc)
    }

    @Test
    fun `the page has the addresses over the cable`() = with { model ->
        addresses.value = listOf("192.168.42.129")
        assertEquals(listOf("192.168.42.129"), model.shown { it.tetherAddresses.isNotEmpty() }.tetherAddresses)
    }

    @Test
    fun `without a network the cable is offered`() = with { model ->
        hasNetwork.value = false
        assertEquals(true, model.shown { it.readiness == Readiness.NO_NETWORK }.offersCable)
    }
}

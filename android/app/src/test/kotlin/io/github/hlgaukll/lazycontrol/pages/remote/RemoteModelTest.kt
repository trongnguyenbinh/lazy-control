package io.github.hlgaukll.lazycontrol.pages.remote

import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.clip.FakePhoneLink
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.steering.KeyModifier
import io.github.hlgaukll.lazycontrol.steering.PcKey
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import io.github.hlgaukll.lazycontrol.storage.ChoicesFile
import io.github.hlgaukll.lazycontrol.storage.PadChoice
import io.github.hlgaukll.lazycontrol.storage.SafeFile
import io.github.hlgaukll.lazycontrol.storage.Settings
import java.io.File
import java.lang.reflect.Proxy
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir

class RemoteModelTest {
    @TempDir
    lateinit var folder: File
    private val scope = CoroutineScope(Dispatchers.Unconfined)
    private val clock = Clock { 5_000 }
    private val steered = SteeredPcs(clock, ControlledDevice({ }, clock))
    private val link = FakePhoneLink()
    private val preferences by lazy { Preferences(scope, Settings(ChoicesFile(SafeFile(File(folder, "settings.json")))), Messages(), Dispatchers.Unconfined) }
    private val model by lazy { RemoteModel(scope, link, steered, preferences, clock) }

    @AfterEach
    fun stop() = scope.cancel()

    private fun pair() {
        link.paired.value = listOf(PairedPc("a", "A", session = PcSession(4, false)), PairedPc("b", "B"))
    }

    @Test
    fun `the page is open only while it is shown and its window has the focus`() {
        pair()
        assertFalse(model.state.value.isOpen)
        model.setShown(true)
        assertFalse(model.state.value.isOpen)
        model.setFocused(true)
        assertTrue(model.state.value.isOpen)
        model.setFocused(false)
        assertFalse(model.state.value.isOpen)
        model.setFocused(true)
        model.setShown(false)
        assertFalse(model.state.value.isOpen)
    }

    @Test
    fun `leaving keeps a word that cannot go out, and forgets a password`() {
        model.setTab(RemoteTab.KEYBOARD)
        model.typed("abc", 0)
        assertEquals("abc", steered.fieldText)
        model.setTab(RemoteTab.KEYBOARD)
        assertEquals("abc", steered.fieldText)
        model.setPassword(true)
        assertEquals("", steered.fieldText)
        model.typed("secret", 0)
        model.setTab(RemoteTab.TOUCHPAD)
        assertEquals("abc", steered.fieldText)
        assertFalse(model.state.value.isPassword)
        model.setTab(RemoteTab.KEYBOARD)
        model.typed("abc", 0)
        model.close()
        assertEquals("abc", steered.fieldText)
        model.setPassword(true)
        model.typed("secret", 0)
        model.close()
        assertEquals("abc", steered.fieldText)
    }

    @Test
    fun `turning the password off empties the field`() {
        model.setPassword(true)
        model.typed("secret", 6)
        model.setPassword(false)
        assertEquals("", steered.fieldText)
        assertFalse("secret" in model.state.value.toString())
    }

    @Test
    fun `speed and direction belong to the chosen PC and go with it`() {
        val seen = mutableListOf<RemoteState>()
        scope.launch { model.state.collect { seen += it } }
        pair()
        model.choose("b")
        model.setSpeed(200)
        model.setReversed(true)
        assertEquals(PadChoice(200, true), model.state.value.pad)
        model.choose("a")
        assertEquals(PadChoice(100, false), model.state.value.pad)
        assertTrue(seen.none { it.chosen?.id == "a" && it.pad != PadChoice(100, false) })
        link.pcs.value = listOf(PairedPc("a", "A"))
        assertTrue(preferences.choices.value.pads.isEmpty())
    }

    private fun computer(id: String): Any = Proxy.newProxyInstance(
        javaClass.classLoader, arrayOf(Class.forName("io.github.hlgaukll.lazycontrol.steering.SteeredPeer"))
    ) { peer, method, arguments ->
        when (method.name) {
            "getId" -> id
            "equals" -> peer === arguments[0]
            "hashCode" -> id.hashCode()
            else -> null
        }
    }

    private fun call(name: String, vararg values: Any) {
        SteeredPcs::class.java.declaredMethods.single { it.name.substringBefore('$') == name && "lambda" !in it.name }.invoke(steered, *values)
    }

    private fun ready(pc: Any) =
        call("received", pc, Message(MessageType.CONTROL_STATE, """{"state":"ready","typing":true}""".encodeToByteArray()))

    private fun show() {
        pair()
        model.setShown(true)
        model.setFocused(true)
    }

    @Test
    fun `every Enter turns the password off`() {
        show()
        val pc = computer("a")
        call("connected", pc)
        ready(pc)
        val ways = listOf<() -> Unit>({ steered.press(PcKey.ENTER) }, model::enter, { model.typed("\n", 1) })
        for (press in ways) {
            model.setTab(RemoteTab.KEYBOARD)
            model.setPassword(true)
            press()
            assertFalse(model.state.value.isPassword)
        }
    }

    @Test
    fun `Enter without a PC that takes text leaves the password on`() {
        show()
        model.setPassword(true)
        model.typed("secret", 6)
        model.enter()
        assertTrue(model.state.value.isPassword)
        assertEquals("secret", steered.fieldText)
    }

    @Test
    fun `a PC that got input stays chosen when another one becomes ready`() {
        show()
        model.setTab(RemoteTab.KEYBOARD)
        assertEquals("a", model.state.value.chosen?.id)
        model.typed("one", 0)
        val other = computer("b")
        call("connected", other)
        ready(other)
        assertEquals("a", model.state.value.chosen?.id)
        model.choose("b")
        assertEquals("b", model.state.value.chosen?.id)
        assertEquals("one", steered.fieldText)
    }

    @Test
    fun `text does not follow to another PC when its PC is removed, nor a password to one that is chosen`() {
        show()
        model.setTab(RemoteTab.KEYBOARD)
        model.typed("one", 0)
        link.paired.value = listOf(PairedPc("b", "B"))
        assertEquals("b", model.state.value.chosen?.id)
        assertEquals("", steered.fieldText)
        pair()
        model.setPassword(true)
        model.typed("secret", 6)
        model.choose("b")
        assertEquals("", steered.fieldText)
        assertFalse(model.state.value.isPassword)
    }

    @Test
    fun `another tab releases the latches`() {
        show()
        val pc = computer("a")
        call("connected", pc)
        ready(pc)
        model.setTab(RemoteTab.KEYBOARD)
        steered.latch(KeyModifier.CTRL)
        assertEquals(1, model.state.value.view.latches.size)
        model.setTab(RemoteTab.PRESENTATION)
        assertTrue(model.state.value.view.latches.isEmpty())
    }

    @Test
    fun `leaving with the password on does not send the word that was put aside`() {
        show()
        model.setTab(RemoteTab.KEYBOARD)
        model.typed("abc", 0)
        model.setPassword(true)
        val pc = computer("a")
        call("connected", pc)
        ready(pc)
        model.typed("secret", 6)
        call("received", pc, Message(MessageType.ENTER_REPLY, byteArrayOf(1)))
        assertEquals("a", model.state.value.view.controlledId)
        model.setTab(RemoteTab.TOUCHPAD)
        assertEquals("abc", steered.fieldText)
    }
}

package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.control.Screen
import io.github.hlgaukll.lazycontrol.steering.MouseButton
import io.github.hlgaukll.lazycontrol.steering.PcKey
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import io.github.hlgaukll.lazycontrol.steering.SteeringAnswer
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(60)
class LinkSteeringTest {
    private val clock = Clock { System.nanoTime() / 1_000_000 }
    private val device = ControlledDevice({ }, clock)
    private val steered = SteeredPcs(clock, device)
    private val pc = TestIdentities.higher
    private val peers = mutableListOf<FakePeer>()
    private var phone: TestLink? = null

    @AfterEach
    fun stop() = runBlocking {
        peers.forEach { it.close() }
        phone?.stop() ?: Unit
    }

    private suspend fun connect(version: Int = 4, controls: Boolean = false): Connection {
        val link = TestLink(TestIdentities.lower, known = listOf(KnownPc(pc.id, "Desk", controls = controls)), controlled = device, clock = clock, steered = steered)
        phone = link
        link.start()
        val control = FakePeer(pc, version).also { peers += it }.openSession(link.address().port)
        link.connectedTo(pc)
        steered.aim(pc.id)
        return control
    }

    private suspend fun Connection.ready() {
        send(Message(MessageType.CONTROL_STATE, """{"state":"ready","typing":true}""".encodeToByteArray()))
        steered.view.until { it.answers[pc.id] == SteeringAnswer.READY }
    }

    private suspend fun Connection.inputs(count: Int): List<Message> {
        val inputs = mutableListOf<Message>()
        while (inputs.size < count) read(MessageType.entries.toSet()).takeIf { it.type in inputTypes }?.let { inputs += it }
        return inputs
    }

    @Test
    fun `the phone enters, moves, writes in order and leaves`() = runBlocking<Unit> {
        val control = connect()
        control.ready()
        steered.click(MouseButton.LEFT)
        steered.typed("one ", 4)
        steered.tap(PcKey.TAB)
        assertEquals("""{"fraction":0}""", control.next(MessageType.ENTER).content.decodeToString())
        control.send(Message(MessageType.ENTER_REPLY, Flag.write(true)))
        val types = control.inputs(5).map { it.type }
        assertEquals(listOf(MessageType.REPORT, MessageType.REPORT, MessageType.WRITE, MessageType.REPORT, MessageType.REPORT), types)
        assertEquals(pc.id, steered.view.value.controlledId)
        steered.aim(null)
        assertEquals(MessageType.LEAVE, control.inputs(1).single().type)
    }

    @Test
    fun `from the entry on the times are short, and silence ends the session and forgets what was held`() = runBlocking<Unit> {
        val control = connect()
        control.ready()
        val entered = clock.milliseconds()
        steered.press(PcKey.LEFT)
        control.next(MessageType.ENTER)
        control.next(MessageType.ALIVE)
        assertTrue(clock.milliseconds() - entered < 500)
        control.send(Message(MessageType.ENTER_REPLY, Flag.write(true)))
        val heard = control.collect(5_000)
        assertTrue(clock.milliseconds() - entered in 900..1_800)
        assertTrue(heard.count { it == MessageType.ALIVE } in 2..5, "$heard")
        eventually { steered.view.value.controlledId == null }
        assertTrue(steered.view.value.answers.isEmpty())
    }

    @Test
    fun `after leaving the times are long again`() = runBlocking<Unit> {
        val control = connect()
        control.ready()
        steered.movePointer(1, 0)
        control.next(MessageType.ENTER)
        control.send(Message(MessageType.ENTER_REPLY, Flag.write(true)))
        steered.view.until { it.controlledId != null }
        steered.aim(null)
        control.next(MessageType.LEAVE)
        delay(1_500)
        assertEquals(1, phone?.link?.connected?.value?.size)
    }

    @Test
    fun `closing the link leaves the computer`() = runBlocking<Unit> {
        val control = connect()
        control.ready()
        steered.press(MouseButton.LEFT)
        control.next(MessageType.ENTER)
        control.send(Message(MessageType.ENTER_REPLY, Flag.write(true)))
        control.next(MessageType.REPORT)
        phone?.stop()
        assertTrue(MessageType.LEAVE in control.collect(2_000))
    }

    @Test
    fun `an entry of the computer that crosses the own one is accepted and the late reply changes nothing`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val control = connect(controls = true)
        control.ready()
        steered.movePointer(1, 0)
        control.next(MessageType.ENTER)
        control.send(Message(MessageType.ENTER, """{"fraction":0}""".encodeToByteArray()))
        assertArrayEquals(byteArrayOf(1), control.next(MessageType.ENTER_REPLY).content)
        control.send(Message(MessageType.ENTER_REPLY, Flag.write(false)))
        delay(300)
        assertEquals("Desk", device.view.value.controller?.name)
        assertEquals(null, steered.view.value.controlledId)
        assertFalse(MessageType.LEAVE in control.collect(300))
    }

    @Test
    fun `an older computer gets nothing`() = runBlocking<Unit> {
        val control = connect(version = 3)
        control.send(Message(MessageType.CONTROL_STATE, """{"state":"ready","typing":true}""".encodeToByteArray()))
        delay(200)
        steered.movePointer(1, 0)
        steered.typed("a ", 2)
        assertTrue(control.collect(500).none { it in inputTypes })
        assertTrue(steered.view.value.answers.isEmpty())
    }

    private companion object {
        val inputTypes = setOf(MessageType.ENTER, MessageType.LEAVE, MessageType.REPORT, MessageType.WRITE)
    }
}

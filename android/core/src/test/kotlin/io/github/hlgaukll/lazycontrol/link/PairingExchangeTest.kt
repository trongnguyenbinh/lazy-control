package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.text
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

class PairingExchangeTest {
    private val sample = ProtocolSamples.pairing.single()
    private val idA = sample.text("fingerprintA")
    private val idB = sample.text("fingerprintB")
    private val numberA = sample.text("numberA").hexToByteArray()
    private val numberB = sample.text("numberB").hexToByteArray()
    private val hashB = Message(MessageType.PAIR_HASH, sample.text("hashB").hexToByteArray())
    private val confirm = Message(MessageType.PAIR_CONFIRM)

    @Test
    fun `both sides show the digits of the sample and complete`() {
        val a = PairingExchange(idA, idB, numberA)
        val b = PairingExchange(idB, idA, numberB)
        val hashOfA = a.start()
        val hashOfB = b.start()
        assertArrayEquals(sample.text("hashA").hexToByteArray(), hashOfA.content)
        assertArrayEquals(sample.text("hashB").hexToByteArray(), hashOfB.content)
        val numberOfA = a.receive(hashOfB)!!
        val numberOfB = b.receive(hashOfA)!!
        assertEquals(MessageType.PAIR_NUMBER, numberOfA.type)
        assertArrayEquals(numberA, numberOfA.content)
        assertNull(a.digits)
        assertNull(a.receive(numberOfB))
        assertNull(b.receive(numberOfA))
        assertEquals("009073", a.digits)
        assertEquals("009073", b.digits)
        assertNull(b.receive(a.confirm()))
        assertFalse(a.isComplete)
        assertFalse(b.isComplete)
        assertNull(a.receive(b.confirm()))
        assertTrue(a.isComplete)
        assertTrue(b.isComplete)
    }

    @Test
    fun `it counts from the hash of the other side on`() {
        val exchange = started()
        assertFalse(exchange.hasPeerHash)
        exchange.receive(hashB)
        assertTrue(exchange.hasPeerHash)
    }

    @Test
    fun `a number that does not match its hash is refused`() {
        val exchange = started()
        exchange.receive(hashB)
        assertThrows<InvalidContentException> { exchange.receive(Message(MessageType.PAIR_NUMBER, numberA)) }
        assertNull(exchange.digits)
    }

    @Test
    fun `an equal hash is refused and gets no number`() {
        val exchange = PairingExchange(idA, idB, numberA)
        val own = exchange.start()
        assertThrows<InvalidContentException> { exchange.receive(own) }
        assertTrue(exchange.hasPeerHash)
    }

    @Test
    fun `a wrong order is refused`() {
        val number = Message(MessageType.PAIR_NUMBER, numberB)
        assertThrows<InvalidContentException> { started().receive(number) }
        assertThrows<InvalidContentException> { started().receive(confirm) }
        assertThrows<InvalidContentException> { started(hashB).receive(hashB) }
        assertThrows<InvalidContentException> { started(hashB).receive(confirm) }
        assertThrows<InvalidContentException> { started(hashB, number).receive(number) }
        assertThrows<InvalidContentException> { started(hashB, number, confirm).receive(confirm) }
        assertThrows<InvalidContentException> { started(hashB, number).receive(Message(MessageType.ALIVE)) }
    }

    @Test
    fun `an exchange that failed stays failed`() {
        val exchange = started(hashB)
        assertThrows<InvalidContentException> { exchange.receive(confirm) }
        assertThrows<InvalidContentException> { exchange.receive(Message(MessageType.PAIR_NUMBER, numberB)) }
        assertThrows<IllegalStateException> { exchange.confirm() }
    }

    @Test
    fun `the user confirms once and only digits that are shown`() {
        assertThrows<IllegalStateException> { started(hashB).confirm() }
        val exchange = started(hashB, Message(MessageType.PAIR_NUMBER, numberB))
        exchange.confirm()
        assertThrows<IllegalStateException> { exchange.confirm() }
    }

    @Test
    fun `nothing is taken before the own hash was sent`() {
        assertThrows<IllegalStateException> { PairingExchange(idA, idB, numberA).receive(hashB) }
        assertThrows<IllegalStateException> { started().start() }
    }

    @Test
    fun `a device does not pair with itself and draws its own number`() {
        assertThrows<InvalidContentException> { PairingExchange(idA, idA) }
        val hashes = List(2) { PairingExchange(idA, idB).start().content.toHexString() }
        assertEquals(2, hashes.toSet().size)
    }

    private fun started(vararg messages: Message) = PairingExchange(idA, idB, numberA).apply {
        start()
        messages.forEach { receive(it) }
    }
}

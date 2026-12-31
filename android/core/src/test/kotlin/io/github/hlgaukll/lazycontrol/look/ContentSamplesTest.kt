package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.link.DeviceKind
import io.github.hlgaukll.lazycontrol.link.Hello
import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.Purpose
import io.github.hlgaukll.lazycontrol.text
import java.io.ByteArrayInputStream
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.boolean
import kotlinx.serialization.json.int
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.DynamicTest
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory
import org.junit.jupiter.api.assertThrows

class ContentSamplesTest {
    private val fromPc = setOf(1, 61, 62, 65, 66, 69)

    private fun read(sample: JsonObject): Message {
        val bytes = sample.text("message").hexToByteArray()
        val allowed = when (bytes[4].toInt()) {
            1 -> setOf(MessageType.HELLO)
            60, 61 -> MessageType.on(Purpose.SESSION)
            else -> PhoneContent.asked
        }
        return Message.read(ByteArrayInputStream(bytes), allowed)
    }

    private fun sample(name: String) = ProtocolSamples.contentMessages.single { it.text("name") == name }

    @TestFactory
    fun `valid samples are read, and what only a phone sends is refused on the connection of the look`(): List<DynamicTest> {
        assertEquals(87, ProtocolSamples.contentMessages.size)
        return ProtocolSamples.contentMessages.map { sample ->
            dynamicTest(sample.text("name")) {
                val type = sample.text("type").toInt()
                if (type in fromPc || type == 60) {
                    val message = read(sample)
                    assertEquals(type, message.type.number)
                    assertArrayEquals(sample.text("content").hexToByteArray(), message.content)
                    assertArrayEquals(sample.text("message").hexToByteArray(), message.write())
                } else {
                    assertThrows<InvalidContentException> { read(sample) }
                }
            }
        }
    }

    @TestFactory
    fun `invalid samples are refused`(): List<DynamicTest> {
        assertEquals(105, ProtocolSamples.contentInvalid.size)
        return ProtocolSamples.contentInvalid.map { sample ->
            dynamicTest(sample.text("name")) { assertThrows<InvalidContentException> { read(sample) } }
        }
    }

    @Test
    fun `the phone writes the bytes of the samples`() {
        fun check(name: String, message: Message) = assertArrayEquals(sample(name).text("message").hexToByteArray(), message.write(), name)
        val states = listOf(AreaState.OFF to "off", AreaState.NONE to "none", AreaState.MISSING to "missing", AreaState.LOCKED to "locked")
        for ((state, name) in states) check("contentState $name", ContentState.of(state))
        check("contentState ready without get", ContentState.of(AreaState.READY))
        for (reason in FailReason.entries) check("contentFailed with reason ${reason.ordinal + 1}", ContentFailed.of(9, reason))
        check("contentDone refused, unavailable", ContentDone.unavailable(12))
        val hello = Hello(4, "Phone", Purpose.CONTENT, "00112233445566778899aabbccddeeff", DeviceKind.PHONE, 2_147_483_647)
        check("hello for content from a phone", Message(MessageType.HELLO, hello.write()))
    }

    @Test
    fun `a hello has the number of the look only for content`() {
        assertEquals(1, Hello.read(read(sample("hello for content")).content).look)
        val session = """{"version":4,"name":"a","purpose":"session","session":"00112233445566778899aabbccddeeff","look":"x"}"""
        assertNull(Hello.read(session.encodeToByteArray()).look)
        assertThrows<IllegalArgumentException> { Hello(4, "a", Purpose.CONTENT, "00112233445566778899aabbccddeeff", DeviceKind.PC) }
        assertThrows<IllegalArgumentException> { Hello(4, "a", Purpose.SESSION, "00112233445566778899aabbccddeeff", DeviceKind.PC, 1) }
    }

    @Test
    fun `a request has its number, its kind and the area that is known`() {
        fun request(name: String) = ContentRequest.read(read(sample(name)))
        assertEquals(ContentRequest(1, RequestKind.LIST, ContentArea.ALBUMS), request("contentAsk albums"))
        assertEquals(ContentRequest(2, RequestKind.LIST, ContentArea.PHOTOS), request("contentAsk photos"))
        assertEquals(ContentRequest(5, RequestKind.LIST), request("contentAsk an area that is not known, answered with reason 1"))
        assertEquals(ContentRequest(10, RequestKind.SMALL_PICTURE), request("pictureAsk small"))
        assertEquals(ContentRequest(11, RequestKind.LARGE_PICTURE), request("pictureAsk large"))
        assertEquals(ContentRequest(12, RequestKind.SMALL_PICTURE), request("pictureAsk with a size that is not known, answered with reason 3"))
        assertEquals(ContentRequest(12, RequestKind.ACTION), request("contentAct get"))
    }

    @TestFactory
    fun `the count of open requests`(): List<DynamicTest> {
        assertEquals(19, ProtocolSamples.contentLimits.size)
        val kinds = mapOf(
            "list" to RequestKind.LIST, "small" to RequestKind.SMALL_PICTURE, "large" to RequestKind.LARGE_PICTURE, "act" to RequestKind.ACTION
        )
        return ProtocolSamples.contentLimits.map { sample ->
            dynamicTest(sample.text("name")) {
                val requests = OpenRequests()
                for (step in sample.getValue("steps").jsonArray.map { it.jsonObject }) {
                    val (name, value) = step.entries.single { it.key != "closes" }
                    val number = value.jsonPrimitive.int
                    val action: () -> Unit = {
                        when (name) {
                            "cancel" -> requests.cancel(number)
                            "answer" -> requests.end(number)
                            else -> requests.begin(ContentRequest(number, kinds.getValue(name)))
                        }
                    }
                    if ("closes" in step) assertThrows<InvalidContentException> { action() } else action()
                }
            }
        }
    }

    @TestFactory
    fun `the order of the numbers of a look`(): List<DynamicTest> {
        assertEquals(10, ProtocolSamples.contentLookOrder.size)
        return ProtocolSamples.contentLookOrder.map { sample ->
            dynamicTest(sample.text("name")) {
                val values = sample.getValue("values").jsonArray.map { it.jsonPrimitive.int }
                val before = values.dropLast(1).fold(LookMoment()) { moment, value -> moment.turned(value) }
                if (sample.getValue("closes").jsonPrimitive.boolean) {
                    assertThrows<InvalidContentException> { before.turned(values.last()) }
                } else {
                    assertEquals(listOf(values.last(), values.max()), before.turned(values.last()).run { listOf(on, highest) })
                }
            }
        }
    }

    @TestFactory
    fun `a connection for a look is taken, waits or is refused`(): List<DynamicTest> {
        assertEquals(12, ProtocolSamples.contentLooks.size)
        val effects = mapOf("takes" to LookEffect.TAKES, "waits" to LookEffect.WAITS, "refuses" to LookEffect.REFUSES)
        val here = ProtocolSamples.contentLooks.filter { it.text("side") == "phone" }
        assertEquals(7, here.size)
        return here.map { sample ->
            dynamicTest(sample.text("name")) {
                val moment = LookMoment(sample.text("on").toInt(), sample.text("highest").toInt()).opened(sample.text("open").toBoolean())
                assertEquals(effects[sample.text("effect")], moment.effectOf(sample.text("look").toInt()))
            }
        }
    }
}

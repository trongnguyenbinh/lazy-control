package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.manage.Battery
import io.github.hlgaukll.lazycontrol.text
import java.io.ByteArrayInputStream
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.DynamicTest
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory
import org.junit.jupiter.api.assertThrows

class PhoneSamplesTest {
    private val anyType = MessageType.entries.toSet()

    @TestFactory
    fun `valid samples of a phone are read and written back`(): List<DynamicTest> {
        assertEquals(11, ProtocolSamples.phoneMessages.size)
        return ProtocolSamples.phoneMessages.map { sample ->
            dynamicTest(sample.text("name")) {
                val bytes = sample.text("message").hexToByteArray()
                val message = Message.read(ByteArrayInputStream(bytes), anyType)
                assertEquals(sample.text("type").toInt(), message.type.number)
                assertArrayEquals(sample.text("content").hexToByteArray(), message.content)
                assertArrayEquals(bytes, message.write())
            }
        }
    }

    @TestFactory
    fun `invalid samples of a phone are refused`(): List<DynamicTest> {
        assertEquals(3, ProtocolSamples.phoneInvalid.size)
        return ProtocolSamples.phoneInvalid.map { sample ->
            dynamicTest(sample.text("name")) {
                assertThrows<InvalidContentException> { Message.read(ByteArrayInputStream(sample.text("message").hexToByteArray()), anyType) }
            }
        }
    }

    @Test
    fun `the phone writes the bytes of the samples`() {
        fun check(name: String, type: MessageType, content: ByteArray) =
            assertArrayEquals(ProtocolSamples.message(name), Message(type, content).write(), name)
        check("clipboardOn on", MessageType.CLIPBOARD_ON, Flag.write(true))
        check("clipboardOn off", MessageType.CLIPBOARD_ON, Flag.write(false))
        check("manageState of a phone", MessageType.MANAGE_STATE, ManageState.ofPhone(Battery(64, false), false))
        check("manageState of a phone without battery, ringing", MessageType.MANAGE_STATE, ManageState.ofPhone(null, true))
        check("manage ring", MessageType.MANAGE, ManageCommand(1, "ring").write())
        check("manage restart", MessageType.MANAGE, ManageCommand(3, "restart").write())
        check("manage cancel", MessageType.MANAGE, ManageCommand(4, "cancel").write())
        val refused = ManageReply(1, ManageResult.REFUSED, ManageReason.UNAVAILABLE)
        check("manageReply refused, unavailable", MessageType.MANAGE_REPLY, refused.write())
    }

    @Test
    fun `the state of a computer is read`() {
        val whole = """{"allowed":true,"battery":82,"charging":true,"volume":45,"muted":false,"canSleep":true,"locked":true,"ringing":false,"countdown":"shutDown","wake":["001122334455"]}"""
        assertEquals(
            PcState(Battery(82, true), PcSound(45, false), canSleep = true, isLocked = true, isRinging = false, countdown = PcCountdown.SHUT_DOWN),
            ManageState.read(whole.encodeToByteArray())
        )
        val small = """{"allowed":true,"canSleep":false,"locked":false,"ringing":true,"wake":[]}"""
        assertEquals(PcState(null, null, canSleep = false, isLocked = false, isRinging = true, countdown = null), ManageState.read(small.encodeToByteArray()))
        assertNull(ManageState.read("""{"allowed":false}""".encodeToByteArray()))
    }

    @Test
    fun `a volume is written with its value`() {
        assertEquals("""{"request":7,"action":"volume","value":30}""", ManageCommand(7, "volume", 30).write().decodeToString())
        assertThrows<IllegalArgumentException> { ManageCommand(7, "volume") }
        assertThrows<IllegalArgumentException> { ManageCommand(7, "lock", 3) }
        assertThrows<IllegalArgumentException> { ManageCommand(0, "lock") }
    }
}

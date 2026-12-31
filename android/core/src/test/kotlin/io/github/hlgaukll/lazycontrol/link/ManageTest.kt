package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

class ManageTest {
    @Test
    fun `a phone may not be managed`() {
        assertArrayEquals(ProtocolSamples.message("manageState, not allowed"), Message(MessageType.MANAGE_STATE, ManageState.NOT_ALLOWED).write())
    }

    @Test
    fun `a command is refused with its number`() {
        val command = ManageCommand.read("""{"request":3,"action":"dance"}""".encodeToByteArray())
        assertEquals(ManageCommand(3, "dance"), command)
        assertArrayEquals(ProtocolSamples.message("manageReply refused"), Message(MessageType.MANAGE_REPLY, command.refused().write()).write())
    }

    @Test
    fun `a value belongs to volume`() {
        assertEquals(30, ManageCommand.read("""{"request":1,"action":"volume","value":30}""".encodeToByteArray()).value)
        assertThrows<InvalidContentException> { ManageCommand.read("""{"request":1,"action":"volume","value":-1}""".encodeToByteArray()) }
    }

    @Test
    fun `a reply has a reason only without effect`() {
        assertEquals(ManageReply(4, ManageResult.FAILED, ManageReason.STOPPED), reply("""{"request":4,"result":"failed","reason":"stopped"}"""))
        assertThrows<InvalidContentException> { reply("""{"request":4,"result":"accepted","reason":"busy"}""") }
        assertThrows<InvalidContentException> { reply("""{"request":4,"result":"failed","reason":"other"}""") }
        assertThrows<InvalidContentException> { reply("""{"request":4,"result":3,"reason":"busy"}""") }
    }

    @Test
    fun `parts of a state come together`() {
        val rest = """"canSleep":true,"locked":false,"ringing":false,"wake":[]"""
        ManageState.check("""{"allowed":true,$rest}""".encodeToByteArray())
        listOf(
            """{"allowed":false,"battery":3}""", """{"allowed":false,"wake":[]}""", """{"allowed":"true",$rest}""",
            """{"allowed":true,"battery":3,$rest}""", """{"allowed":true,"charging":true,$rest}""",
            """{"allowed":true,"volume":3,$rest}""", """{"allowed":true,"muted":true,$rest}""",
            """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[1]}"""
        ).forEach { assertThrows<InvalidContentException>(it) { ManageState.check(it.encodeToByteArray()) } }
    }

    private fun reply(text: String) = ManageReply.read(text.encodeToByteArray())
}

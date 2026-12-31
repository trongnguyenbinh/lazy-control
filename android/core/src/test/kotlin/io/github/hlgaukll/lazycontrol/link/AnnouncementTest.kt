package io.github.hlgaukll.lazycontrol.link

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class AnnouncementTest {
    private val id = "a7937b64b8caa58f03721bb6bacf5c78cb235febe0e70b1b84cd99541461a08e"

    @Test
    fun `it is written with all fields`() {
        assertEquals(
            """{"app":"lazy-control","version":4,"id":"$id","name":"Phone","port":48610,"kind":"phone"}""",
            Announcement(4, id, "Phone", 48610, DeviceKind.PHONE).write().decodeToString()
        )
    }

    @Test
    fun `one of an older computer is read`() {
        assertEquals(
            Announcement(1, id, "Desk", 50000, DeviceKind.PC),
            read("""{"app":"lazy-control","version":1,"id":"$id","name":"De\u0007sk","port":50000}""")
        )
    }

    @Test
    fun `the longest name fits`() {
        listOf("\u1EC7", "\"", "\\", "\u2028").forEach {
            val written = Announcement(4, id, it.repeat(100), 65535, DeviceKind.PHONE).write()
            assertTrue(written.size <= 512)
            assertEquals(it.repeat(64), Announcement.read(written)?.name)
        }
    }

    @Test
    fun `others are ignored`() {
        listOf(
            """{"app":"other","version":4,"id":"$id","name":"a","port":1}""",
            """{"app":"lazy-control","version":0,"id":"$id","name":"a","port":1}""",
            """{"app":"lazy-control","version":4,"id":"${id.uppercase()}","name":"a","port":1}""",
            """{"app":"lazy-control","version":4,"id":"${id.drop(1)}","name":"a","port":1}""",
            """{"app":"lazy-control","version":4,"id":"$id","name":"a","port":0}""",
            """{"app":"lazy-control","version":4,"id":"$id","name":"a","port":65536}""",
            """{"app":"lazy-control","version":4,"id":"$id","port":1}""",
            """{"app":"lazy-control","version":4,"id":"$id","name":"a","port":1,"x":"${"y".repeat(400)}"}""",
            "", "x"
        ).forEach { assertNull(read(it), it) }
    }

    private fun read(text: String) = Announcement.read(text.encodeToByteArray())
}

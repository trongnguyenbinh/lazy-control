package io.github.hlgaukll.lazycontrol.pictures

import io.github.hlgaukll.lazycontrol.link.FakeMirrorPeer
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.TestClock
import java.nio.ByteBuffer
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test

class PicturesTest {
    private val clock = TestClock()
    private val held = HeldPictures(clock)
    private val peer = FakeMirrorPeer(clock = clock)

    private fun picture(number: Int, side: Int = 1): SmallPicture? {
        val header = ByteBuffer.allocate(28).put("89504e470d0a1a0a0000000d49484452".hexToByteArray())
        return SmallPicture.of(header.putInt(side).putInt(side).putInt(number).array())
    }

    private fun asked() = peer.posted.count { it.type == MessageType.IMAGE_ASK }

    private fun want(numbers: IntRange) = numbers.forEach { held.want("desk", picture(it)!!.name) }

    @Test
    fun `a picture has at most 128 pixels on each side`() {
        assertNotNull(picture(1, 128))
        assertNull(picture(1, 129))
        assertNull(picture(1, 0))
        assertNull(picture(1, -1))
    }

    @Test
    fun `at most 10 questions are open, and one without an answer fails after 10 s`() {
        held.connected(peer)
        want(1..12)
        want(1..12)
        assertEquals(10, asked())
        held.received(peer, picture(1)!!)
        assertEquals(11, asked())
        assertEquals(setOf(picture(1)!!.name), held.view.value.getValue("desk").keys)
        want(1..1)
        clock.now += 10_000
        held.refresh()
        assertEquals(12, asked())
        want(2..2)
        assertEquals(13, asked())
    }

    @Test
    fun `a picture that was not asked for is ignored`() {
        held.received(peer, picture(1)!!)
        held.connected(peer)
        held.received(peer, picture(1)!!)
        assertEquals(emptyMap<String, Any>(), held.view.value)
    }

    @Test
    fun `64 are held, the one not used for the longest time goes, and all go with the permission`() {
        held.connected(peer)
        for (number in 1..64) {
            want(number..number)
            held.received(peer, picture(number)!!)
        }
        want(1..1)
        want(65..65)
        held.received(peer, picture(65)!!)
        val names = held.view.value.getValue("desk").keys
        assertEquals(listOf(64, true, false), listOf(names.size, picture(1)!!.name in names, picture(2)!!.name in names))
        held.disconnected(peer)
        assertEquals(64, held.view.value.getValue("desk").size)
        held.keepOnly(emptySet())
        assertEquals(emptyMap<String, Any>(), held.view.value)
    }

    @Test
    fun `a picture is looked up again when it is written`() = runBlocking<Unit> {
        val checks = mutableListOf<() -> Boolean>()
        var isAllowed = true
        val serving = launch { peer.askedPictures.serve({ picture(1).takeIf { isAllowed } }) { _, mayGo -> checks += mayGo } }
        peer.askedPictures.ask(picture(1)!!.name)
        delay(100)
        assertEquals(listOf(true), checks.map { it() })
        isAllowed = false
        assertEquals(listOf(false), checks.map { it() })
        serving.cancelAndJoin()
    }

    @Test
    fun `at most 20 questions are answered in a second`() = runBlocking<Unit> {
        val sent = mutableListOf<Message>()
        val serving = launch { peer.askedPictures.serve({ name -> picture(1).takeIf { it?.name == name } }) { message, _ -> sent += message } }
        repeat(30) { peer.askedPictures.ask(picture(1)!!.name) }
        peer.askedPictures.ask(picture(2)!!.name)
        delay(100)
        assertEquals(20, sent.size)
        clock.now += 1_000
        peer.askedPictures.ask(picture(2)!!.name)
        peer.askedPictures.ask(picture(1)!!.name)
        delay(100)
        assertEquals(21, sent.size)
        serving.cancelAndJoin()
    }
}

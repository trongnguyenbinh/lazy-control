package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.notices.LocalNotice
import io.github.hlgaukll.lazycontrol.notices.NoticeActor
import io.github.hlgaukll.lazycontrol.notices.ViewerAnswer
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import java.nio.ByteBuffer
import java.util.concurrent.CopyOnWriteArrayList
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
class LinkMirrorTest {
    private class Wires(val control: Connection, val data: Connection)

    private val clock = Clock { System.nanoTime() / 1_000_000 }
    private val pc = TestIdentities.higher
    private val dismissed = CopyOnWriteArrayList<String>()
    private val actor = object : NoticeActor {
        override fun dismiss(key: String): Boolean = dismissed.add(key)

        override fun reply(key: String, text: String) = false
    }
    private val mirror = Mirror(clock, actor, { _, _ -> }, listOf("code"))
    private val peers = mutableListOf<FakePeer>()
    private var phone: TestLink? = null
    private val picture = SmallPicture.of(
        ByteBuffer.allocate(24).put("89504e470d0a1a0a0000000d49484452".hexToByteArray()).putInt(4).putInt(4).array()
    )!!

    @AfterEach
    fun stop() = runBlocking {
        peers.forEach { it.close() }
        phone?.stop() ?: Unit
    }

    private suspend fun connect(rights: MirrorRights, version: Int = 4, kind: DeviceKind = DeviceKind.PC): Wires {
        val link = TestLink(TestIdentities.lower, known = listOf(KnownPc(pc.id, "Desk", mirror = rights)), clock = clock, mirror = mirror)
        phone = link
        link.start()
        val peer = FakePeer(pc, version, kind).also { peers += it }
        val port = link.address().port
        val control = peer.dial(port)
        control.send(peer.hello(Purpose.SESSION))
        control.readHello()
        val data = peer.dial(port)
        data.send(peer.hello(Purpose.DATA))
        data.readHello()
        return Wires(control, data)
    }

    private fun json(type: MessageType, text: String) = Message(type, text.encodeToByteArray())

    private fun local(key: String) =
        LocalNotice(key, "Chat", "chat", "Lan", "Text $key", 5, isSilent = false, alertsOnce = false, canReply = false, icon = picture)

    private fun notice(id: Int, icon: String? = null) = json(
        MessageType.NOTICE,
        """{"id":$id,"app":"Mail","appId":"mail","title":"T","text":"$id","time":1,"quiet":false,"reply":false${icon?.let { ""","icon":"$it"""" }.orEmpty()}}"""
    )

    @Test
    fun `a notification of the phone reaches the PC with its icon and is dismissed there`() = runBlocking<Unit> {
        mirror.noticeSource.accessGiven(emptyList())
        val wires = connect(MirrorRights(getsNotices = true))
        assertArrayEquals(byteArrayOf(0), wires.control.next(MessageType.NOTICES_ON).content)
        mirror.noticeSource.posted(local("a"))

        wires.control.send(Message(MessageType.NOTICES_ON, Flag.write(true)))
        assertArrayEquals(byteArrayOf(0, 0, 0, 0), wires.control.next(MessageType.NOTICE_GONE).content)
        val sent = wires.control.next(MessageType.NOTICE).content.decodeToString()
        assertEquals("""{"id":1,"app":"Chat","appId":"chat","title":"Lan","text":"Text a","time":5,"quiet":false,"reply":false,"icon":"${picture.name.hex}"}""", sent)
        wires.control.send(Message(MessageType.IMAGE_ASK, picture.name.hex.hexToByteArray()))
        assertArrayEquals(picture.name.hex.hexToByteArray() + picture.png, wires.data.next(MessageType.IMAGE).content)
        wires.control.send(json(MessageType.NOTICE_ACT, """{"request":1,"id":1,"action":"dismiss"}"""))
        assertArrayEquals(byteArrayOf(1, 0, 0, 0, 1), wires.control.next(MessageType.NOTICE_DONE).content)
        assertEquals(listOf("a"), dismissed)
        mirror.noticeSource.removed("a")
        assertArrayEquals(byteArrayOf(1, 0, 0, 0), wires.control.next(MessageType.NOTICE_GONE).content)
    }

    @Test
    fun `a notification of the PC is listed with its icon`() = runBlocking<Unit> {
        val wires = connect(MirrorRights(showsNotices = true))
        assertArrayEquals(byteArrayOf(1), wires.control.next(MessageType.NOTICES_ON).content)
        wires.control.send(Message(MessageType.NOTICE_GONE, ByteArray(4)))
        wires.control.send(notice(7, picture.name.hex))
        assertArrayEquals(picture.name.hex.hexToByteArray(), wires.control.next(MessageType.IMAGE_ASK).content)
        wires.data.send(Message(MessageType.IMAGE, picture.name.hex.hexToByteArray() + picture.png))
        mirror.pictures.view.until { it[pc.id]?.containsKey(picture.name) == true }
        mirror.noticeViewer.view.until { it[pc.id]?.notices?.singleOrNull()?.notice?.id == 7 }
        wires.control.close()
        mirror.noticeViewer.view.until { it[pc.id]?.isCurrent == false }
    }

    @Test
    fun `a flood of the PC turns its notifications off and the session goes on`() = runBlocking<Unit> {
        val wires = connect(MirrorRights(showsNotices = true, getsNotices = true))
        wires.control.next(MessageType.NOTICES_ON)
        repeat(2_000) { wires.control.send(notice(it % 60 + 1)) }
        repeat(500) { wires.control.send(json(MessageType.NOTICE_ACT, """{"request":${it + 1},"id":1,"action":"dismiss"}""")) }
        assertArrayEquals(byteArrayOf(0), wires.control.next(MessageType.NOTICES_ON).content)
        phone!!.link.known.until { !it.single().mirror.showsNotices }
        assertTrue(phone!!.link.known.value.single().mirror.getsNotices)
        delay(300)
        assertEquals(1, phone!!.link.connected.value.size)
    }

    @Test
    fun `an older PC and another phone get nothing of this`() = runBlocking<Unit> {
        for ((version, kind) in listOf(3 to DeviceKind.PC, 4 to DeviceKind.PHONE)) {
            mirror.showPlayers(true)
            val wires = connect(MirrorRights(getsNotices = true, repliesToNotices = true, showsNotices = true, controlsPlayer = true), version, kind)
            wires.control.send(Message(MessageType.NOTICES_ON, Flag.write(true)))
            wires.control.send(notice(1))
            wires.data.send(Message(MessageType.IMAGE, picture.name.hex.hexToByteArray() + picture.png))
            val types = wires.control.collect(500)
            assertFalse(types.any { it.number in 30..39 }, "$types")
            assertTrue(mirror.noticeViewer.view.value.isEmpty())
            phone?.stop()
        }
    }

    @Test
    fun `the player is asked for and answered, and wrong content closes the session`() = runBlocking<Unit> {
        mirror.showPlayers(true)
        val wires = connect(MirrorRights())
        assertArrayEquals(byteArrayOf(1), wires.control.next(MessageType.PLAYING_ON).content)
        wires.control.send(Message(MessageType.PLAYING_ON, Flag.write(true)))
        assertEquals("""{"state":"off"}""", wires.control.next(MessageType.PLAYING).content.decodeToString())
        mirror.noticeSource.answers.until { it[pc.id] == ViewerAnswer.WAITING }
        wires.data.send(Message(MessageType.IMAGE, ByteArray(16) + picture.png))
        phone!!.link.connected.until { it.isEmpty() }
    }

    @Test
    fun `the permissions for notifications and players count as rights`() {
        val none = KnownPc(pc.id, "Desk")
        val all = listOf(MirrorRights(getsNotices = true), MirrorRights(repliesToNotices = true), MirrorRights(showsNotices = true), MirrorRights(controlsPlayer = true))
        for (rights in all) {
            assertTrue(none.copy(mirror = rights).hasMoreRightsThan(none))
        }
    }
}

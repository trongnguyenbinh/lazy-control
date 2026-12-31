package io.github.hlgaukll.lazycontrol.mirror

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.notices.Notice
import io.github.hlgaukll.lazycontrol.notices.NoticeAct
import io.github.hlgaukll.lazycontrol.notices.NoticeDone
import io.github.hlgaukll.lazycontrol.notices.NoticeGone
import io.github.hlgaukll.lazycontrol.notices.NoticeResult
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import io.github.hlgaukll.lazycontrol.playing.PlayerAction
import io.github.hlgaukll.lazycontrol.playing.PlayerCommand
import io.github.hlgaukll.lazycontrol.playing.PlayerPhase
import io.github.hlgaukll.lazycontrol.playing.PlayingState
import io.github.hlgaukll.lazycontrol.playing.PlayingTrack
import io.github.hlgaukll.lazycontrol.text
import java.io.ByteArrayInputStream
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.DynamicTest
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory
import org.junit.jupiter.api.assertThrows

class MirrorSamplesTest {
    private val anyType = MessageType.entries.toSet()
    private val icon = PictureName("b67f767864529f02a6a25ec7b4eed821")
    private val cover = PictureName("3c58373676a22a0280f7a2072f58c830")
    private val all = PlayerAction.entries.toSet()

    private fun read(hex: String) = Message.read(ByteArrayInputStream(hex.hexToByteArray()), anyType)

    private fun content(name: String) = read(ProtocolSamples.mirrorMessages.single { it.text("name") == name }.text("message")).content

    @TestFactory
    fun `valid samples are read and written back`(): List<DynamicTest> {
        assertEquals(37, ProtocolSamples.mirrorMessages.size)
        return ProtocolSamples.mirrorMessages.map { sample ->
            dynamicTest(sample.text("name")) {
                val message = read(sample.text("message"))
                assertEquals(sample.text("type").toInt(), message.type.number)
                assertArrayEquals(sample.text("content").hexToByteArray(), message.content)
                assertArrayEquals(sample.text("message").hexToByteArray(), message.write())
            }
        }
    }

    @TestFactory
    fun `invalid samples are refused`(): List<DynamicTest> = ProtocolSamples.mirrorInvalid.map { sample ->
        dynamicTest(sample.text("name")) { assertThrows<InvalidContentException> { read(sample.text("message")) } }
    }

    @Test
    fun `the phone writes the bytes of the samples`() {
        fun check(name: String, content: ByteArray) = assertArrayEquals(content(name), content, name)
        val notice = Notice(7, "Messages", "com.example.messages", "Lan", "Are you coming?", 1_798_531_200_000, false, true, icon)
        check("notice", notice.write())
        check("notice that changed and is not announced again", notice.copy(text = "Are you coming?\nWe start at 7.", isQuiet = true).write())
        check("notice with only the name of the app", notice.copy(id = 8, title = null, text = null, canReply = false, icon = null).write())
        check("noticeGone", NoticeGone.write(7))
        check("noticeGone for all", NoticeGone.write(0))
        check("noticeAct dismiss", NoticeAct(1, 7, "dismiss").write())
        check("noticeAct reply", NoticeAct(2, 7, "reply", "Yes, at 7.").write())
        check("noticeDone done", NoticeDone(1, NoticeResult.DONE).write())
        check("noticeDone not allowed", NoticeDone(2, NoticeResult.NOT_ALLOWED).write())
        check("noticeDone not possible", NoticeDone(3, NoticeResult.NOT_POSSIBLE).write())
        val track = PlayingTrack("Music", 3, "Example song", "Example artist", 61_500, 215_000, 100, all, cover)
        check("playing", PlayingState(PlayerPhase.PLAYING, track).write())
        check("playing, paused", PlayingState(PlayerPhase.PAUSED, track.copy(position = 62_000)).write())
        val stream = PlayingTrack("Radio", 4, "Example station", null, null, null, null, setOf(PlayerAction.PAUSE), null)
        check("playing, a live stream without length and cover", PlayingState(PlayerPhase.PLAYING, stream).write())
        check("playing, nothing", PlayingState(PlayerPhase.NONE).write())
        check("playing, not allowed", PlayingState(PlayerPhase.OFF).write())
        check("playingAct play", PlayerCommand(PlayerAction.PLAY).write())
        check("playingAct seek", PlayerCommand(PlayerAction.SEEK, 3, 120_000).write())
    }

    @Test
    fun `a notification is read`() {
        val notice = Notice.read(content("notice with escaped letters"))
        assertEquals(Notice.read(content("notice with the same letters in UTF-8")), notice)
        assertEquals(listOf(9, icon, true, false), listOf(notice.id, notice.icon, notice.canReply, notice.isQuiet))
        assertEquals(200, Notice.read(content("notice with the longest texts, every unit escaped")).title?.length)
    }

    @Test
    fun `control characters are removed, and what is empty then counts as missing`() {
        fun read(app: String, title: String, text: String) = Notice.read(
            """{"id":1,"app":"$app","appId":"a","title":"$title","text":"$text","time":0,"quiet":false,"reply":false}""".encodeToByteArray()
        )
        val cleaned = read("M\\u0007ail", "a\\nb\\u0085", "c\\r\\nd\\u0000")
        assertEquals(listOf("Mail", "ab", "c\nd"), listOf(cleaned.app, cleaned.title, cleaned.text))
        val empty = read("\\t", "\\n", "\\u0001")
        assertEquals(listOf("?", null, null), listOf(empty.app, empty.title, empty.text))
    }

    @Test
    fun `an unknown state, action or command changes nothing`() {
        assertEquals(PlayingState(PlayerPhase.NONE), PlayingState.read(content("playing with an unknown state")))
        assertEquals(setOf(PlayerAction.PAUSE), PlayingState.read(content("playing with an unknown action")).track?.can)
        assertNull(PlayerCommand.read(content("playingAct with an unknown action")).action)
        assertEquals(PlayingState(PlayerPhase.OFF), PlayingState.read("""{"state":"off","track":"x"}""".encodeToByteArray()))
    }

    @Test
    fun `a picture has its hash as name`() {
        val content = content("image, icon of an app")
        val picture = SmallPicture.of(content.copyOfRange(16, content.size))
        assertEquals(icon, picture?.name)
        assertArrayEquals(content, picture?.toMessage()?.content)
        assertNull(SmallPicture.of(ByteArray(0)))
        assertNull(SmallPicture.of(content.copyOfRange(16, content.size) + ByteArray(65_520)))
    }

    @Test
    fun `private values are not part of a text about an object`() {
        val notice = Notice(7, "Messages", "com.example.messages", "Lan", "Are you coming?", 0, false, true, null)
        val track = PlayingTrack("Music", 3, "Example song", "Example artist", null, null, null, all, null)
        assertFalse(listOf("Messages", "example", "Lan", "coming").any { it in notice.toString() })
        assertFalse(listOf("Music", "Example").any { it in PlayingState(PlayerPhase.PLAYING, track).toString() })
    }
}

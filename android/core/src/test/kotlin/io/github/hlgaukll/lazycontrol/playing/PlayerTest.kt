package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.FakeMirrorPeer
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.link.TestClock
import io.github.hlgaukll.lazycontrol.pictures.HeldPictures
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class PlayerTest {
    private val clock = TestClock()
    private val acts = mutableListOf<Pair<PlayerAction, Int?>>()
    private val source = PlayerSource(clock) { action, position -> acts += action to position }
    private val viewer = PlayerViewer(clock, HeldPictures(clock))
    private val peer = FakeMirrorPeer(mirrorRights = MirrorRights(controlsPlayer = true))
    private val all = PlayerAction.entries.toSet()

    private fun player(
        title: String = "Song", isPlaying: Boolean = true, position: Long? = 10_000, length: Long? = 200_000, speed: Double = 1.0,
        can: Set<PlayerAction> = all, appId: String = "music", cover: SmallPicture? = null
    ) = LocalPlayer("Music", appId, isPlaying, title, "Artist", position, clock.now, length, speed, can, cover)

    private fun next(): PlayingState? = source.next(peer).message?.let { PlayingState.read(it.content) }

    private fun start() {
        source.connected(peer)
        source.accessChanged(true)
        source.turned(peer, true)
        assertEquals(PlayerPhase.NONE, next()?.phase)
        clock.now += 1_000
    }

    private fun track(number: Int, position: Int? = 0, length: Int? = 100_000, speed: Int? = null) =
        PlayingTrack("Music", number, "Song", null, position, length, speed, setOf(PlayerAction.PAUSE, PlayerAction.SEEK), null)

    private fun shown() = viewer.view.value["desk"]

    @Test
    fun `each question is answered, also when nothing plays or nothing is allowed`() {
        source.connected(peer)
        source.changed(player())
        assertNull(next())
        source.turned(peer, true)
        assertEquals(PlayerPhase.OFF, next()?.phase)
        assertFalse(!source.isWatched.value)
        source.accessChanged(true)
        assertEquals("Song", next()?.track?.title)
        source.turned(peer, true)
        assertEquals("Song", next()?.track?.title)
        peer.mirrorRights = MirrorRights()
        source.refresh()
        assertFalse(source.isWatched.value)
        assertEquals(PlayerPhase.OFF, next()?.phase)
        source.turned(peer, false)
        peer.mirrorRights = MirrorRights(controlsPlayer = true)
        assertNull(next())
    }

    @Test
    fun `time alone sends nothing, a jump of more than 2 s does`() {
        start()
        source.changed(player(position = 10_000))
        assertEquals(10_000, next()?.track?.position)
        clock.now += 60_000
        source.changed(player(position = 72_000))
        assertNull(next())
        source.changed(player(position = 72_001))
        assertEquals(72_001, next()?.track?.position)
        clock.now += 5_000
        source.turned(peer, true)
        assertEquals(77_001, next()?.track?.position)
    }

    @Test
    fun `another title has another number, and the last state wins at 5 in a second`() {
        start()
        val numbers = (1..8).mapNotNull {
            source.changed(player("Song $it"))
            next()?.track?.number
        }
        assertEquals(listOf(1, 2, 3, 4, 5), numbers)
        clock.now += 1_000
        assertEquals(listOf(8, "Song 8"), next()?.track?.let { listOf(it.number, it.title) })
        source.changed(player("Song 8", isPlaying = false))
        assertEquals(listOf(PlayerPhase.PAUSED, 8), next()?.let { listOf(it.phase, it.track?.number) })
    }

    @Test
    fun `values that are unknown or out of range are left out`() {
        start()
        source.changed(player(speed = 0.0, length = 0))
        assertEquals(listOf(null, null, null), next()?.track?.let { listOf(it.position, it.length, it.speed) })
        source.changed(player(isPlaying = false, speed = 0.0, position = 5_000))
        assertEquals(listOf(5_000, 200_000, null), next()?.track?.let { listOf(it.position, it.length, it.speed) })
        source.changed(player(speed = Double.NaN))
        assertEquals(listOf(null, 200_000, null), next()?.track?.let { listOf(it.position, it.length, it.speed) })
        source.changed(player(speed = 99.0, position = -1))
        assertEquals(listOf(null, 1_000), next()?.track?.let { listOf(it.position, it.speed) })
        source.changed(player(position = 300_000, speed = 1.5))
        assertEquals(listOf(200_000, 150), next()?.track?.let { listOf(it.position, it.speed) })
    }

    @Test
    fun `only possible actions are carried out`() {
        start()
        fun act(action: PlayerAction?, track: Int? = null, position: Int? = null) = source.received(peer, PlayerCommand(action, track, position))
        act(PlayerAction.PLAY)
        source.changed(player(can = setOf(PlayerAction.PAUSE, PlayerAction.SEEK)))
        act(null)
        act(PlayerAction.PLAY)
        act(PlayerAction.PAUSE)
        act(PlayerAction.SEEK, 2, 1_000)
        act(PlayerAction.SEEK, 1, 900_000)
        assertEquals(listOf(PlayerAction.PAUSE to null, PlayerAction.SEEK to 200_000), acts)
        assertEquals(PlayerPhase.PLAYING, next()?.phase)
        source.setHidden(setOf("music"))
        assertEquals(PlayerPhase.NONE, next()?.phase)
        act(PlayerAction.PAUSE)
        source.setHidden(emptySet())
        peer.mirrorRights = MirrorRights()
        act(PlayerAction.PAUSE)
        assertEquals(2, acts.size)
        peer.mirrorRights = MirrorRights(controlsPlayer = true)
        clock.now += 1_000
        repeat(20) { act(PlayerAction.PAUSE) }
        assertEquals(12, acts.size)
    }

    @Test
    fun `the viewer asks only while it shows players and counts the position on`() {
        viewer.connected(peer)
        viewer.received(peer, PlayingState(PlayerPhase.PLAYING, track(3)))
        assertNull(shown())
        viewer.setWanted(true)
        assertEquals(listOf(0, 1), peer.flags(MessageType.PLAYING_ON))
        viewer.received(peer, PlayingState(PlayerPhase.PLAYING, track(3, 10_000, speed = 200)))
        assertEquals(20_000, shown()!!.positionAt(clock.now + 5_000))
        assertEquals(100_000, shown()!!.positionAt(clock.now + 500_000))
        viewer.received(peer, PlayingState(PlayerPhase.PAUSED, track(3, 10_000)))
        assertEquals(10_000, shown()!!.positionAt(clock.now + 5_000))
        viewer.received(peer, PlayingState(PlayerPhase.NONE))
        assertNull(shown())
        viewer.setWanted(false)
        assertEquals(listOf(0, 1, 0), peer.flags(MessageType.PLAYING_ON))
    }

    @Test
    fun `actions go out only while the PC offers them`() {
        viewer.setWanted(true)
        viewer.connected(peer)
        viewer.received(peer, PlayingState(PlayerPhase.PLAYING, track(3)))
        viewer.act("desk", PlayerAction.PLAY)
        viewer.act("desk", PlayerAction.SEEK)
        viewer.act("desk", PlayerAction.PAUSE)
        viewer.act("desk", PlayerAction.SEEK, 120_000)
        val expected = listOf("""{"action":"pause"}""", """{"action":"seek","track":3,"position":120000}""")
        assertEquals(expected, peer.texts(MessageType.PLAYING_ACT))
        clock.now += 4_000
        viewer.disconnected(peer)
        clock.now += 60_000
        assertEquals(listOf(false, 4_000), shown()!!.let { listOf(it.isCurrent, it.positionAt(clock.now)) })
        viewer.act("desk", PlayerAction.PAUSE)
        assertEquals(2, peer.texts(MessageType.PLAYING_ACT).size)
        viewer.keepOnly(emptySet())
        assertNull(shown())
    }

    @Test
    fun `more than 150 states in 10 s hide the player until the user asks for it`() {
        viewer.setWanted(true)
        viewer.connected(peer)
        repeat(150) { viewer.received(peer, PlayingState(PlayerPhase.PLAYING, track(3))) }
        assertFalse(shown()!!.isStopped)
        viewer.received(peer, PlayingState(PlayerPhase.PLAYING, track(3)))
        assertTrue(shown()!!.isStopped)
        assertNull(shown()!!.state)
        assertEquals(listOf(1, 0), peer.flags(MessageType.PLAYING_ON))
        viewer.showAgain("desk")
        assertEquals(listOf(1, 0, 1), peer.flags(MessageType.PLAYING_ON))
        viewer.received(peer, PlayingState(PlayerPhase.PLAYING, track(3)))
        assertFalse(shown()!!.isStopped)
        assertEquals(3, shown()!!.state?.track?.number)
    }

    @Test
    fun `the player of a removed PC goes, also while its session still ends`() {
        viewer.setWanted(true)
        viewer.connected(peer)
        viewer.received(peer, PlayingState(PlayerPhase.PLAYING, track(3)))
        viewer.keepOnly(emptySet())
        assertNull(shown())
        viewer.disconnected(peer)
        assertNull(shown())
    }

    @Test
    fun `a state that waits to be written goes only while it is still allowed`() {
        start()
        source.changed(player())
        assertEquals("music", source.next(peer).appId)
        assertTrue(source.mayGo(peer, "music"))
        peer.mirrorRights = MirrorRights()
        assertFalse(source.mayGo(peer, "music"))
        val off = source.next(peer)
        assertEquals(listOf(PlayerPhase.OFF, null), listOf(PlayingState.read(off.message!!.content).phase, off.appId))
        peer.mirrorRights = MirrorRights(controlsPlayer = true)
        assertEquals("Song", next()?.track?.title)
        source.setHidden(setOf("music"))
        assertFalse(source.mayGo(peer, "music"))
        source.setHidden(emptySet())
        assertEquals("Song", next()?.track?.title)
    }

    @Test
    fun `a cover is given only after it was named and while the permission holds`() {
        val header = "89504e470d0a1a0a0000000d494844520000000400000004".hexToByteArray()
        val cover = SmallPicture.of(header)!!
        start()
        source.changed(player(cover = cover))
        assertNull(source.coverFor(peer, cover.name))
        assertEquals(cover.name, next()?.track?.cover)
        assertEquals(cover, source.coverFor(peer, cover.name))
        peer.mirrorRights = MirrorRights()
        assertNull(source.coverFor(peer, cover.name))
        peer.mirrorRights = MirrorRights(controlsPlayer = true)
        source.turned(peer, false)
        assertNull(source.coverFor(peer, cover.name))
        source.turned(peer, true)
        source.accessChanged(false)
        assertNull(source.coverFor(peer, cover.name))
    }
}

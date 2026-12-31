package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.steering.KeyModifier
import io.github.hlgaukll.lazycontrol.steering.MediaKey
import io.github.hlgaukll.lazycontrol.steering.MouseButton
import io.github.hlgaukll.lazycontrol.steering.PcKey
import io.github.hlgaukll.lazycontrol.steering.Shortcut
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import io.github.hlgaukll.lazycontrol.steering.SteeringAnswer
import io.github.hlgaukll.lazycontrol.steering.SteeringNotice
import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Assumptions.assumeTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(180)
class WindowsRemoteTest {
    private val clock = Clock { System.nanoTime() / 1_000_000 }
    private val device = ControlledDevice({ }, clock)
    private val steered = SteeredPcs(clock, device)

    @Test
    fun `the phone controls Windows, is refused, stopped and allowed again`() = runBlocking<Unit> {
        assumeTrue(WindowsPeer.isBuilt, "LinkPeer is not built. Run: dotnet build desktop/tests/LinkPeer")
        WindowsPeer.start().use { windows ->
            val (id, port) = windows.expect("ready").split(' ').drop(1)
            val phone = TestLink(TestIdentities.below(id), times = LinkTimes(), clock = clock, controlled = device, steered = steered)
            try {
                phone.start()
                check(windows, phone, id, port.toInt())
            } finally {
                phone.stop()
            }
        }
    }

    private suspend fun answer(id: String, answer: SteeringAnswer) = steered.view.until { it.answers[id] == answer }

    private fun WindowsPeer.played() = lines.filter { it.startsWith("played") }.map { it.removePrefix("played ") }

    private suspend fun check(windows: WindowsPeer, phone: TestLink, id: String, port: Int) {
        val own = phone.identity.id
        windows.say("remote lock 0")
        windows.expect("remote locked 0")
        windows.say("phone ${phone.address().port}")
        windows.say("open 1")
        delay(200)
        val result = TestLink.scope.async { phone.link.pair(PcAddress("127.0.0.1", port), id) }
        phone.link.pairing.until { it?.digits != null }
        windows.expect("digits")
        phone.confirm()
        windows.say("answer 1")
        assertEquals(PairingResult.PAIRED, result.await())
        steered.aim(id)
        answer(id, SteeringAnswer.OFF)
        windows.say("remote permit $own 1")
        answer(id, SteeringAnswer.READY)

        steered.movePointer(10, -5)
        windows.expect("remote controller $own")
        steered.view.until { it.controlledId == id }
        steered.click(MouseButton.LEFT)
        steered.scroll(-2, 0)
        steered.typed("ti\u1EBFng ", 6)
        steered.typed("ti\u1EBFn ", 6)
        steered.tap(PcKey.LEFT)
        steered.send(Shortcut.UNDO)
        steered.tap(MediaKey.PLAY_OR_PAUSE)
        eventually { windows.played().count { it.startsWith("media") } == 2 }
        val played = windows.played()
        assertEquals("move 970 535", played.first())
        assertEquals(listOf("button Left down", "button Left up", "wheel -2", "text 7469e1babf6e6720"), played.drop(1).take(4))
        assertEquals(2, played.count { it == "key 2a down" || it.startsWith("vk 8 down") || it.startsWith("key e down") }, "$played")
        assertTrue(played.indexOf("text 20") > played.indexOf("text 7469e1babf6e6720"), "$played")
        assertTrue("vk 5a down" in played, "$played")

        repeat(2) { steered.latch(KeyModifier.CTRL) }
        steered.press(MouseButton.RIGHT)
        windows.expect("played button Right down")
        steered.aim(null)
        windows.expect("played button Right up")
        windows.expect("remote controller none")

        delay(2_000)
        steered.aim(id)
        windows.say("remote busy 1")
        windows.expect("remote busy 1")
        steered.tap(PcKey.TAB)
        steered.view.until { it.notice == SteeringNotice.REFUSED }
        windows.say("remote busy 0")
        windows.expect("remote busy 0")
        delay(2_000)
        steered.press(PcKey.DOWN)
        windows.expect("remote controller $own", 2)
        steered.view.until { it.controlledId == id }

        windows.say("remote blocked 1")
        steered.movePointer(1, 0)
        steered.view.until { it.isBlocked }
        windows.say("remote blocked 0")
        steered.movePointer(1, 0)
        steered.view.until { !it.isBlocked }

        windows.say("remote stop $own")
        answer(id, SteeringAnswer.OFF)
        assertEquals(SteeringNotice.TAKEN_BACK, steered.view.value.notice)
        windows.say("remote allow $own")
        answer(id, SteeringAnswer.READY)
        windows.say("remote lock 1")
        answer(id, SteeringAnswer.LOCKED)
        assertEquals(1, windows.lines.count { it.startsWith("connected") })
    }
}

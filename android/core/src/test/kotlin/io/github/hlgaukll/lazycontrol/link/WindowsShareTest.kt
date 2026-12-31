package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardAnswer
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.manage.Battery
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.manage.NoticeKind
import io.github.hlgaukll.lazycontrol.manage.PcAction
import io.github.hlgaukll.lazycontrol.manage.PcNotice
import io.github.hlgaukll.lazycontrol.manage.RingPlayer
import java.util.concurrent.CopyOnWriteArrayList
import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Assumptions.assumeTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(120)
class WindowsShareTest {
    private val clock = Clock { System.nanoTime() / 1_000_000 }
    private val taken = CopyOnWriteArrayList<String>()
    private val rings = CopyOnWriteArrayList<Long>()
    private val stops = CopyOnWriteArrayList<Long>()
    private val player = object : RingPlayer {
        override fun start(number: Long) {
            rings += number
        }

        override fun stop() {
            stops += rings.last()
        }
    }
    private val clipboard = SharedClipboard(clock) { _, content -> taken += (content as ClipboardContent.Text).text }
    private val managed = ManagedPhone(player, clock)
    private val pcs = ManagedPcs(clock)

    @Test
    fun `clipboard, managing and ringing work with Windows`() = runBlocking<Unit> {
        assumeTrue(WindowsPeer.isBuilt, "LinkPeer is not built. Run: dotnet build windows/tests/LinkPeer")
        WindowsPeer.start().use { windows ->
            val (id, port) = windows.expect("ready").split(' ').drop(1)
            val phone = TestLink(TestIdentities.below(id), times = LinkTimes(), clock = clock, clipboard = clipboard, phone = managed, pcs = pcs)
            try {
                phone.start()
                check(windows, phone, id, port.toInt())
            } finally {
                phone.stop()
            }
        }
    }

    private suspend fun check(windows: WindowsPeer, phone: TestLink, id: String, port: Int) {
        val own = phone.identity.id
        managed.batteryChanged(Battery(64, false))
        windows.say("phone ${phone.address().port}")
        windows.say("share clipboard 1")
        windows.say("share manage 1")
        windows.say("open 1")
        delay(200)
        val result = TestLink.scope.async { phone.link.pair(PcAddress("127.0.0.1", port), id) }
        phone.link.pairing.until { it?.digits != null }
        windows.expect("digits")
        phone.confirm()
        windows.say("answer 1")
        assertEquals(PairingResult.PAIRED, result.await())
        windows.expect("connected")
        clipboard.answers.until { it[id] == ClipboardAnswer.REFUSES }

        listOf("receivesClipboard", "sendsClipboard", "managesThisPc").forEach { windows.say("share permit $own $it 1") }
        phone.link.allowClipboard(id, getsClipboard = true, sendsClipboard = true)
        phone.link.allowManaging(id, true)
        clipboard.answers.until { it[id] == ClipboardAnswer.TAKES }
        assertEquals(setOf(id), clipboard.send(setOf(id), ClipboardContent.Text("Ch\u00E0o")))
        windows.expect("copied Text 4368c3a06f")
        windows.expect("received ClipboardOn 01")
        delay(300)
        windows.say("share copy 4368c3a06f")
        eventually { taken.toList() == listOf("Ch\u00E0o") }

        windows.expect("state True 64 False False")
        windows.say("share ring $own")
        eventually { rings.size == 1 }
        managed.answered(rings.single(), true)
        windows.expect("state True 64 False True")
        windows.say("share stopRing $own")
        eventually { stops.size == 1 }

        val state = pcs.view.until { it[id]?.state != null }.getValue(id).state!!
        assertEquals(Battery(72, true) to PcSound(45, false), state.battery to state.sound)
        pcs.order(id, PcAction.LOCK)
        windows.expect("machine lock")
        pcs.setVolume(id, 30)
        windows.expect("machine volume 30")
        pcs.order(id, PcAction.RESTART)
        pcs.view.until { it[id]?.state?.countdown == PcCountdown.RESTART }
        delay(3_000)
        pcs.order(id, PcAction.CANCEL)
        pcs.view.until { it[id]?.notice == PcNotice(PcAction.RESTART, NoticeKind.CANCELLED) }
        assertEquals(1, windows.lines.count { it.startsWith("connected") })
        assertTrue(windows.lines.none { it.startsWith("machine Restart") })
    }
}

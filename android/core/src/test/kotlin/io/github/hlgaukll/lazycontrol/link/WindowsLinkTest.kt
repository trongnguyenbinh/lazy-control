package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.files.Offer
import io.github.hlgaukll.lazycontrol.files.OfferKind
import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Assumptions.assumeTrue
import org.junit.jupiter.api.BeforeEach
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(120)
class WindowsLinkTest {
    private lateinit var windows: WindowsPeer
    private var phone: TestLink? = null
    private var id = ""
    private var port = 0

    @BeforeEach
    fun start() = runBlocking {
        assumeTrue(WindowsPeer.isBuilt, "LinkPeer is not built. Run: dotnet build windows/tests/LinkPeer")
        windows = WindowsPeer.start()
        val ready = windows.expect("ready").split(' ')
        id = ready[1]
        port = ready[2].toInt()
    }

    @AfterEach
    fun stop() = runBlocking {
        phone?.stop()
        if (::windows.isInitialized) windows.close()
    }

    @Test
    fun `the phone pairs with Windows, stays connected for longer than the silence and comes back`() = runBlocking<Unit> {
        val phone = phone(TestIdentities.below(id))
        windows.say("phone ${phone.address().port}")
        assertEquals(PairingResult.FAILED, phone.link.pair(PcAddress("127.0.0.1", port), id))
        windows.say("open 1")
        delay(200)
        val result = async { phone.link.pair(PcAddress("127.0.0.1", port), id) }
        val digits = phone.link.pairing.until { it?.digits != null }!!.digits
        assertEquals("digits $digits Phone", windows.expect("digits"))
        phone.confirm()
        windows.say("answer 1")
        assertEquals(PairingResult.PAIRED, result.await())
        windows.expect("paired Paired")
        checkSession(phone)

        delay(17_000)
        assertEquals(1, windows.lines.count { it.startsWith("connected") })
        assertEquals(1, phone.handler.log.count { it == "started" })

        windows.say("restart")
        windows.expect("restarted")
        windows.expect("connected", 2)
        phone.link.connected.until { it.isNotEmpty() }
        eventually { phone.handler.log.count { it == "started" } == 2 }
        assertTrue(phone.sockets.dialed.none { it == 48610 })
    }

    @Test
    fun `Windows pairs with the phone and connects to it`() = runBlocking<Unit> {
        val phone = phone(TestIdentities.above(id))
        windows.say("phone ${phone.address().port}")
        phone.link.isPairingOpen = true
        windows.say("pair 127.0.0.1:${phone.address().port}")
        val digits = phone.link.pairing.until { it?.digits != null }!!.digits
        assertEquals("digits $digits Phone", windows.expect("digits"))
        windows.say("answer 1")
        delay(200)
        phone.confirm()
        windows.expect("paired Paired")
        checkSession(phone)
        phone.sockets.cut()
        assertEquals(1, windows.lines.count { it.startsWith("connected") })
    }

    @Test
    fun `a cancel on Windows ends pairing on the phone`() = runBlocking<Unit> {
        val phone = phone(TestIdentities.below(id))
        windows.say("open 1")
        delay(200)
        val result = async { phone.link.pair(PcAddress("127.0.0.1", port), id) }
        phone.link.pairing.until { it?.digits != null }
        windows.expect("digits")
        windows.say("answer 0")
        assertEquals(PairingResult.FAILED, result.await())
        windows.expect("paired Cancelled")
        assertTrue(phone.store.saved.isEmpty())
    }

    private suspend fun checkSession(phone: TestLink) {
        windows.expect("connected")
        val pc = phone.link.connected.until { it.isNotEmpty() }.single()
        assertEquals(listOf(id, "Windows", DeviceKind.PC), listOf(pc.id, pc.name, pc.kind))
        windows.expect("received ManageState 7b22616c6c6f776564223a66616c73657d")
        val own = phone.identity.id

        windows.expect("received ControlState")
        windows.say("enter $own")
        windows.expect("entered Refused")
        windows.say("send $own Manage ${"""{"request":5,"action":"lock"}""".encodeToByteArray().toHexString()}")
        windows.expect("received ManageReply 7b2272657175657374223a352c22726573756c74223a2272656675736564222c22726561736f6e223a226e6f74416c6c6f776564227d")
        windows.say("send $own Text 41")
        windows.expect("refused Text")
        windows.say("send $own Place 00")
        windows.expect("refused Place")

        windows.say("allow $own")
        windows.say("files 1")
        phone.link.setFiles(true)
        windows.expect("received FilesOn 01")
        eventually { phone.handler.files.get() == 1 }
        windows.say("offer $own")
        eventually { "received OFFER" in phone.handler.log }
        val offer = Offer("a".repeat(32), OfferKind.SEND, 1, "a.txt", false)
        phone.link.send(id, Message(MessageType.OFFER, offer.write()))
        windows.expect("received Offer")
        windows.say("files 0")
        eventually { phone.handler.files.get() == 0 }
        windows.say("files 1")
        eventually { phone.handler.files.get() == 1 }
        assertEquals(1, windows.lines.count { it.startsWith("connected") })
    }

    private suspend fun phone(identity: Identity) = TestLink(identity, times = LinkTimes()).also {
        phone = it
        it.start()
    }
}

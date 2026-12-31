package io.github.hlgaukll.lazycontrol.link

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(30)
class OutboxTest {
    private fun player(state: String) = Message(MessageType.PLAYING, """{"state":"$state"}""".encodeToByteArray())

    @Test
    fun `a message that may no longer go when its turn comes is not written`() = runBlocking<Unit> {
        FakePeer(TestIdentities.lower).use { near ->
            FakePeer(TestIdentities.higher).use { far ->
                val server = far.listen()
                val there = async(Dispatchers.IO) { far.accept(server) }
                val here = async(Dispatchers.IO) { near.dial(server.localPort) }.await()
                val outbox = Outbox(here)
                var isAllowed = true
                outbox.send(player("none")) { isAllowed }
                outbox.send(player("off"))
                isAllowed = false
                val running = launch { outbox.run() }
                assertEquals("""{"state":"off"}""", there.await().next(MessageType.PLAYING).content.decodeToString())
                outbox.awaitSent()
                running.cancelAndJoin()
            }
        }
    }
}

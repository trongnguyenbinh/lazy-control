package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.clipboard.ContentSlot
import java.util.concurrent.CopyOnWriteArrayList

internal class FakePcPeer(
    override val id: String = "desk",
    override val name: String = "Desk",
    override var hasClipboard: Boolean = true,
    override var getsClipboard: Boolean = false,
    override var sendsClipboard: Boolean = false,
    override var managesPhone: Boolean = false
) : PcPeer {
    val posted = CopyOnWriteArrayList<Message>()
    val countdowns = CopyOnWriteArrayList<Boolean>()
    override val outgoing = ContentSlot()

    override fun post(message: Message) {
        posted += message
    }

    override fun setCountdown(isOn: Boolean) {
        countdowns += isOn
    }

    fun texts(type: MessageType) = posted.filter { it.type == type }.map { it.content.decodeToString() }
}

class TestClock(var now: Long = 100_000) : Clock {
    override fun milliseconds() = now
}

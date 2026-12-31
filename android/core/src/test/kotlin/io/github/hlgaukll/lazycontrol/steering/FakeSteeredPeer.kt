package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.TestClock

internal class FakeSteeredPeer(override val id: String = "desk") : SteeredPeer {
    val times = mutableListOf<Boolean>()

    override fun setSteering(isOn: Boolean) {
        times += isOn
    }
}

internal class Desk {
    val clock = TestClock()
    val controlled = ControlledDevice({ }, clock)
    val pcs = SteeredPcs(clock, controlled)
    val peer = FakeSteeredPeer()

    fun state(state: String = "ready", typing: Boolean = true, from: SteeredPeer = peer) =
        pcs.received(from, Message(MessageType.CONTROL_STATE, """{"state":"$state","typing":$typing}""".encodeToByteArray()))

    fun reply(isAccepted: Boolean = true, from: SteeredPeer = peer) =
        pcs.received(from, Message(MessageType.ENTER_REPLY, Flag.write(isAccepted)))

    fun takeBack() = pcs.received(peer, Message(MessageType.TAKE_BACK))

    fun blocked(isBlocked: Boolean) = pcs.received(peer, Message(MessageType.BLOCKED, Flag.write(isBlocked)))

    fun ready() {
        pcs.connected(peer)
        state()
        pcs.aim("desk")
    }

    fun inControl() {
        ready()
        pcs.movePointer(1, 0)
        sent()
        reply()
        sent()
    }

    fun sent(from: SteeredPeer = peer): List<String> {
        val messages = mutableListOf<String>()
        while (true) {
            val step = pcs.next(from) ?: return messages
            step.message?.let { messages += it.write().toHexString() }
            step.at?.let { clock.now = it }
        }
    }

    fun pass(time: Long) {
        clock.now += time
        pcs.refresh()
    }
}

internal const val ENTER = "0e000000067b226672616374696f6e223a307d"
internal const val LEAVE = "0000000008"
internal const val NO_KEY = "0900000009010000000000000000"
internal const val NO_BUTTON = "08000000090200000000000000"
internal const val LEFT_DOWN = "08000000090201000000000000"
internal const val RIGHT_DOWN = "08000000090202000000000000"
internal const val BACKSPACE = "09000000090100002a0000000000"

internal fun move(x: Int, y: Int, buttons: Int = 0) =
    Message(MessageType.REPORT, byteArrayOf(2, buttons.toByte(), x.toByte(), (x shr 8).toByte(), y.toByte(), (y shr 8).toByte(), 0, 0)).write().toHexString()

internal fun wheel(up: Int, right: Int) =
    Message(MessageType.REPORT, byteArrayOf(2, 0, 0, 0, 0, 0, up.toByte(), right.toByte())).write().toHexString()

internal fun key(usage: Int, modifiers: Int = 0) =
    Message(MessageType.REPORT, byteArrayOf(1, modifiers.toByte(), 0, usage.toByte(), 0, 0, 0, 0, 0)).write().toHexString()

internal fun write(text: String) = Message(MessageType.WRITE, text.encodeToByteArray()).write().toHexString()

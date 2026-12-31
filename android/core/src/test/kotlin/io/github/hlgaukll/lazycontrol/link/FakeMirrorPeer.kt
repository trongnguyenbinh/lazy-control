package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.pictures.AskedPictures
import java.util.concurrent.CopyOnWriteArrayList

internal class FakeMirrorPeer(
    override val id: String = "desk",
    override val name: String = "Desk",
    override var mirrorRights: MirrorRights = MirrorRights(),
    clock: Clock = TestClock()
) : MirrorPeer {
    val posted = CopyOnWriteArrayList<Message>()
    override val askedPictures = AskedPictures(clock)

    override fun post(message: Message) {
        posted += message
    }

    fun flags(type: MessageType) = posted.filter { it.type == type }.map { it.content.single().toInt() }

    fun texts(type: MessageType) = posted.filter { it.type == type }.map { it.content.decodeToString() }
}

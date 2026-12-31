package io.github.hlgaukll.lazycontrol.pictures

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.RateLimit
import kotlinx.coroutines.channels.Channel

internal class AskedPictures(private val clock: Clock) {
    private val limit = RateLimit(MAX_ANSWERS)
    private val waiting = Channel<PictureName>(MAX_ANSWERS)

    fun ask(name: PictureName) {
        if (limit.take(clock.milliseconds())) waiting.trySend(name)
    }

    suspend fun serve(find: (PictureName) -> SmallPicture?, send: suspend (Message, () -> Boolean) -> Unit) {
        for (name in waiting) find(name)?.let { send(it.toMessage()) { find(name) != null } }
    }

    private companion object {
        const val MAX_ANSWERS = 20
    }
}

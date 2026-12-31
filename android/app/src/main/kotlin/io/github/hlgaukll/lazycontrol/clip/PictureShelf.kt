package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.link.Clock
import java.util.UUID

class PictureShelf(private val clock: Clock) {
    private class Held(val pcId: String, val key: String, val png: ByteArray, val until: Long)

    private var held: Held? = null

    @Synchronized
    fun put(pcId: String, png: ByteArray): String {
        val key = UUID.randomUUID().toString()
        held = Held(pcId, key, png, clock.milliseconds() + LIMIT)
        return key
    }

    @Synchronized
    fun find(key: String?): ByteArray? {
        clearOld()
        return held?.takeIf { it.key == key }?.png
    }

    @Synchronized
    fun clear() {
        held = null
    }

    @Synchronized
    fun clearOld() {
        held = held?.takeIf { clock.milliseconds() < it.until }
    }

    @Synchronized
    fun keepOnlyFrom(pcIds: Set<String>) {
        held = held?.takeIf { it.pcId in pcIds }
    }

    companion object {
        const val LIMIT = 3_600_000L
    }
}

package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.Clock
import java.security.MessageDigest

internal class EchoMemory(private val clock: Clock) {
    private class Heard(val pcId: String, val digest: String, val at: Long)

    private val heard = ArrayDeque<Heard>()

    @Synchronized
    fun add(pcId: String, title: String?, text: String?) {
        forgetOld()
        if (title != null || text != null) heard.addLast(Heard(pcId, digestOf(title, text), clock.milliseconds()))
    }

    @Synchronized
    fun heldUntil(pcId: String, title: String?, text: String?): Long? {
        forgetOld()
        if (title == null && text == null) return null
        val digest = digestOf(title, text)
        return heard.findLast { it.pcId == pcId && it.digest == digest }?.let { it.at + MEMORY }
    }

    private fun forgetOld() {
        val now = clock.milliseconds()
        while (heard.isNotEmpty() && now - heard.first().at > MEMORY) heard.removeFirst()
    }

    private fun digestOf(title: String?, text: String?): String =
        MessageDigest.getInstance("SHA-256").digest("${title?.trim()}\n\n${text?.trim()}".encodeToByteArray()).toHexString()

    private companion object {
        const val MEMORY = 60_000L
    }
}

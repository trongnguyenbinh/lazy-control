package io.github.hlgaukll.lazycontrol.clip

import java.io.ByteArrayOutputStream
import java.io.InputStream
import java.io.OutputStream

internal class LimitedBytes(private val limit: Int) : OutputStream() {
    private val kept = ByteArrayOutputStream()

    var isFull = false
        private set

    override fun write(byte: Int) = write(byteArrayOf(byte.toByte()), 0, 1)

    override fun write(bytes: ByteArray, offset: Int, count: Int) {
        if (isFull || kept.size() + count > limit) isFull = true else kept.write(bytes, offset, count)
    }

    fun bytes(): ByteArray? = if (isFull) null else kept.toByteArray()

    companion object {
        private const val PART = 65_536

        fun of(input: InputStream, limit: Int): ByteArray? {
            val target = LimitedBytes(limit)
            val part = ByteArray(PART)
            while (!target.isFull) {
                val count = input.read(part)
                if (count < 0) break
                target.write(part, 0, count)
            }
            return target.bytes()
        }
    }
}

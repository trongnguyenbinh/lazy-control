package io.github.hlgaukll.lazycontrol.clipboard

import java.nio.ByteBuffer

object PngHeader {
    const val MAX_PIXELS = 64_000_000L
    private const val SIZE = 24
    private const val SIGNATURE = -0x76afb1b8f2f5e5f6L
    private const val FIRST_CHUNK_LENGTH = 13
    private const val FIRST_CHUNK_NAME = 0x49484452
    private const val UNSIGNED = 0xffffffffL

    fun fits(width: Long, height: Long): Boolean =
        width in 1..MAX_PIXELS && height in 1..MAX_PIXELS && width * height <= MAX_PIXELS

    fun faultOf(png: ByteArray, isAllowed: (Long, Long) -> Boolean = ::fits): ContentFault? {
        if (png.isEmpty()) return ContentFault.EMPTY
        if (png.size < SIZE) return ContentFault.NOT_A_PICTURE
        val header = ByteBuffer.wrap(png)
        val isPng = header.getLong() == SIGNATURE && header.getInt() == FIRST_CHUNK_LENGTH && header.getInt() == FIRST_CHUNK_NAME
        val width = header.getInt().toLong() and UNSIGNED
        val height = header.getInt().toLong() and UNSIGNED
        return when {
            !isPng || width == 0L || height == 0L -> ContentFault.NOT_A_PICTURE
            isAllowed(width, height) -> null
            else -> ContentFault.TOO_LARGE
        }
    }
}

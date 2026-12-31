package io.github.hlgaukll.lazycontrol.link

object Flag {
    private const val OFF: Byte = 0
    private const val ON: Byte = 1

    fun read(content: ByteArray): Boolean = when (content.singleOrNull()) {
        OFF -> false
        ON -> true
        else -> refuse("A flag is neither 0 nor 1.")
    }

    fun write(isOn: Boolean): ByteArray = byteArrayOf(if (isOn) ON else OFF)
}

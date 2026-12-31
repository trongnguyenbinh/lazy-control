package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

internal sealed interface InputReport {
    data class Keyboard(val modifiers: Int, val keys: Set<Int>) : InputReport {
        override fun toString(): String = "Keyboard"
    }

    data class Mouse(val buttons: Int, val x: Int, val y: Int, val wheel: Int, val pan: Int) : InputReport

    data class Media(val usage: Int) : InputReport

    fun write(): ByteArray {
        val values = ByteBuffer.allocate(MAX_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        when (this) {
            is Keyboard -> {
                values.put(KEYBOARD.toByte()).put(modifiers.toByte()).put(0)
                keys.take(KEY_PLACES).forEach { values.put(it.toByte()) }
            }
            is Mouse -> values.put(MOUSE.toByte()).put(buttons.toByte()).putShort(x.toShort()).putShort(y.toShort()).put(wheel.toByte()).put(pan.toByte())
            is Media -> values.put(MEDIA.toByte()).putShort(usage.toShort())
        }
        return values.array().copyOf(sizes.getValue(values.array().first().toInt()) + 1)
    }

    companion object {
        private const val KEYBOARD = 1
        private const val MOUSE = 2
        private const val MEDIA = 3
        private const val KEYS_START = 2
        private const val KEY_PLACES = 6
        private const val MAX_SIZE = 9
        private const val SHORT_MASK = 0xFFFF
        private const val BYTE_MASK = 0xFF
        private val sizes = mapOf(KEYBOARD to 8, MOUSE to 7, MEDIA to 2)

        fun read(content: ByteArray): InputReport {
            val number = content.firstOrNull()?.toInt()
            if (number == null || sizes[number] != content.size - 1) refuse("The report has the wrong number or length.")
            val values = ByteBuffer.wrap(content, 1, content.size - 1).order(ByteOrder.LITTLE_ENDIAN)
            return when (number) {
                KEYBOARD -> keyboard(content.drop(1).map { it.toInt() and BYTE_MASK })
                MOUSE -> Mouse(
                    values.get().toInt() and BYTE_MASK, values.getShort().toInt(), values.getShort().toInt(), values.get().toInt(), values.get().toInt()
                )
                else -> Media(values.getShort().toInt() and SHORT_MASK)
            }
        }

        private fun keyboard(bytes: List<Int>) = Keyboard(bytes.first(), bytes.drop(KEYS_START).filter { it != 0 }.toSet())
    }
}

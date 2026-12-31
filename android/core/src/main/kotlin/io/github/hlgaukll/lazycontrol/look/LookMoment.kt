package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

internal enum class LookEffect { TAKES, WAITS, REFUSES }

internal data class Look(val number: Int, val opening: Int)

internal data class LookMoment(val on: Int = 0, val highest: Int = 0, val isOpen: Boolean = false, private val opening: Int = 0) {
    val current: Look? get() = if (on > 0 && isOpen) Look(on, opening) else null

    fun turned(number: Int): LookMoment = when {
        number == 0 -> copy(on = 0)
        number <= highest -> refuse("The number of a look is not higher than the ones before.")
        else -> copy(on = number, highest = number)
    }

    fun opened(isOpen: Boolean): LookMoment = copy(isOpen = isOpen, opening = if (isOpen && !this.isOpen) opening + 1 else opening)

    fun effectOf(look: Int): LookEffect = when {
        look > highest -> LookEffect.WAITS
        look == current?.number -> LookEffect.TAKES
        else -> LookEffect.REFUSES
    }

    companion object {
        fun read(content: ByteArray): Int {
            val number = ByteBuffer.wrap(content).order(ByteOrder.LITTLE_ENDIAN).getInt()
            return if (number >= 0) number else refuse("The number of a look is not valid.")
        }
    }
}

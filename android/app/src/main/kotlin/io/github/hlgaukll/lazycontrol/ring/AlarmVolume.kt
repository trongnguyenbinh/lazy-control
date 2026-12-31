package io.github.hlgaukll.lazycontrol.ring

internal class AlarmVolume private constructor(private val before: Int, val raised: Int) {
    fun afterwards(current: Int): Int? = if (current == raised) before else null

    companion object {
        fun raise(current: Int, max: Int, isFixed: Boolean): AlarmVolume? {
            val half = (max + 1) / 2
            return if (isFixed || current >= half) null else AlarmVolume(current, half)
        }
    }
}

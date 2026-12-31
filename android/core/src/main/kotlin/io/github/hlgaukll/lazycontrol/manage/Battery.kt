package io.github.hlgaukll.lazycontrol.manage

data class Battery(val percent: Int, val isCharging: Boolean) {
    init {
        require(percent in 0..100) { "The level is outside 0 to 100." }
    }
}

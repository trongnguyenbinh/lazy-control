package io.github.hlgaukll.lazycontrol.control

data class KeyPress(val keyCode: Int, val hasShift: Boolean, val hasCtrl: Boolean, val hasAlt: Boolean, val hasCapsLock: Boolean) {
    override fun toString(): String = "KeyPress"
}

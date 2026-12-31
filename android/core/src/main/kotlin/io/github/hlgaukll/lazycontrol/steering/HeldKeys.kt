package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.InputReport

internal class HeldKeys(private val send: (InputReport) -> Unit) {
    private val keys = LinkedHashMap<Int, Int>()
    private val latched = LinkedHashMap<KeyModifier, Latch>()

    val latches: Map<KeyModifier, Latch> get() = latched.toMap()
    val isHolding: Boolean get() = keys.isNotEmpty() || latched.isNotEmpty()
    val hasCommand: Boolean get() = latched.keys.any { it != KeyModifier.SHIFT }

    fun press(usage: Int, modifiers: Int = 0) {
        if (usage in keys || keys.size == MAX_KEYS) return
        keys[usage] = modifiers or bitsOf(Latch.ONCE)
        latched.values.removeAll { it == Latch.ONCE }
        tell()
    }

    fun release(usage: Int) {
        if (keys.remove(usage) != null) tell()
    }

    fun tapAlone(modifier: KeyModifier) {
        send(InputReport.Keyboard(heldBits() or modifier.bit, keys.keys.toSet()))
        tell()
    }

    fun latch(modifier: KeyModifier) {
        when (latched[modifier]) {
            null -> latched[modifier] = Latch.ONCE
            Latch.ONCE -> latched[modifier] = Latch.STAYS
            Latch.STAYS -> latched.remove(modifier)
        }
        if (latched[modifier] != Latch.ONCE) tell()
    }

    fun releaseLatches() {
        val wasHeld = bitsOf(Latch.STAYS) != 0
        latched.clear()
        if (wasHeld) tell()
    }

    fun releaseAll() {
        val wasHeld = keys.isNotEmpty() || bitsOf(Latch.STAYS) != 0
        forget()
        if (wasHeld) tell()
    }

    fun forget() {
        keys.clear()
        latched.clear()
    }

    private fun tell() = send(InputReport.Keyboard(heldBits(), keys.keys.toSet()))

    private fun heldBits() = keys.values.fold(bitsOf(Latch.STAYS)) { bits, more -> bits or more }

    private fun bitsOf(latch: Latch) = latched.filterValues { it == latch }.keys.fold(0) { bits, modifier -> bits or modifier.bit }

    private companion object {
        const val MAX_KEYS = 6
    }
}

package io.github.hlgaukll.lazycontrol.files

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.getAndUpdate
import kotlinx.coroutines.flow.update

internal class PauseSwitch {
    private data class Pauses(val here: Boolean = false, val there: Boolean = false) {
        val any: Boolean get() = here || there
    }

    private val pauses = MutableStateFlow(Pauses())

    val isHere: Boolean get() = pauses.value.here
    val isPaused: Boolean get() = pauses.value.any

    fun setHere(isPaused: Boolean): Boolean = pauses.getAndUpdate { it.copy(here = isPaused) }.here != isPaused

    fun setThere(isPaused: Boolean) = pauses.update { it.copy(there = isPaused) }

    suspend fun awaitRunning() {
        pauses.first { !it.any }
    }
}

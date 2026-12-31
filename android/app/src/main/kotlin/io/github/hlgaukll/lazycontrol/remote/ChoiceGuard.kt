package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.ControlView
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch

class ChoiceGuard(scope: CoroutineScope, private val view: StateFlow<ControlView>) {
    private var wasControlled = false

    val isSafe: Boolean get() = !wasControlled && !isControlled

    private val isControlled: Boolean get() = view.value.controller != null

    init {
        scope.launch { view.collect { if (it.controller != null) wasControlled = true } }
    }

    fun begin() {
        wasControlled = isControlled
    }
}

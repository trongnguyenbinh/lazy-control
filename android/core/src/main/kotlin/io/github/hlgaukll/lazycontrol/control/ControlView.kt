package io.github.hlgaukll.lazycontrol.control

data class ControlView(val controller: Controller? = null, val isStopped: Boolean = false)

data class Controller(val id: String, val name: String)

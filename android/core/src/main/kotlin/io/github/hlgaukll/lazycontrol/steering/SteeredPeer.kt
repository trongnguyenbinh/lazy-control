package io.github.hlgaukll.lazycontrol.steering

internal interface SteeredPeer {
    val id: String

    fun setSteering(isOn: Boolean)
}

package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.Message

internal interface ControlPeer {
    val id: String
    val name: String
    val isAllowed: Boolean

    fun post(message: Message)

    fun setControl(isOn: Boolean)
}

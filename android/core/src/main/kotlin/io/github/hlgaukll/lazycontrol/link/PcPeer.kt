package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.clipboard.ContentSlot

internal interface PcPeer {
    val id: String
    val name: String
    val hasClipboard: Boolean
    val getsClipboard: Boolean
    val sendsClipboard: Boolean
    val managesPhone: Boolean
    val outgoing: ContentSlot

    fun post(message: Message)

    fun setCountdown(isOn: Boolean)
}

package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.link.Message
import kotlinx.coroutines.flow.MutableStateFlow

internal interface ContentPeer {
    val id: String
    val name: String
    val contentRights: ContentRights
    val look: MutableStateFlow<LookMoment>

    fun post(message: Message)
}

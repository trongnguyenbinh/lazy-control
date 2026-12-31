package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.pictures.AskedPictures

internal interface MirrorPeer {
    val id: String
    val name: String
    val mirrorRights: MirrorRights
    val askedPictures: AskedPictures

    fun post(message: Message)
}

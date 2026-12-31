package io.github.hlgaukll.lazycontrol.notices

interface NoticeActor {
    fun dismiss(key: String): Boolean

    fun reply(key: String, text: String): Boolean
}

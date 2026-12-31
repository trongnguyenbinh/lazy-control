package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Message

fun interface FilesSession {
    suspend fun send(pcId: String, message: Message)
}

interface FilesChannel {
    suspend fun send(message: Message)

    suspend fun receive(): Message
}

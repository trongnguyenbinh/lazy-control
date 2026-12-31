package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Connection
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.Outbox
import io.github.hlgaukll.lazycontrol.link.Purpose

class FilesConnection internal constructor(private val connection: Connection, private val outbox: Outbox) {
    suspend fun send(message: Message) = outbox.send(message)

    suspend fun receive(): Message = connection.read(types)

    private companion object {
        val types = MessageType.on(Purpose.FILES)
    }
}

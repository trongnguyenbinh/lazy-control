package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.LinkHandler
import io.github.hlgaukll.lazycontrol.link.Message

class TransferHandler(private val transfers: () -> Transfers) : LinkHandler {
    override suspend fun started(pcId: String) = transfers().started(pcId)

    override suspend fun received(pcId: String, message: Message) = transfers().received(pcId, message)

    override suspend fun serveFiles(pcId: String, files: FilesConnection) = transfers().serveFiles(pcId, object : FilesChannel {
        override suspend fun send(message: Message) = files.send(message)

        override suspend fun receive(): Message = files.receive()
    })

    override suspend fun ended(pcId: String) = transfers().ended(pcId)
}

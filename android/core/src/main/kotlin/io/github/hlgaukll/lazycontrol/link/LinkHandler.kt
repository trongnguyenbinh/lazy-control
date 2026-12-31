package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.files.FilesConnection

interface LinkHandler {
    suspend fun started(pcId: String)

    suspend fun received(pcId: String, message: Message)

    suspend fun serveFiles(pcId: String, files: FilesConnection)

    suspend fun ended(pcId: String)
}

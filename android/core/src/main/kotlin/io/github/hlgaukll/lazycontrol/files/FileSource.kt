package io.github.hlgaukll.lazycontrol.files

import java.nio.ByteBuffer

class SourceEntry(val name: String?, val isFolder: Boolean, val size: Long?, val modified: Long?, val folder: Int? = null)

data class FileStamp(val size: Long, val modified: Long?)

interface FileSource {
    val name: String
    val count: Int

    suspend fun list(): List<SourceEntry>

    suspend fun stampOf(entry: Int): FileStamp

    suspend fun read(entry: Int, position: Long, target: ByteBuffer)

    fun close()
}

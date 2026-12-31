package io.github.hlgaukll.lazycontrol.files

import java.io.IOException
import java.nio.ByteBuffer

class StorageFullException : IOException("The storage is full.")

interface PendingFile {
    suspend fun write(position: Long, content: ByteBuffer)

    suspend fun finish()

    suspend fun publish()

    suspend fun delete()
}

interface ReceivingFolder {
    val maxNameBytes: Int

    suspend fun freeSpace(): Long

    suspend fun isTaken(name: String): Boolean

    suspend fun create(path: String, size: Long, modified: Long): PendingFile

    suspend fun createFolder(path: String)

    suspend fun deleteForgotten()
}

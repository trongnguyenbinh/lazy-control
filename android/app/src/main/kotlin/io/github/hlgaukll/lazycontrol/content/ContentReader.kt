package io.github.hlgaukll.lazycontrol.content

import android.content.ContentResolver
import android.net.Uri
import android.system.Os
import android.system.OsConstants
import io.github.hlgaukll.lazycontrol.files.FileStamp
import java.io.Closeable
import java.io.IOException
import java.nio.ByteBuffer

internal class ContentReader(private val resolver: ContentResolver) : Closeable {
    private val files = OpenedFiles(resolver)

    fun describe(uri: Uri): Described {
        val row = resolver.query(uri, null, null, null, null)?.use { if (it.moveToFirst()) Described.read(it) else null }
            ?: throw IOException("The content is not described.")
        return if (row.size != null) row else Described(row.name, orNull { sizeOf(uri) }, row.modified, row.isFolder)
    }

    fun stamp(uri: Uri): FileStamp = describe(uri).let { FileStamp(it.size ?: 0, it.modified) }

    fun canSeek(uri: Uri): Boolean = orNull {
        files.open(uri).use { Os.lseek(it.fileDescriptor, 0, OsConstants.SEEK_CUR) }
    } != null

    fun read(uri: Uri, position: Long, target: ByteBuffer) = files.open(uri).use {
        var next = position
        while (target.hasRemaining()) {
            val count = Os.pread(it.fileDescriptor, target, next)
            if (count <= 0) break
            next += count
        }
    }

    override fun close() = files.close()

    private fun sizeOf(uri: Uri): Long? = files.open(uri).use { it.statSize }.takeIf { it >= 0 }
}

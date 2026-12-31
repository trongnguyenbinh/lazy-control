package io.github.hlgaukll.lazycontrol.content

import android.content.ContentResolver
import android.content.ContentValues
import android.net.Uri
import android.os.ParcelFileDescriptor
import android.provider.MediaStore.MediaColumns
import android.system.Os
import io.github.hlgaukll.lazycontrol.files.PendingFile
import java.io.File
import java.io.IOException
import java.nio.ByteBuffer

internal class DownloadFile(
    private val resolver: ContentResolver,
    private val address: Uri,
    private val opened: ParcelFileDescriptor,
    private val published: File,
    private val modified: Long
) : PendingFile {
    override suspend fun write(position: Long, content: ByteBuffer) = onStorage {
        var next = position
        while (content.hasRemaining()) next += Os.pwrite(opened.fileDescriptor, content, next)
    }

    override suspend fun finish() = onStorage { opened.close() }

    override suspend fun publish(): Unit = onStorage {
        opened.close()
        val values = ContentValues().apply { put(MediaColumns.IS_PENDING, 0) }
        if (resolver.update(address, values, null, null) != 1) throw IOException("The file cannot be published.")
        published.setLastModified(modified)
    }

    override suspend fun delete(): Unit = onStorage {
        opened.close()
        resolver.delete(address, null, null)
    }
}

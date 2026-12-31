package io.github.hlgaukll.lazycontrol.content

import android.content.ContentResolver
import android.net.Uri
import android.os.ParcelFileDescriptor
import java.io.Closeable
import java.io.IOException

internal class OpenedFiles(private val resolver: ContentResolver) : Closeable {
    private val opened = LinkedHashMap<Uri, ParcelFileDescriptor>()
    private var isClosed = false

    fun open(uri: Uri): ParcelFileDescriptor {
        copyOf(uri)?.let { return it }
        val file = resolver.openFileDescriptor(uri, READ) ?: throw IOException("The file cannot be opened.")
        return keep(uri, file)
    }

    @Synchronized
    private fun copyOf(uri: Uri): ParcelFileDescriptor? {
        val file = opened.remove(uri) ?: return null
        opened[uri] = file
        return file.dup()
    }

    @Synchronized
    private fun keep(uri: Uri, file: ParcelFileDescriptor): ParcelFileDescriptor {
        if (isClosed) return file
        val copy = file.dup()
        opened.put(uri, file)?.close()
        if (opened.size > MAX_OPEN) opened.remove(opened.keys.first())?.close()
        return copy
    }

    @Synchronized
    override fun close() {
        isClosed = true
        opened.values.forEach { it.close() }
        opened.clear()
    }

    private companion object {
        const val READ = "r"
        const val MAX_OPEN = 8
    }
}

package io.github.hlgaukll.lazycontrol.content

import android.content.ContentResolver
import android.content.ContentUris
import android.content.ContentValues
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.StatFs
import android.provider.MediaStore
import android.provider.MediaStore.MediaColumns
import android.webkit.MimeTypeMap
import io.github.hlgaukll.lazycontrol.files.PendingFile
import io.github.hlgaukll.lazycontrol.files.ReceivingFolder
import java.io.File
import java.io.IOException

class DownloadFolder(private val resolver: ContentResolver, private val storage: File, private val ownPackage: String) : ReceivingFolder {
    private val collection = MediaStore.Downloads.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY)

    override val maxNameBytes: Int get() = MAX_NAME_BYTES

    override suspend fun freeSpace(): Long = onStorage { StatFs(storage.path).availableBytes }

    override suspend fun isTaken(name: String): Boolean = onStorage { fileOf(name).exists() || hasEntry(name) }

    override suspend fun create(path: String, size: Long, modified: Long): PendingFile = onStorage {
        val place = ReceivedPath(path)
        val values = ContentValues().apply {
            put(MediaColumns.DISPLAY_NAME, place.name)
            put(MediaColumns.RELATIVE_PATH, place.folder)
            put(MediaColumns.MIME_TYPE, MimeTypeMap.getSingleton().getMimeTypeFromExtension(place.extension) ?: UNKNOWN_TYPE)
            put(MediaColumns.IS_PENDING, 1)
        }
        val address = resolver.insert(collection, values) ?: throw IOException("The file cannot be created.")
        val file = orNull { resolver.openFileDescriptor(address, READ_AND_WRITE) }
        if (file == null) {
            resolver.delete(address, null, null)
            throw IOException("The file cannot be opened.")
        }
        DownloadFile(resolver, address, file, fileOf(path), modified)
    }

    override suspend fun createFolder(path: String): Unit = onStorage {
        val folder = fileOf(path)
        if (!folder.mkdirs() && !folder.isDirectory) throw IOException("The folder cannot be created.")
    }

    override suspend fun deleteForgotten(): Unit = onStorage {
        for (address in forgotten()) resolver.delete(address, null, null)
    }

    private fun fileOf(path: String) = File(storage, ReceivedPath.ROOT + path)

    private fun hasEntry(name: String): Boolean {
        val exact = ReceivedPath.exactly(name)
        val selection = "(${MediaColumns.RELATIVE_PATH} = ? AND ${MediaColumns.DISPLAY_NAME} LIKE ? ESCAPE '\\')" +
            " OR ${MediaColumns.RELATIVE_PATH} LIKE ? ESCAPE '\\'"
        val values = arrayOf(ReceivedPath.ROOT, exact, "${ReceivedPath.ROOT}$exact/%")
        return resolver.query(collection, idColumn, selection, values, null)?.use { it.moveToFirst() } == true
    }

    private fun forgotten(): List<Uri> {
        val selection = "${MediaColumns.IS_PENDING} = 1 AND ${MediaColumns.OWNER_PACKAGE_NAME} = ?"
        val values = arrayOf(ownPackage)
        val rows = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            val query = Bundle().apply {
                putString(ContentResolver.QUERY_ARG_SQL_SELECTION, selection)
                putStringArray(ContentResolver.QUERY_ARG_SQL_SELECTION_ARGS, values)
                putInt(MediaStore.QUERY_ARG_MATCH_PENDING, MediaStore.MATCH_ONLY)
            }
            resolver.query(collection, idColumn, query, null)
        } else {
            val withPending = collection.buildUpon().appendQueryParameter(INCLUDE_PENDING, "1").build()
            resolver.query(withPending, idColumn, selection, values, null)
        }
        return rows?.use {
            buildList { while (it.moveToNext()) add(ContentUris.withAppendedId(collection, it.getLong(0))) }
        }.orEmpty()
    }

    private companion object {
        const val MAX_NAME_BYTES = 230
        const val UNKNOWN_TYPE = "application/octet-stream"
        const val READ_AND_WRITE = "rw"
        const val INCLUDE_PENDING = "includePending"
        val idColumn = arrayOf(MediaColumns._ID)
    }
}

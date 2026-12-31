package io.github.hlgaukll.lazycontrol.clip

import android.content.ContentProvider
import android.content.ContentValues
import android.content.Context
import android.database.Cursor
import android.database.MatrixCursor
import android.net.Uri
import android.os.Handler
import android.os.HandlerThread
import android.os.ParcelFileDescriptor
import android.os.ProxyFileDescriptorCallback
import android.os.storage.StorageManager
import android.provider.OpenableColumns
import io.github.hlgaukll.lazycontrol.LazyControlApplication
import java.io.FileNotFoundException
import java.io.IOException

class PictureProvider : ContentProvider() {
    private class Served(private val png: ByteArray) : ProxyFileDescriptorCallback() {
        override fun onGetSize(): Long = png.size.toLong()

        override fun onRead(offset: Long, size: Int, data: ByteArray): Int {
            if (offset >= png.size) return 0
            val count = minOf(size, png.size - offset.toInt())
            png.copyInto(data, 0, offset.toInt(), offset.toInt() + count)
            return count
        }

        override fun onRelease() = Unit
    }

    private val handler by lazy { Handler(HandlerThread("picture").apply { start() }.looper) }

    override fun onCreate(): Boolean = true

    override fun getType(uri: Uri): String = TYPE

    override fun openFile(uri: Uri, mode: String): ParcelFileDescriptor {
        val png = pictureOf(uri)
        val storage = context?.getSystemService(StorageManager::class.java)
        if (mode != READ || png == null || storage == null) throw FileNotFoundException("There is no such picture.")
        return try {
            storage.openProxyFileDescriptor(ParcelFileDescriptor.MODE_READ_ONLY, Served(png), handler)
        } catch (_: IOException) {
            throw FileNotFoundException("The picture cannot be opened.")
        }
    }

    override fun query(uri: Uri, projection: Array<String>?, selection: String?, selectionArgs: Array<String>?, sortOrder: String?): Cursor {
        val columns = projection ?: arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE)
        val rows = MatrixCursor(columns)
        val png = pictureOf(uri) ?: return rows
        val row = rows.newRow()
        for (column in columns) {
            when (column) {
                OpenableColumns.DISPLAY_NAME -> row.add(column, NAME)
                OpenableColumns.SIZE -> row.add(column, png.size)
            }
        }
        return rows
    }

    override fun insert(uri: Uri, values: ContentValues?): Uri? = null

    override fun delete(uri: Uri, selection: String?, selectionArgs: Array<String>?): Int = 0

    override fun update(uri: Uri, values: ContentValues?, selection: String?, selectionArgs: Array<String>?): Int = 0

    private fun pictureOf(uri: Uri): ByteArray? = (context?.applicationContext as? LazyControlApplication)?.pictures?.find(uri.lastPathSegment)

    companion object {
        const val TYPE = "image/png"
        private const val READ = "r"
        private const val NAME = "clipboard.png"

        fun addressOf(context: Context, key: String): Uri =
            Uri.Builder().scheme("content").authority("${context.packageName}.pictures").appendPath(key).build()
    }
}

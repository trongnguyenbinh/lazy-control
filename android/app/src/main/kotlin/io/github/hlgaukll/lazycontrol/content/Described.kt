package io.github.hlgaukll.lazycontrol.content

import android.database.Cursor
import android.provider.DocumentsContract.Document
import android.provider.MediaStore.MediaColumns
import android.provider.OpenableColumns

internal class Described(val name: String?, val size: Long?, val modified: Long?, val isFolder: Boolean) {
    companion object {
        private const val MILLISECONDS = 1000

        fun read(row: Cursor): Described {
            val flags = number(row, Document.COLUMN_FLAGS) ?: 0
            val isVirtual = flags and Document.FLAG_VIRTUAL_DOCUMENT.toLong() != 0L
            val size = number(row, OpenableColumns.SIZE)?.takeIf { it >= 0 && !isVirtual }
            val modified = number(row, Document.COLUMN_LAST_MODIFIED) ?: number(row, MediaColumns.DATE_MODIFIED)?.times(MILLISECONDS)
            val isFolder = text(row, Document.COLUMN_MIME_TYPE) == Document.MIME_TYPE_DIR
            return Described(text(row, OpenableColumns.DISPLAY_NAME), size, modified?.takeIf { it > 0 }, isFolder)
        }

        private fun text(row: Cursor, column: String): String? {
            val index = row.getColumnIndex(column)
            return if (index < 0) null else row.getString(index)
        }

        private fun number(row: Cursor, column: String): Long? {
            val index = row.getColumnIndex(column)
            return if (index < 0 || row.isNull(index)) null else row.getLong(index)
        }
    }
}

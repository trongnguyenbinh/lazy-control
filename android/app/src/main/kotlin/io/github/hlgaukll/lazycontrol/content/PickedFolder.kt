package io.github.hlgaukll.lazycontrol.content

import android.content.ContentResolver
import android.net.Uri
import android.provider.DocumentsContract
import android.provider.DocumentsContract.Document
import io.github.hlgaukll.lazycontrol.files.FileList
import io.github.hlgaukll.lazycontrol.files.FileSource
import io.github.hlgaukll.lazycontrol.files.FileStamp
import io.github.hlgaukll.lazycontrol.files.SourceEntry
import java.io.IOException
import java.nio.ByteBuffer

class PickedFolder private constructor(private val resolver: ContentResolver, private val tree: Uri, override val name: String) :
    FileSource {
    private val reader = ContentReader(resolver)

    @Volatile
    private var addresses = emptyList<Uri>()

    override val count: Int get() = 1

    override suspend fun list(): List<SourceEntry> = onStorage {
        val entries = mutableListOf(SourceEntry(name, true, null, null))
        val found = mutableListOf(rootOf(tree))
        val folders = ArrayDeque(listOf(0))
        while (folders.isNotEmpty() && entries.size <= FileList.MAX_ITEMS) {
            val folder = folders.removeFirst()
            for ((address, item) in childrenOf(found[folder])) {
                if (item.isFolder) folders += entries.size
                val size = if (item.isFolder) null else item.size?.takeIf { reader.canSeek(address) }
                entries += SourceEntry(item.name, item.isFolder, size, item.modified, folder)
                found += address
            }
        }
        addresses = found
        entries
    }

    override suspend fun stampOf(entry: Int): FileStamp = onStorage { reader.stamp(addresses[entry]) }

    override suspend fun read(entry: Int, position: Long, target: ByteBuffer) = onStorage { reader.read(addresses[entry], position, target) }

    override fun close() = reader.close()

    private fun childrenOf(folder: Uri): List<Pair<Uri, Described>> {
        val children = DocumentsContract.buildChildDocumentsUriUsingTree(tree, DocumentsContract.getDocumentId(folder))
        val rows = resolver.query(children, columns, null, null, null) ?: throw IOException("The folder cannot be read.")
        return rows.use {
            val id = it.getColumnIndexOrThrow(Document.COLUMN_DOCUMENT_ID)
            buildList {
                while (it.moveToNext()) add(DocumentsContract.buildDocumentUriUsingTree(tree, it.getString(id)) to Described.read(it))
            }
        }
    }

    companion object {
        private val columns = arrayOf(
            Document.COLUMN_DOCUMENT_ID,
            Document.COLUMN_DISPLAY_NAME,
            Document.COLUMN_SIZE,
            Document.COLUMN_LAST_MODIFIED,
            Document.COLUMN_MIME_TYPE,
            Document.COLUMN_FLAGS
        )

        suspend fun of(resolver: ContentResolver, tree: Uri): PickedFolder = onStorage {
            val name = resolver.query(rootOf(tree), arrayOf(Document.COLUMN_DISPLAY_NAME), null, null, null)?.use {
                if (it.moveToFirst()) it.getString(0) else null
            }
            PickedFolder(resolver, tree, name.orEmpty())
        }

        private fun rootOf(tree: Uri) = DocumentsContract.buildDocumentUriUsingTree(tree, DocumentsContract.getTreeDocumentId(tree))
    }
}

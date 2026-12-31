package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.refuse
import java.io.IOException
import java.nio.ByteBuffer
import kotlinx.coroutines.CancellationException

internal class SentFiles private constructor(private val source: FileSource, private val entries: List<SourceEntry>, private val date: Long) {
    private val list = FileList()
    private val entryOfItem = mutableListOf<Int>()
    private val leftOutNames = mutableListOf<String>()

    val leftOut: List<String> get() = leftOutNames
    val totalSize: Long get() = list.totalSize
    val isEmpty: Boolean get() = list.items.isEmpty()

    fun pageOf(request: ListRequest): ItemsPage {
        val rest = list.items.drop(request.from)
        var size = PAGE_RESERVE
        val page = rest.takeWhile {
            size += it.toJson().toString().encodeToByteArray().size + SEPARATOR_SIZE
            size <= ItemsPage.MAX_SIZE
        }
        return ItemsPage(request.request, page, page.size < rest.size)
    }

    fun check(request: ReadRequest) {
        val item = list.items.getOrNull(request.item)
        if (item == null || !item.holds(request.position, request.length)) refuse("The piece is outside the file.")
    }

    suspend fun read(request: ReadRequest): ReadResult {
        val entry = entryOfItem[request.item]
        try {
            if (source.stampOf(entry) != stampOf(entries[entry])) return ReadResult.Failed(ReadFailureReason.CHANGED)
            val content = ByteBuffer.allocate(request.length)
            source.read(entry, request.position, content)
            if (content.hasRemaining()) return ReadResult.Failed(ReadFailureReason.CHANGED)
            content.flip()
            return ReadResult.Content(content)
        } catch (_: IOException) {
            return ReadResult.Failed(ReadFailureReason.UNREADABLE)
        } catch (error: CancellationException) {
            throw error
        } catch (_: RuntimeException) {
            return ReadResult.Failed(ReadFailureReason.UNREADABLE)
        }
    }

    private fun stampOf(entry: SourceEntry) = FileStamp(entry.size ?: 0, entry.modified)

    private fun addAll() {
        val paths = SentPaths()
        val folders = HashMap<Int, SentFolder>()
        entries.forEachIndexed { index, entry ->
            val parent = if (entry.folder == null) SentFolder.ROOT else folders[entry.folder] ?: SentFolder.LEFT_OUT
            val path = when {
                entry.isFolder -> paths.addFolder(entry.name, parent).also { folders[index] = it }.path
                entry.size == null || entry.size < 0 -> null
                else -> paths.addFile(entry.name, parent)
            }
            if (path != null && list.add(itemOf(entry, path))) {
                entryOfItem += index
            } else {
                folders[index] = SentFolder.LEFT_OUT
                leftOutNames += entry.name.orEmpty()
            }
        }
    }

    private fun itemOf(entry: SourceEntry, path: String) =
        FileItem(path, if (entry.isFolder) null else entry.size, (entry.modified ?: date).coerceIn(0, LATEST_TIME))

    companion object {
        private const val PAGE_RESERVE = 256
        private const val SEPARATOR_SIZE = 1
        private const val LATEST_TIME = 253_402_300_799_999

        suspend fun of(source: FileSource, date: Long): SentFiles = SentFiles(source, entriesOf(source), date).apply { addAll() }

        private suspend fun entriesOf(source: FileSource): List<SourceEntry> = try {
            source.list()
        } catch (_: IOException) {
            emptyList()
        } catch (error: CancellationException) {
            throw error
        } catch (_: RuntimeException) {
            emptyList()
        }
    }
}

internal sealed interface ReadResult {
    class Content(val content: ByteBuffer) : ReadResult

    class Failed(val reason: ReadFailureReason) : ReadResult
}

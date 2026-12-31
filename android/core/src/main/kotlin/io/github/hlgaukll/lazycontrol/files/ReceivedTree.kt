package io.github.hlgaukll.lazycontrol.files

import java.io.IOException
import java.util.concurrent.atomic.AtomicInteger
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.withContext

internal class ReceivedTree(
    private val list: FileList,
    private val folder: ReceivingFolder,
    private val chosenNames: FreeNames,
    private val missing: (String) -> Unit
) {
    private val innerNames = FreeNames(folder.maxNameBytes)
    private val paths = HashMap<String, String>()
    private val files = mutableListOf<ReceivedFile>()
    private val taken = mutableListOf<String>()
    private val incomplete = AtomicInteger(list.items.count { !it.isFolder })
    private val filled = list.items.mapNotNull { FilePaths.parentOf(FilePaths.withoutCase(it.path)) }.toSet()

    suspend fun add(index: Int): ReceivedFile? {
        val item = list.items[index]
        val path = pathFor(item)
        if (item.isFolder) {
            paths[FilePaths.withoutCase(item.path)] = path
            return null
        }
        val isInFolder = FilePaths.parentOf(item.path) != null
        return ReceivedFile(index, item, path, folder, missing) { incomplete.decrementAndGet() == 0 || isInFolder }.also(files::add)
    }

    suspend fun publish(): Boolean = withContext(NonCancellable) {
        files.forEach { it.publish() }
        list.items.filter { it.isFolder && FilePaths.withoutCase(it.path) !in filled }.forEach { createEmpty(it) }
        files.none { it.isMissing }
    }

    suspend fun discard() = withContext(NonCancellable) {
        files.forEach { it.discard() }
        taken.forEach { chosenNames.release(it) }
    }

    private suspend fun pathFor(item: FileItem): String {
        val parent = FilePaths.parentOf(item.path) ?: return withContext(NonCancellable) {
            chosenNames.take("", item.path, item.isFolder).also(taken::add)
        }
        val prefix = paths.getValue(FilePaths.withoutCase(parent)) + FilePaths.SEPARATOR
        return innerNames.take(prefix, item.path.substringAfterLast(FilePaths.SEPARATOR), item.isFolder)
    }

    private suspend fun createEmpty(item: FileItem) {
        try {
            folder.createFolder(paths.getValue(FilePaths.withoutCase(item.path)))
        } catch (_: IOException) {
            missing(item.path)
        } catch (_: RuntimeException) {
            missing(item.path)
        }
    }
}

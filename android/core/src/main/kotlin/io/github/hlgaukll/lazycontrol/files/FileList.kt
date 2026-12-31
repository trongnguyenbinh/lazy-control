package io.github.hlgaukll.lazycontrol.files

class FileList {
    private val added = mutableListOf<FileItem>()
    private val folderByPath = HashMap<String, Boolean>()

    val items: List<FileItem> get() = added

    var totalSize = 0L
        private set

    fun add(item: FileItem): Boolean {
        val size = item.size ?: 0
        if (added.size == MAX_ITEMS || size > Long.MAX_VALUE - totalSize || !FilePaths.isAllowed(item.path)) return false
        val path = FilePaths.withoutCase(item.path)
        val parent = FilePaths.parentOf(path)
        if (path in folderByPath || (parent != null && folderByPath[parent] != true)) return false
        folderByPath[path] = item.isFolder
        added += item
        totalSize += size
        return true
    }

    companion object {
        const val MAX_ITEMS = 100_000
    }
}

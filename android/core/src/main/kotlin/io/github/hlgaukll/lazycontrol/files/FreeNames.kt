package io.github.hlgaukll.lazycontrol.files

import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

internal class FreeNames(private val maxBytes: Int, private val isTaken: suspend (String) -> Boolean = { false }) {
    private val turn = Mutex()
    private val used = HashSet<String>()
    private val nextNumbers = HashMap<String, Int>()

    suspend fun take(prefix: String, name: String, isFolder: Boolean): String = turn.withLock {
        val extension = if (isFolder) "" else extensionOf(name)
        val stem = name.dropLast(extension.length)
        val first = prefix + shorten(stem, extension)
        val key = FilePaths.withoutCase(first)
        var path = first
        var number = nextNumbers[key] ?: FIRST_NUMBER
        while (FilePaths.withoutCase(path) in used || isTaken(path)) {
            path = prefix + shorten(stem, " ($number)$extension")
            number++
        }
        nextNumbers[key] = number
        used += FilePaths.withoutCase(path)
        path
    }

    suspend fun release(path: String) = turn.withLock {
        used -= FilePaths.withoutCase(path)
        if (used.isEmpty()) nextNumbers.clear()
    }

    private fun extensionOf(name: String): String {
        val start = name.lastIndexOf('.')
        return if (start > 0 && name.length - start <= MAX_EXTENSION) name.substring(start) else ""
    }

    private fun shorten(stem: String, ending: String): String {
        val room = maxBytes - ending.encodeToByteArray().size
        if (stem.encodeToByteArray().size <= room) return stem + ending
        var bytes = 0
        var end = 0
        while (end < stem.length) {
            val codePoint = stem.codePointAt(end)
            bytes += String(Character.toChars(codePoint)).encodeToByteArray().size
            if (bytes > room) break
            end += Character.charCount(codePoint)
        }
        return stem.take(end).trimEnd(' ', '.').ifEmpty { NO_NAME } + ending
    }

    private companion object {
        const val NO_NAME = "_"
        const val FIRST_NUMBER = 2
        const val MAX_EXTENSION = 32
    }
}

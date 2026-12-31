package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Unicode

class SentPaths {
    private val used = HashSet<String>()
    private val nextNumbers = HashMap<String, Int>()

    fun addFile(name: String?, folder: SentFolder = SentFolder.ROOT): String? {
        val part = replaceForbidden(name.orEmpty())
        return add(part, extensionOf(part), folder)
    }

    fun addFolder(name: String?, parent: SentFolder = SentFolder.ROOT): SentFolder =
        add(replaceForbidden(name.orEmpty()), "", parent)?.let(SentFolder::at) ?: SentFolder.LEFT_OUT

    private fun add(part: String, extension: String, folder: SentFolder): String? {
        val prefix = folder.prefix ?: return null
        val stem = part.dropLast(extension.length)
        val first = prefix + shorten(stem, extension)
        val key = FilePaths.withoutCase(first)
        var path = first
        var number = nextNumbers[key] ?: FIRST_NUMBER
        while (FilePaths.withoutCase(path) in used) {
            path = prefix + shorten(stem, " ($number)$extension")
            number++
        }
        if (!FilePaths.fits(path)) return null
        nextNumbers[key] = number
        used += FilePaths.withoutCase(path)
        return path
    }

    private fun replaceForbidden(name: String): String {
        if (name.isEmpty()) return NO_NAME
        val replaced = name.mapIndexed { index, char ->
            if (FilePaths.isForbidden(char) || Unicode.isLoneSurrogate(name, index)) REPLACEMENT else char
        }.joinToString("")
        val ended = replaceForbiddenEnd(replaced)
        return if (FilePaths.isReserved(ended)) REPLACEMENT + ended else ended
    }

    private fun replaceForbiddenEnd(part: String) =
        if (FilePaths.isForbiddenEnd(part.last())) part.dropLast(1) + REPLACEMENT else part

    private fun extensionOf(part: String): String {
        val start = part.lastIndexOf('.')
        return if (start > 0 && part.length - start <= MAX_EXTENSION) part.substring(start) else ""
    }

    private fun shorten(stem: String, ending: String): String {
        val part = cut(stem, ending)
        return if (FilePaths.isAllowed(part)) part else cut(REPLACEMENT + stem, ending)
    }

    private fun cut(stem: String, ending: String) =
        replaceForbiddenEnd(Unicode.cut(stem, FilePaths.MAX_PART - ending.length) + ending)

    private companion object {
        const val NO_NAME = "file"
        const val REPLACEMENT = '_'
        const val FIRST_NUMBER = 2
        const val MAX_EXTENSION = 32
    }
}

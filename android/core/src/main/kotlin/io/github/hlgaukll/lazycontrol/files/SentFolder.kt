package io.github.hlgaukll.lazycontrol.files

class SentFolder private constructor(internal val prefix: String?) {
    val path: String? get() = prefix?.removeSuffix(FilePaths.SEPARATOR.toString())

    companion object {
        val ROOT = SentFolder("")
        internal val LEFT_OUT = SentFolder(null)

        internal fun at(path: String) = SentFolder(path + FilePaths.SEPARATOR)
    }
}

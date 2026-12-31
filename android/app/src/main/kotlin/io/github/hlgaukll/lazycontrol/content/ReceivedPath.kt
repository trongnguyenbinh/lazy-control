package io.github.hlgaukll.lazycontrol.content

internal class ReceivedPath(path: String) {
    val name: String = path.substringAfterLast(SEPARATOR)
    val folder: String = ROOT + path.dropLast(name.length)
    val extension: String = name.substringAfterLast('.', "").lowercase()

    companion object {
        const val ROOT = "Download/Lazy Control/"
        private const val SEPARATOR = '/'
        private const val ESCAPE = '\\'
        private const val WILDCARDS = "%_\\"

        fun exactly(text: String): String = buildString {
            for (char in text) {
                if (char in WILDCARDS) append(ESCAPE)
                append(char)
            }
        }
    }
}

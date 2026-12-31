package io.github.hlgaukll.lazycontrol.files

object FilePaths {
    internal const val SEPARATOR = '/'
    internal const val MAX_PART = 255
    private const val MAX_PATH = 1024
    private const val FORBIDDEN = "\\:*?\"<>|"
    private const val FORBIDDEN_ENDS = ". "
    private const val DOTLESS_I = 0x131
    private const val LONG_S = 0x17F
    private val withoutUpperCase = setOf(DOTLESS_I, LONG_S)
    private val reserved = setOf("CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$") +
        "0123456789\u00B9\u00B2\u00B3".flatMap { listOf("COM$it", "LPT$it") }

    fun isAllowed(path: String): Boolean = fits(path) && path.split(SEPARATOR).all(::isAllowedPart)

    internal fun fits(path: String): Boolean = path.length <= MAX_PATH

    internal fun parentOf(path: String): String? = path.substringBeforeLast(SEPARATOR, "").ifEmpty { null }

    internal fun isForbidden(char: Char): Boolean = char == SEPARATOR || char in FORBIDDEN || char.isISOControl()

    internal fun isForbiddenEnd(char: Char): Boolean = char in FORBIDDEN_ENDS

    internal fun isReserved(part: String): Boolean = withoutCase(part.substringBefore('.').trimEnd(' ')) in reserved

    internal fun withoutCase(path: String): String = buildString(path.length) {
        var index = 0
        while (index < path.length) {
            val codePoint = path.codePointAt(index)
            appendCodePoint(if (codePoint in withoutUpperCase) codePoint else Character.toUpperCase(codePoint))
            index += Character.charCount(codePoint)
        }
    }

    private fun isAllowedPart(part: String) =
        part.length in 1..MAX_PART && !isForbiddenEnd(part.last()) && part.none(::isForbidden) && !isReserved(part)
}

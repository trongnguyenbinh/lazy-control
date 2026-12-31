package io.github.hlgaukll.lazycontrol.pages

internal data class MissingNames(val shown: String, val others: Int) {
    companion object {
        private const val MAX_SHOWN = 5
        private const val NO_NAME = "?"

        fun of(names: List<String>): MissingNames {
            val shown = names.take(MAX_SHOWN)
            return MissingNames(shown.joinToString { it.ifBlank { NO_NAME } }, names.size - shown.size)
        }
    }
}

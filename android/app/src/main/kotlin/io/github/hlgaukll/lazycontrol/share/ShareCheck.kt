package io.github.hlgaukll.lazycontrol.share

class ShareCheck private constructor(private val ownAuthorities: Set<String>) {
    fun accepts(scheme: String?, authority: String?): Boolean =
        scheme == CONTENT && !authority.isNullOrEmpty() && authority.substringAfterLast(USER_END).lowercase() !in ownAuthorities

    companion object {
        private const val CONTENT = "content"
        private const val USER_END = '@'
        private const val SEPARATOR = ';'

        fun against(declared: List<String?>) =
            ShareCheck(declared.flatMap { it.orEmpty().lowercase().split(SEPARATOR) }.filter { it.isNotEmpty() }.toSet())
    }
}

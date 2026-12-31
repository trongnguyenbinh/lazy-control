package io.github.hlgaukll.lazycontrol.notices

class PostingApps {
    private val seen = LinkedHashSet<String>()

    val ids: Set<String> @Synchronized get() = seen.toSet()

    @Synchronized
    fun add(appId: String) {
        seen += appId
    }
}

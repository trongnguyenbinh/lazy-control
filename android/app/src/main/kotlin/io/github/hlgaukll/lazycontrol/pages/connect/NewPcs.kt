package io.github.hlgaukll.lazycontrol.pages.connect

internal class NewPcs {
    private var known = emptySet<String>()

    fun next(ids: Set<String>, wasPairing: Boolean): String? {
        val added = ids - known
        known = ids
        return if (wasPairing) added.firstOrNull() else null
    }
}

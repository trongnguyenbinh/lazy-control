package io.github.hlgaukll.lazycontrol.pages.notices

import io.github.hlgaukll.lazycontrol.notices.InstalledApp

data class AppRow(val id: String, val name: String, val isSent: Boolean) {
    override fun toString() = "AppRow"

    companion object {
        fun of(installed: List<InstalledApp>, hidden: Map<String, String>): List<AppRow> {
            val ids = installed.map { it.id }.toSet()
            val gone = hidden.filterKeys { it !in ids }.map { (id, name) -> InstalledApp(id, name) }
            return (installed + gone).sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { it.name }).map { AppRow(it.id, it.name, it.id !in hidden) }
        }
    }
}

interface AppsActions {
    fun load()

    fun send(app: AppRow, isSent: Boolean)
}

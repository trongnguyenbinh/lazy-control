package io.github.hlgaukll.lazycontrol.files

internal class ShelfEntry(val number: Int, val pcId: String, val offer: Offer) {
    var wasAllowed = false
    var isConfirmed = true
    var isOpen = true
}

internal class PcShelf {
    private val entries = mutableListOf<ShelfEntry>()

    val open: List<ShelfEntry> get() = entries.filter { it.isOpen }

    fun openOf(pcId: String): List<ShelfEntry> = entries.filter { it.isOpen && it.pcId == pcId }

    fun unconfirmed(pcId: String): List<ShelfEntry> = openOf(pcId).filter { !it.isConfirmed }

    fun find(pcId: String, id: String): ShelfEntry? = entries.find { it.pcId == pcId && it.offer.id == id }

    fun openNumbered(number: Int): ShelfEntry? = entries.find { it.isOpen && it.number == number }

    fun add(entry: ShelfEntry) {
        if (openOf(entry.pcId).size >= Exchanges.MAX_OPEN) return
        entries += entry
        if (entries.count { !it.isOpen } > MAX_ENDED) entries.remove(entries.first { !it.isOpen })
    }

    private companion object {
        const val MAX_ENDED = 1000
    }
}

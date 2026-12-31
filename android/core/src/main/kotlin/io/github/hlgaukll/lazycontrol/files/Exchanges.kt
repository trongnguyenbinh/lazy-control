package io.github.hlgaukll.lazycontrol.files

internal class Exchanges {
    private val all = mutableListOf<Exchange>()
    private var lastNumber = 0

    val shown: List<Exchange> get() = all.filter { !it.isHidden }.asReversed()
    val open: List<Exchange> get() = all.filter { it.isOpen }

    fun nextNumber(): Int = ++lastNumber

    fun add(exchange: Exchange) {
        all += exchange
        if (all.count { !it.isOpen } > MAX_ENDED) all.remove(all.first { !it.isOpen })
    }

    fun find(number: Int): Exchange? = all.find { it.number == number }

    fun openWith(pcId: String): List<Exchange> = all.filter { it.isOpen && it.pcId == pcId }

    fun openWith(pcId: String, id: String): Exchange? = all.find { it.isOpen && it.pcId == pcId && it.id == id }

    fun sent(pcId: String, id: String): OutgoingFiles? =
        all.filterIsInstance<OutgoingFiles>().find { it.pcId == pcId && it.id == id }

    fun unconfirmed(pcId: String): List<IncomingFiles> = openWith(pcId).filterIsInstance<IncomingFiles>().filter { !it.isConfirmed }

    fun received(pcId: String, id: String): IncomingFiles? =
        all.filterIsInstance<IncomingFiles>().find { !it.isFromShelf && it.pcId == pcId && it.id == id }

    companion object {
        const val MAX_OPEN = 100
        private const val MAX_ENDED = 1000
    }
}

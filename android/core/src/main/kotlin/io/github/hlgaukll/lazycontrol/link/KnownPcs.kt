package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

internal class KnownPcs(private val store: PcStore, private val events: LinkEvents) {
    private val list = MutableStateFlow(store.load())

    val all: StateFlow<List<KnownPc>> = list.asStateFlow()

    fun find(id: String): KnownPc? = list.value.find { it.id == id }

    fun update(id: String, change: (KnownPc) -> KnownPc) = change(id) { it?.let(change) }

    fun remove(id: String) = change(id) { null }

    fun paired(id: String, hello: Hello, address: PcAddress) =
        change(id) { (it ?: KnownPc(id, hello.name)).seenAs(hello).reachedAt(address) }

    fun met(id: String, hello: Hello, address: PcAddress? = null) {
        try {
            update(id) { pc -> pc.seenAs(hello).let { if (address == null) it else it.reachedAt(address) } }
        } catch (error: IOException) {
            events.failed(error)
        }
    }

    @Synchronized
    private fun change(id: String, change: (KnownPc?) -> KnownPc?) {
        val old = find(id)
        val new = change(old)
        if (new == old) return
        val others = list.value.filter { it.id != id }
        val pcs = if (new == null) others else others + new
        store.save(pcs)
        list.value = pcs
    }
}

package io.github.hlgaukll.lazycontrol.link

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

internal class Appearance(val number: Int, val address: PcAddress)

internal class NearbyList(private val ownId: String, private val clock: Clock) {
    private class Heard(val pc: NearbyPc, val at: Long)

    private inner class Entry {
        private var direct: Heard? = null
        private var usual: Heard? = null

        val shown: NearbyPc? get() = (direct ?: usual)?.pc
        var appearance: Appearance? = null
            private set

        fun hear(heard: Heard, isDirect: Boolean) {
            if (isDirect) direct = heard else usual = heard
            showAddress()
        }

        fun expire(until: Long) {
            direct = direct?.takeIf { it.at > until }
            usual = usual?.takeIf { it.at > until }
            showAddress()
        }

        private fun showAddress() {
            val address = shown?.address
            if (appearance?.address != address) appearance = address?.let { Appearance(++lastNumber, it) }
        }
    }

    private val heard = HashMap<String, Entry>()
    private val list = MutableStateFlow(emptyList<NearbyPc>())
    private val appeared = MutableStateFlow(emptyMap<String, Appearance>())
    private var lastNumber = 0

    val all: StateFlow<List<NearbyPc>> = list.asStateFlow()
    val appearances: StateFlow<Map<String, Appearance>> = appeared.asStateFlow()

    fun find(id: String): NearbyPc? = list.value.find { it.id == id }

    @Synchronized
    fun hear(announcement: Announcement, host: String, isDirect: Boolean = false) {
        val id = announcement.id
        if (id == ownId || (id !in heard && heard.size == MAX_COUNT)) return
        val pc = NearbyPc(id, announcement.name, announcement.kind, PcAddress(host, announcement.port))
        heard.getOrPut(id) { Entry() }.hear(Heard(pc, clock.milliseconds()), isDirect)
        publish()
    }

    @Synchronized
    fun expire(age: Long) {
        val until = clock.milliseconds() - age
        heard.values.forEach { it.expire(until) }
        heard.values.removeAll { it.shown == null }
        publish()
    }

    @Synchronized
    fun clear() {
        heard.clear()
        publish()
    }

    private fun publish() {
        list.value = heard.values.mapNotNull { it.shown }.sortedWith(compareBy(NearbyPc::name, NearbyPc::id))
        appeared.value = heard.mapNotNull { (id, entry) -> entry.appearance?.let { id to it } }.toMap()
    }

    private companion object {
        const val MAX_COUNT = 64
    }
}

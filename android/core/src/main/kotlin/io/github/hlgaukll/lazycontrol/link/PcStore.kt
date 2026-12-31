package io.github.hlgaukll.lazycontrol.link

interface PcStore {
    fun load(): List<KnownPc>

    fun save(pcs: List<KnownPc>)
}

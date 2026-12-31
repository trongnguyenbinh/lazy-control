package io.github.hlgaukll.lazycontrol.network

internal object Networks {
    fun <N> chosen(all: Map<N, NetworkFacts>): N? {
        val usable = all.entries.filter { it.value.link != null && !it.value.isTether }
        return (usable.find { it.value.isEthernet } ?: usable.firstOrNull())?.key
    }

    fun taken(all: Collection<NetworkFacts>): Set<String> = all.filter { !it.isTether }.mapNotNull { it.link?.interfaceName }.toSet()

    fun <N> addressesBeside(chosen: N?, all: Map<N, NetworkFacts>): List<InterfaceAddressFacts> =
        all.filter { (network, facts) -> network != chosen && !facts.isTether }.values.flatMap { it.link?.addresses.orEmpty() }
}

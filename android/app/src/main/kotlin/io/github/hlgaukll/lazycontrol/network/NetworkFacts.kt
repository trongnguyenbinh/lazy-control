package io.github.hlgaukll.lazycontrol.network

internal data class LinkFacts(val interfaceName: String?, val addresses: List<InterfaceAddressFacts>)

internal data class NetworkFacts(val isEthernet: Boolean = false, val isTether: Boolean = false, val link: LinkFacts? = null)

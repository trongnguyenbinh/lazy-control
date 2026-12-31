package io.github.hlgaukll.lazycontrol.network

import android.net.ConnectivityManager
import android.net.LinkProperties
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import android.os.Build
import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Origin
import java.net.InetAddress
import java.net.NetworkInterface
import java.net.SocketException
import java.util.concurrent.CopyOnWriteArrayList
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.map

class LocalNetwork(private val manager: ConnectivityManager, clock: Clock) {
    private inner class Watcher(private val networks: MutableMap<Network, NetworkFacts>) : ConnectivityManager.NetworkCallback() {
        override fun onCapabilitiesChanged(network: Network, networkCapabilities: NetworkCapabilities) = change {
            networks[network] = of(network).copy(
                isEthernet = networkCapabilities.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET),
                isTether = Build.VERSION.SDK_INT >= Build.VERSION_CODES.VANILLA_ICE_CREAM &&
                    networkCapabilities.hasCapability(NetworkCapabilities.NET_CAPABILITY_LOCAL_NETWORK)
            )
        }

        override fun onLinkPropertiesChanged(network: Network, linkProperties: LinkProperties) = change {
            val addresses = linkProperties.linkAddresses.map { InterfaceAddressFacts(it.address, it.prefixLength) }
            networks[network] = of(network).copy(link = LinkFacts(linkProperties.interfaceName, addresses))
        }

        override fun onLost(network: Network) = change { networks.remove(network) }

        private fun of(network: Network) = networks[network] ?: NetworkFacts()
    }

    private val found = LinkedHashMap<Network, NetworkFacts>()
    private val everyNetwork = LinkedHashMap<Network, NetworkFacts>()
    private val chosen = MutableStateFlow<Network?>(null)
    private val tethers = MutableStateFlow(emptyList<Tether>())
    private val settled = SettledTethers(clock)
    private val listeners = CopyOnWriteArrayList<() -> Unit>()

    val current: StateFlow<Network?> = chosen.asStateFlow()
    val isThere: Flow<Boolean> = combine(chosen, tethers) { network, tethers -> network != null || tethers.isNotEmpty() }

    val tetherAddresses: Flow<List<String>> = tethers.map { all -> all.map { it.address.hostAddress.orEmpty() } }
    val hasTether: Boolean get() = tethers.value.isNotEmpty()
    val isUsable: Boolean get() = chosen.value != null || hasTether

    fun watch() {
        val local = NetworkRequest.Builder()
            .addTransportType(NetworkCapabilities.TRANSPORT_WIFI)
            .addTransportType(NetworkCapabilities.TRANSPORT_ETHERNET)
            .removeCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET)
            .build()
        val every = NetworkRequest.Builder()
            .removeCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET)
            .removeCapability(NetworkCapabilities.NET_CAPABILITY_NOT_RESTRICTED)
            .removeCapability(NetworkCapabilities.NET_CAPABILITY_TRUSTED)
            .removeCapability(NetworkCapabilities.NET_CAPABILITY_NOT_VPN)
            .build()
        manager.registerNetworkCallback(local, Watcher(found))
        manager.registerNetworkCallback(every, Watcher(everyNetwork))
    }

    fun whenChanged(action: () -> Unit) {
        listeners += action
    }

    @Synchronized
    fun lookForTethers() {
        tethers.value = settled.among(Tethers.among(InterfaceFacts.all(), Networks.taken(found.values + everyNetwork.values)))
    }

    @Synchronized
    fun interfaces(): List<NetworkInterface> =
        (listOfNotNull(found[chosen.value]?.link?.interfaceName) + tethers.value.map { it.name }).distinct().mapNotNull(::interfaceNamed)

    @Synchronized
    fun holds(address: InetAddress): Boolean =
        tethers.value.any { it.address == address } ||
            found.values.any { network -> !network.isTether && network.link?.addresses.orEmpty().any { it.address == address } }

    internal fun routeTo(host: InetAddress): DialRoute<Network> = DialRoute.to(host, tethers.value, chosen.value)

    @Synchronized
    fun originOf(source: InetAddress): Origin? {
        val network = chosen.value
        return Origins.of(source, found[network]?.link?.addresses, Networks.addressesBeside(network, everyNetwork + found), tethers.value)
    }

    private fun interfaceNamed(name: String): NetworkInterface? = try {
        NetworkInterface.getByName(name)
    } catch (_: SocketException) {
        null
    }

    private fun change(change: () -> Unit) {
        val hasChanged = synchronized(this) {
            change()
            val next = Networks.chosen(found)
            (next != chosen.value).also { chosen.value = next }
        }
        if (hasChanged) listeners.forEach { it() }
    }
}

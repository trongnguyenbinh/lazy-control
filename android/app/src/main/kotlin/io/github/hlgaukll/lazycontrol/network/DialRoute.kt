package io.github.hlgaukll.lazycontrol.network

import java.net.InetAddress

internal sealed interface DialRoute<out N> {
    data class FromTether(val address: InetAddress) : DialRoute<Nothing>

    data class Through<N>(val network: N) : DialRoute<N>

    data object None : DialRoute<Nothing>

    companion object {
        fun <N : Any> to(host: InetAddress, tethers: List<Tether>, chosen: N?): DialRoute<N> {
            val tether = tethers.find { it.holds(host) }
            return when {
                tether != null -> FromTether(tether.address)
                chosen != null -> Through(chosen)
                else -> None
            }
        }
    }
}

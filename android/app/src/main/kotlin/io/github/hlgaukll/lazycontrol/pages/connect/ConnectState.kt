package io.github.hlgaukll.lazycontrol.pages.connect

import io.github.hlgaukll.lazycontrol.connection.NearbyPc
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PairingStep

enum class Readiness { FAILED, NO_NETWORK, STOPPED, READY }

data class ConnectState(
    val readiness: Readiness = Readiness.STOPPED,
    val paired: List<PairedPc> = emptyList(),
    val nearby: List<NearbyPc> = emptyList(),
    val pairing: PairingStep? = null,
    val isConnecting: Boolean = false,
    val offer: PairedPc? = null,
    val isAddressWrong: Boolean = false,
    val isFilesOn: Boolean = false,
    val isStayingConnected: Boolean = false,
    val tetherAddresses: List<String> = emptyList(),
    val isPairedPcHeard: Boolean = false
) {
    val offersCable: Boolean
        get() = readiness == Readiness.NO_NETWORK || (readiness == Readiness.READY && !hasPc)

    private val hasPc: Boolean get() = nearby.isNotEmpty() || isPairedPcHeard || paired.any { it.isConnected }
}

enum class TileRequest { ADDED, ALREADY_THERE, NOT_ADDED, FAILED }

interface ConnectActions {
    fun openPairing(isOpen: Boolean)

    fun pair(nearbyId: String)

    fun pairAt(address: String)

    fun confirmPairing(digits: String)

    fun cancelPairing()

    fun allow(pcId: String, getsFiles: Boolean? = null, sendsFiles: Boolean? = null)

    fun allowClipboard(pcId: String, getsClipboard: Boolean? = null, sendsClipboard: Boolean? = null)

    fun allowManaging(pcId: String, isAllowed: Boolean)

    fun tileAsked(result: TileRequest)

    fun remove(pcId: String)

    fun acceptOffer(pcId: String)

    fun refuseOffer()

    fun setStayingConnected(isOn: Boolean)

    fun noticesRefused()
}

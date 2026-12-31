package io.github.hlgaukll.lazycontrol.connection

import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.StateFlow

data class NearbyPc(val id: String, val name: String)

data class PairingStep(val name: String?, val digits: String?, val isConfirmed: Boolean)

enum class PairingOutcome { PAIRED, CANCELLED, BUSY, FAILED }

interface PhoneLink {
    val hasFailed: StateFlow<Boolean>
    val isListening: StateFlow<Boolean>
    val nearby: StateFlow<List<NearbyPc>>
    val paired: StateFlow<List<PairedPc>>
    val loadedPcs: Flow<List<PairedPc>>
    val pairing: StateFlow<PairingStep?>
    val incomingPairings: Flow<PairingOutcome>

    fun sendsClipboard(pcId: String): Boolean

    suspend fun runWhile(isNeeded: Flow<Boolean>)

    fun setFiles(isOn: Boolean)

    fun openPairing(isOpen: Boolean)

    suspend fun pair(nearbyId: String): PairingOutcome

    suspend fun pairAt(address: String): PairingOutcome?

    fun confirmPairing(digits: String)

    fun cancelPairing()

    suspend fun allow(pcId: String, getsFiles: Boolean? = null, sendsFiles: Boolean? = null)

    suspend fun allowControl(pcId: String, isAllowed: Boolean)

    suspend fun allowClipboard(pcId: String, getsClipboard: Boolean? = null, sendsClipboard: Boolean? = null)

    suspend fun allowManaging(pcId: String, isAllowed: Boolean)

    suspend fun allowMirror(pcId: String, change: (MirrorRights) -> MirrorRights)

    suspend fun allowContent(pcId: String, change: (ContentRights) -> ContentRights)

    suspend fun forget(pcId: String)
}

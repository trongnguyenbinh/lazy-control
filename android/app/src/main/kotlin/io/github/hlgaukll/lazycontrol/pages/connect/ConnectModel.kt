package io.github.hlgaukll.lazycontrol.pages.connect

import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairingOutcome
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.pages.textOf
import java.io.IOException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

class ConnectModel(
    private val scope: CoroutineScope,
    private val link: PhoneLink,
    private val preferences: Preferences,
    hasNetwork: Flow<Boolean>,
    tetherAddresses: Flow<List<String>>,
    private val messages: Messages
) : ConnectActions {
    private data class Own(val offeredId: String? = null, val isConnecting: Boolean = false, val isAddressWrong: Boolean = false)

    private val own = MutableStateFlow(Own())
    private val newPcs = NewPcs()
    private var pairing: Job? = null
    private var wasPairing = false

    private val readiness = combine(link.hasFailed, hasNetwork, link.isListening) { hasFailed, isOnNetwork, isListening ->
        when {
            hasFailed -> Readiness.FAILED
            !isOnNetwork -> Readiness.NO_NETWORK
            isListening -> Readiness.READY
            else -> Readiness.STOPPED
        }
    }
    private val devices = combine(link.paired, link.nearby, link.pairing) { paired, nearby, step ->
        val ids = paired.map { it.id }.toSet()
        val (known, others) = nearby.partition { it.id in ids }
        ConnectState(paired = paired, nearby = others, pairing = step, isPairedPcHeard = known.isNotEmpty())
    }

    val state: StateFlow<ConnectState> = combine(devices, readiness, own, preferences.choices, tetherAddresses) { found, ready, shown, choices, addresses ->
        found.copy(
            readiness = ready,
            isConnecting = shown.isConnecting && found.pairing == null,
            offer = found.paired.find { it.id == shown.offeredId },
            isAddressWrong = shown.isAddressWrong,
            isFilesOn = choices.isFilesOn,
            isStayingConnected = choices.isStayingConnected,
            tetherAddresses = addresses
        )
    }.stateIn(scope, SharingStarted.WhileSubscribed(), ConnectState())

    init {
        scope.launch { link.paired.collect { pcs -> newPcs.next(pcs.map { it.id }.toSet(), wasPairing)?.let(::offer) } }
        scope.launch { link.pairing.collect { if (it != null) wasPairing = true } }
        scope.launch { link.hasFailed.collect { if (it) messages.tell(R.string.connect_failed) } }
        scope.launch { link.incomingPairings.collect(::tell) }
    }

    override fun openPairing(isOpen: Boolean) = link.openPairing(isOpen)

    override fun pair(nearbyId: String) = startPairing { link.pair(nearbyId) }

    override fun pairAt(address: String) = startPairing { link.pairAt(address) }

    override fun confirmPairing(digits: String) = link.confirmPairing(digits)

    override fun cancelPairing() {
        link.cancelPairing()
        pairing?.cancel()
    }

    override fun allow(pcId: String, getsFiles: Boolean?, sendsFiles: Boolean?) = saving { link.allow(pcId, getsFiles, sendsFiles) }

    override fun allowClipboard(pcId: String, getsClipboard: Boolean?, sendsClipboard: Boolean?) =
        saving { link.allowClipboard(pcId, getsClipboard, sendsClipboard) }

    override fun allowManaging(pcId: String, isAllowed: Boolean) = saving { link.allowManaging(pcId, isAllowed) }

    override fun tileAsked(result: TileRequest) {
        when (result) {
            TileRequest.ADDED, TileRequest.NOT_ADDED -> return
            TileRequest.ALREADY_THERE -> messages.tell(R.string.tile_already_there)
            TileRequest.FAILED -> messages.tell(R.string.tile_failed)
        }
    }

    override fun remove(pcId: String) = saving { link.forget(pcId) }

    override fun acceptOffer(pcId: String) {
        refuseOffer()
        preferences.setFiles(true)
        allow(pcId, getsFiles = true, sendsFiles = true)
    }

    override fun refuseOffer() = own.update { it.copy(offeredId = null) }

    override fun setStayingConnected(isOn: Boolean) = preferences.setStayingConnected(isOn)

    override fun noticesRefused() = preferences.noticesRefused()

    private fun offer(pcId: String) = own.update { it.copy(offeredId = pcId) }

    private fun startPairing(pair: suspend () -> PairingOutcome?) {
        if (pairing?.isActive == true) return
        own.update { it.copy(isConnecting = true, isAddressWrong = false) }
        pairing = scope.launch {
            try {
                val outcome = pair()
                if (outcome == null) own.update { it.copy(isAddressWrong = true) } else tell(outcome)
            } finally {
                own.update { it.copy(isConnecting = false) }
            }
        }
    }

    private fun tell(outcome: PairingOutcome) {
        textOf(outcome)?.let(messages::tell)
    }

    private fun saving(action: suspend () -> Unit) {
        scope.launch {
            try {
                action()
            } catch (_: IOException) {
                messages.tell(R.string.settings_not_saved)
            }
        }
    }
}

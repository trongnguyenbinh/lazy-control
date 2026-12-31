package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.connection.NearbyPc
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PairingOutcome
import io.github.hlgaukll.lazycontrol.connection.PairingStep
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import java.io.IOException
import java.util.concurrent.CopyOnWriteArrayList
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.emptyFlow
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.onEach
import kotlinx.coroutines.flow.update

class FakePhoneLink(private val onLoaded: () -> Unit = {}) : PhoneLink {
    val pcs = MutableStateFlow<List<PairedPc>?>(null)

    val filesAllowed = CopyOnWriteArrayList<Pair<Boolean?, Boolean?>>()

    @Volatile
    var failure: IOException? = null

    override val hasFailed: StateFlow<Boolean> = MutableStateFlow(false)
    override val isListening: StateFlow<Boolean> = MutableStateFlow(true)
    override val nearby = MutableStateFlow(emptyList<NearbyPc>())
    override val paired = MutableStateFlow(emptyList<PairedPc>())
    override val loadedPcs: Flow<List<PairedPc>> = pcs.filterNotNull().onEach { onLoaded() }
    override val pairing: StateFlow<PairingStep?> = MutableStateFlow(null)
    override val incomingPairings: Flow<PairingOutcome> = emptyFlow()

    override fun sendsClipboard(pcId: String): Boolean = unused()

    override suspend fun runWhile(isNeeded: Flow<Boolean>) = unused()

    override fun setFiles(isOn: Boolean) = unused()

    override fun openPairing(isOpen: Boolean) = unused()

    override suspend fun pair(nearbyId: String): PairingOutcome = unused()

    override suspend fun pairAt(address: String): PairingOutcome? = unused()

    override fun confirmPairing(digits: String) = unused()

    override fun cancelPairing() = unused()

    override suspend fun allow(pcId: String, getsFiles: Boolean?, sendsFiles: Boolean?) {
        filesAllowed += getsFiles to sendsFiles
        change(pcId) { it.copy(getsFiles = getsFiles ?: it.getsFiles, sendsFiles = sendsFiles ?: it.sendsFiles) }
    }

    override suspend fun allowControl(pcId: String, isAllowed: Boolean) = unused()

    override suspend fun allowClipboard(pcId: String, getsClipboard: Boolean?, sendsClipboard: Boolean?) =
        change(pcId) { it.copy(getsClipboard = getsClipboard ?: it.getsClipboard, sendsClipboard = sendsClipboard ?: it.sendsClipboard) }

    override suspend fun allowManaging(pcId: String, isAllowed: Boolean) = unused()

    override suspend fun allowMirror(pcId: String, change: (MirrorRights) -> MirrorRights) =
        change(pcId) { it.copy(mirror = change(it.mirror)) }

    override suspend fun allowContent(pcId: String, change: (ContentRights) -> ContentRights) =
        change(pcId) { it.copy(content = change(it.content)) }

    override suspend fun forget(pcId: String) = unused()

    private fun change(pcId: String, change: (PairedPc) -> PairedPc) {
        failure?.let { throw it }
        paired.update { pcs -> pcs.map { if (it.id == pcId) change(it) else it } }
    }

    private fun unused(): Nothing = throw UnsupportedOperationException()
}

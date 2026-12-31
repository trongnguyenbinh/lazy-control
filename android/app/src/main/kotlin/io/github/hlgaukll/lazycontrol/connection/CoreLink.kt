package io.github.hlgaukll.lazycontrol.connection

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardAnswer
import io.github.hlgaukll.lazycontrol.link.ConnectedPc
import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.link.DeviceKind
import io.github.hlgaukll.lazycontrol.link.KnownPc
import io.github.hlgaukll.lazycontrol.link.Link
import io.github.hlgaukll.lazycontrol.link.LinkEvent
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.link.PairingResult
import io.github.hlgaukll.lazycontrol.notices.ViewerAnswer
import io.github.hlgaukll.lazycontrol.link.PcAddress
import java.io.IOException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Deferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.filterIsInstance
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.flatMapLatest
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

@OptIn(ExperimentalCoroutinesApi::class)
class CoreLink(
    private val scope: CoroutineScope,
    private val created: Deferred<Link?>,
    private val clipboard: StateFlow<Map<String, ClipboardAnswer>>,
    private val notices: StateFlow<Map<String, ViewerAnswer>>
) : PhoneLink {
    private val calls = Dispatchers.IO.limitedParallelism(1)
    private val failed = MutableStateFlow(false)
    private val link = MutableStateFlow<Link?>(null)
    private val changed = MutableStateFlow(emptySet<String>())

    override val hasFailed: StateFlow<Boolean> = failed.asStateFlow()
    override val isListening = shown(false) { core -> core.port.map { it != null } }
    override val nearby = shown(emptyList()) { core ->
        core.nearby.map { pcs -> pcs.filter { it.kind == DeviceKind.PC }.map { NearbyPc(it.id, it.name) } }
    }
    override val loadedPcs: Flow<List<PairedPc>> = link.filterNotNull().flatMapLatest(::pcsOf)
    override val paired = shown(emptyList(), ::pcsOf)
    override val pairing = shown(null) { core -> core.pairing.map { it?.run { PairingStep(name, digits, isConfirmed) } } }
    override val incomingPairings: Flow<PairingOutcome> =
        link.filterNotNull().flatMapLatest { it.events }.filterIsInstance<LinkEvent.PairingEnded>().map { outcomeOf(it.result) }

    init {
        scope.launch {
            val core = created.await()
            failed.value = core == null
            link.value = core
            if (core != null) pcsToPairAgain(core.events.filterIsInstance<LinkEvent.PairAgain>().map { it.id }, core.connected).collect { changed.value = it }
        }
    }

    override fun sendsClipboard(pcId: String): Boolean = link.value?.known?.value?.any { it.id == pcId && it.sendsClipboard } == true

    override suspend fun runWhile(isNeeded: Flow<Boolean>) {
        created.await()?.runWhile(isNeeded)
    }

    override fun setFiles(isOn: Boolean) = withLink { it.setFiles(isOn) }

    override fun openPairing(isOpen: Boolean) = withLink { it.isPairingOpen = isOpen }

    override suspend fun pair(nearbyId: String): PairingOutcome {
        val core = created.await() ?: return PairingOutcome.FAILED
        val pc = core.nearby.value.find { it.id == nearbyId } ?: return PairingOutcome.FAILED
        return outcomeOf(core.pair(pc.address, pc.id))
    }

    override suspend fun pairAt(address: String): PairingOutcome? {
        val parsed = PcAddress.parse(address) ?: return null
        val core = created.await() ?: return PairingOutcome.FAILED
        return outcomeOf(core.pair(parsed, null))
    }

    override fun confirmPairing(digits: String) = withLink { it.confirmPairing(digits) }

    override fun cancelPairing() = withLink { it.cancelPairing() }

    override suspend fun allow(pcId: String, getsFiles: Boolean?, sendsFiles: Boolean?) = opened().allow(pcId, getsFiles, sendsFiles)

    override suspend fun allowControl(pcId: String, isAllowed: Boolean) = opened().allowControl(pcId, isAllowed)

    override suspend fun allowClipboard(pcId: String, getsClipboard: Boolean?, sendsClipboard: Boolean?) =
        opened().allowClipboard(pcId, getsClipboard, sendsClipboard)

    override suspend fun allowManaging(pcId: String, isAllowed: Boolean) = opened().allowManaging(pcId, isAllowed)

    override suspend fun allowMirror(pcId: String, change: (MirrorRights) -> MirrorRights) = opened().allowMirror(pcId, change)

    override suspend fun allowContent(pcId: String, change: (ContentRights) -> ContentRights) = opened().allowContent(pcId, change)

    override suspend fun forget(pcId: String) = opened().forget(pcId)

    private fun <T> shown(first: T, flow: (Link) -> Flow<T>): StateFlow<T> =
        link.filterNotNull().flatMapLatest(flow).stateIn(scope, SharingStarted.Eagerly, first)

    private fun withLink(action: (Link) -> Unit) {
        scope.launch(calls) { created.await()?.let(action) }
    }

    private suspend fun opened() = created.await() ?: throw IOException("The link could not be created.")

    private fun pcsOf(core: Link): Flow<List<PairedPc>> = combine(core.known, core.connected, changed, clipboard, notices) { known, connected, ids, answers, viewers ->
        known.map { pcOf(it, connected, ids, answers[it.id] ?: ClipboardAnswer.WAITING, viewers[it.id] ?: ViewerAnswer.WAITING) }
    }

    private fun pcOf(pc: KnownPc, connected: List<ConnectedPc>, changed: Set<String>, answer: ClipboardAnswer, viewer: ViewerAnswer): PairedPc {
        val session = connected.find { it.id == pc.id }?.let { PcSession(it.version, it.hasFilesOn, answer, viewer) }
        return PairedPc(
            pc.id, pc.name, pc.getsFiles, pc.sendsFiles, session, pc.id in changed, pc.controls,
            pc.getsClipboard, pc.sendsClipboard, pc.managesPhone, pc.mirror, pc.content
        )
    }

    private fun outcomeOf(result: PairingResult) = when (result) {
        PairingResult.PAIRED -> PairingOutcome.PAIRED
        PairingResult.CANCELLED, PairingResult.CROSSED -> PairingOutcome.CANCELLED
        PairingResult.BUSY -> PairingOutcome.BUSY
        PairingResult.FAILED -> PairingOutcome.FAILED
    }
}

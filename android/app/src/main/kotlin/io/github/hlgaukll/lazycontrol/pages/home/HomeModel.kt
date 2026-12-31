package io.github.hlgaukll.lazycontrol.pages.home

import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.clip.ClipKeeper
import io.github.hlgaukll.lazycontrol.connection.PcStatus
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.connection.TransferDesk
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.manage.PcAction
import io.github.hlgaukll.lazycontrol.pages.rowsOf
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn

class HomeModel(
    scope: CoroutineScope,
    link: PhoneLink,
    desk: TransferDesk,
    preferences: Preferences,
    private val pcs: ManagedPcs,
    private val phone: ManagedPhone,
    private val keeper: ClipKeeper
) : ManageActions {
    private val devices = combine(link.paired, desk.view, preferences.choices) { pcs, view, choices ->
        val mustPairAgain = pcs.any { it.status(choices.isFilesOn) == PcStatus.PAIR_AGAIN }
        HomeState(pcs.filter { it.isConnected }, mustPairAgain, choices.isFilesOn, rowsOf(view.transfers, pcs).take(MAX_LATEST))
    }

    val state: StateFlow<HomeState> = combine(devices, pcs.view, phone.ringing, keeper.note) { shown, views, ringing, note ->
        shown.copy(views = views, ringing = ringing, clipNote = note)
    }.stateIn(scope, SharingStarted.WhileSubscribed(), HomeState())

    override fun order(pcId: String, action: PcAction) = pcs.order(pcId, action)

    override fun setVolume(pcId: String, percent: Int) = pcs.setVolume(pcId, percent)

    override fun stopRinging() = phone.stopRinging()

    override fun hideClipNote() = keeper.hideNote()

    private companion object {
        const val MAX_LATEST = 3
    }
}

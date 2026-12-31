package io.github.hlgaukll.lazycontrol.pages.home

import io.github.hlgaukll.lazycontrol.clip.ClipNote
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.manage.PcAction
import io.github.hlgaukll.lazycontrol.manage.PcView
import io.github.hlgaukll.lazycontrol.manage.Ringing
import io.github.hlgaukll.lazycontrol.pages.TransferRow

data class HomeState(
    val connected: List<PairedPc> = emptyList(),
    val mustPairAgain: Boolean = false,
    val isFilesOn: Boolean = false,
    val latest: List<TransferRow> = emptyList(),
    val views: Map<String, PcView> = emptyMap(),
    val ringing: Ringing? = null,
    val clipNote: ClipNote? = null
)

interface HomeActions {
    fun openConnect()

    fun openFiles()

    fun openClipboard()

    fun openNotices()

    fun openRemote()
}

interface ManageActions {
    fun order(pcId: String, action: PcAction)

    fun setVolume(pcId: String, percent: Int)

    fun stopRinging()

    fun hideClipNote()
}

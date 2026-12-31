package io.github.hlgaukll.lazycontrol.pages.notices

import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.notices.ViewerAnswer

enum class MirrorStatus { OFF, NOT_SUPPORTED, NO_ACCESS, APPS_UNCHECKED, OFFLINE, PC_TOO_OLD, PC_REFUSES, READY }

enum class MirrorRight {
    GETS, REPLIES, SHOWS, PLAYER;

    val needsApps: Boolean get() = this == GETS || this == PLAYER

    fun change(rights: MirrorRights, isOn: Boolean): MirrorRights = when (this) {
        GETS -> rights.copy(getsNotices = isOn, repliesToNotices = isOn && rights.repliesToNotices)
        REPLIES -> rights.copy(repliesToNotices = isOn && rights.getsNotices)
        SHOWS -> rights.copy(showsNotices = isOn)
        PLAYER -> rights.copy(controlsPlayer = isOn)
    }
}

data class MirrorState(
    val pcs: List<PairedPc> = emptyList(),
    val isSupported: Boolean = true,
    val isAccessGiven: Boolean = false,
    val hasCheckedApps: Boolean = false
) {
    fun statusOf(pc: PairedPc): MirrorStatus = when {
        !pc.mirror.getsNotices && !pc.mirror.controlsPlayer -> MirrorStatus.OFF
        !isSupported -> MirrorStatus.NOT_SUPPORTED
        !isAccessGiven -> MirrorStatus.NO_ACCESS
        !hasCheckedApps -> MirrorStatus.APPS_UNCHECKED
        !pc.isConnected -> MirrorStatus.OFFLINE
        pc.isTooOldForNotices -> MirrorStatus.PC_TOO_OLD
        pc.mirror.getsNotices && pc.session?.notices == ViewerAnswer.REFUSES -> MirrorStatus.PC_REFUSES
        else -> MirrorStatus.READY
    }
}

interface MirrorActions {
    fun allow(pcId: String, right: MirrorRight, isAllowed: Boolean)

    fun confirmApps(pcId: String?, right: MirrorRight?)

    fun checkAccess()

    fun accessPageMissing()

    fun noticesRefused()
}

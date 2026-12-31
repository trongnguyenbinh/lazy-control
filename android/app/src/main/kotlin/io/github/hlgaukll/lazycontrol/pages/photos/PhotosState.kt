package io.github.hlgaukll.lazycontrol.pages.photos

import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.look.Looker
import io.github.hlgaukll.lazycontrol.look.PhotoAccess

enum class PhotosStatus { OFF, STOPPED, NO_ACCESS, NO_NOTICE, OFFLINE, PC_TOO_OLD, NOT_BUILT, SOME, READY }

data class PhotosState(
    val pcs: List<PairedPc> = emptyList(),
    val isBuilt: Boolean = false,
    val access: PhotoAccess = PhotoAccess.NONE,
    val canShowNotice: Boolean = false,
    val stopped: Set<String> = emptySet(),
    val lookers: List<Looker> = emptyList(),
    val isControlled: Boolean = false
) {
    fun isStopped(pc: PairedPc): Boolean = pc.content.isStopped || pc.id in stopped

    fun isLooking(pc: PairedPc): Boolean = lookers.any { it.id == pc.id }

    fun statusOf(pc: PairedPc): PhotosStatus = when {
        !pc.content.seesPhotos -> PhotosStatus.OFF
        isStopped(pc) -> PhotosStatus.STOPPED
        access == PhotoAccess.NONE -> PhotosStatus.NO_ACCESS
        !canShowNotice -> PhotosStatus.NO_NOTICE
        !pc.isConnected -> PhotosStatus.OFFLINE
        pc.isTooOldForControl -> PhotosStatus.PC_TOO_OLD
        !isBuilt -> PhotosStatus.NOT_BUILT
        access == PhotoAccess.SOME -> PhotosStatus.SOME
        else -> PhotosStatus.READY
    }
}

interface PhotosActions {
    fun allow(pcId: String, whileLocked: Boolean, getsFiles: Boolean)

    fun setWhileLocked(pcId: String, isAllowed: Boolean)

    fun forbid(pcId: String)

    fun stop(pcId: String)

    fun allowAgain(pcId: String)

    fun check()
}

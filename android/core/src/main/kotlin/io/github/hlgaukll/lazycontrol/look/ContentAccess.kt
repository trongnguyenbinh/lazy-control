package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.ContentRights

enum class PhotoAccess {
    NONE, SOME, ALL;

    companion object {
        fun of(hasImages: Boolean, hasVideos: Boolean, hasChosen: Boolean): PhotoAccess = when {
            hasImages && hasVideos -> ALL
            hasImages || hasVideos || hasChosen -> SOME
            else -> NONE
        }
    }
}

data class ContentAccess(
    val photos: PhotoAccess = PhotoAccess.NONE,
    val canShowNotice: Boolean = false,
    val isLocked: Boolean = true,
    val wasUnlocked: Boolean = false
) {
    internal fun photosFor(rights: ContentRights): AreaState = when {
        !rights.seesPhotos || rights.isStopped -> AreaState.OFF
        photos == PhotoAccess.NONE || !canShowNotice -> AreaState.MISSING
        !wasUnlocked || isLocked && !rights.whileLocked -> AreaState.LOCKED
        photos == PhotoAccess.SOME -> AreaState.SOME
        else -> AreaState.READY
    }
}
